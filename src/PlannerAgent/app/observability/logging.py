import json
import logging
from datetime import UTC, datetime

from opentelemetry import trace
from opentelemetry.sdk._logs import LoggerProvider
from opentelemetry.sdk._logs.export import BatchLogRecordProcessor
from opentelemetry.sdk.resources import Resource

try:
    from opentelemetry.sdk._logs import LoggingHandler
except ImportError:
    LoggingHandler = None  # type: ignore[assignment,misc]

from app.config import Settings
from app.observability.otlp import create_log_exporter
from app.observability.planning import run_id_context


class StructuredJsonFormatter(logging.Formatter):
    """Formats log records as single-line JSON with runId, trace_id, span_id, and service."""

    def __init__(self, service_name: str) -> None:
        super().__init__()
        self._service_name = service_name

    def format(self, record: logging.LogRecord) -> str:
        payload: dict[str, object] = {
            "time": datetime.fromtimestamp(record.created, tz=UTC).isoformat(),
            "level": record.levelname,
            "service": self._service_name,
            "logger": record.name,
            "message": record.getMessage(),
        }

        run_id = getattr(record, "runId", None) or run_id_context.get()
        if run_id:
            payload["runId"] = run_id

        span = trace.get_current_span()
        ctx = span.get_span_context() if span is not None else None
        if ctx is not None and ctx.is_valid:
            payload["traceId"] = format(ctx.trace_id, "032x")
            payload["spanId"] = format(ctx.span_id, "016x")

        for key in ("safe_event", "outcome", "graph", "tool", "model", "status"):
            val = getattr(record, key, None)
            if val is not None:
                payload[key] = val

        return json.dumps(payload, ensure_ascii=False)


class RunContextFilter(logging.Filter):
    """Injects runId into every log record for OTLP and stdout correlation."""

    def filter(self, record: logging.LogRecord) -> bool:
        if not getattr(record, "runId", None):
            run_id = run_id_context.get()
            if run_id:
                record.runId = run_id
        return True


def configure_logging(settings: Settings) -> None:
    root = logging.getLogger()
    root.setLevel(settings.log_level.upper())

    for handler in list(root.handlers):
        root.removeHandler(handler)

    context_filter = RunContextFilter()

    stream_handler = logging.StreamHandler()
    stream_handler.setFormatter(StructuredJsonFormatter(settings.otel_service_name))
    stream_handler.addFilter(context_filter)
    root.addHandler(stream_handler)

    exporter = create_log_exporter(settings)
    if exporter is not None and LoggingHandler is not None:
        resource = Resource.create({"service.name": settings.otel_service_name})
        logger_provider = LoggerProvider(resource=resource)
        logger_provider.add_log_record_processor(BatchLogRecordProcessor(exporter))
        otlp_handler = LoggingHandler(level=logging.INFO, logger_provider=logger_provider)
        otlp_handler.addFilter(context_filter)
        root.addHandler(otlp_handler)
