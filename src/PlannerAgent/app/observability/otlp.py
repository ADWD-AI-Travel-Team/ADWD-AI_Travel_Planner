"""OTLP exporter construction shared by traces, metrics, and logs."""

import os

from opentelemetry.exporter.otlp.proto.grpc.log_exporter import (
    OTLPLogExporter as GrpcLogExporter,
)
from opentelemetry.exporter.otlp.proto.grpc.metric_exporter import (
    OTLPMetricExporter as GrpcMetricExporter,
)
from opentelemetry.exporter.otlp.proto.grpc.trace_exporter import (
    OTLPSpanExporter as GrpcSpanExporter,
)
from opentelemetry.exporter.otlp.proto.http.log_exporter import (
    OTLPLogExporter as HttpLogExporter,
)
from opentelemetry.exporter.otlp.proto.http.metric_exporter import (
    OTLPMetricExporter as HttpMetricExporter,
)
from opentelemetry.exporter.otlp.proto.http.trace_exporter import (
    OTLPSpanExporter as HttpSpanExporter,
)
from opentelemetry.sdk._logs.export import LogRecordExporter
from opentelemetry.sdk.metrics.export import MetricExporter
from opentelemetry.sdk.trace.export import SpanExporter
from opentelemetry.util.re import parse_env_headers

from app.config import Settings

_SIGNAL_PATHS = {"traces": "v1/traces", "metrics": "v1/metrics", "logs": "v1/logs"}


def _signal_env(signal: str, suffix: str) -> str | None:
    return os.environ.get(f"OTEL_EXPORTER_OTLP_{signal.upper()}_{suffix}")


def _headers(settings: Settings, signal: str) -> dict[str, str] | None:
    raw = _signal_env(signal, "HEADERS")
    if raw is None and settings.otel_exporter_otlp_headers is not None:
        raw = settings.otel_exporter_otlp_headers.get_secret_value()
    if not raw or not raw.strip():
        return None
    return parse_env_headers(raw, liberal=True)


def _endpoint(settings: Settings, signal: str) -> str | None:
    if signal_endpoint := _signal_env(signal, "ENDPOINT"):
        return signal_endpoint
    base = settings.otel_exporter_otlp_endpoint
    if not base:
        return None
    if settings.otel_exporter_otlp_protocol == "http/protobuf":
        return f"{base.rstrip('/')}/{_SIGNAL_PATHS[signal]}"
    return base


def create_span_exporter(settings: Settings) -> SpanExporter | None:
    endpoint = _endpoint(settings, "traces")
    if endpoint is None:
        return None
    headers = _headers(settings, "traces")
    if settings.otel_exporter_otlp_protocol == "http/protobuf":
        return HttpSpanExporter(endpoint=endpoint, headers=headers)
    return GrpcSpanExporter(endpoint=endpoint, headers=headers)


def create_metric_exporter(settings: Settings) -> MetricExporter | None:
    endpoint = _endpoint(settings, "metrics")
    if endpoint is None:
        return None
    headers = _headers(settings, "metrics")
    if settings.otel_exporter_otlp_protocol == "http/protobuf":
        return HttpMetricExporter(endpoint=endpoint, headers=headers)
    return GrpcMetricExporter(endpoint=endpoint, headers=headers)


def create_log_exporter(settings: Settings) -> LogRecordExporter | None:
    endpoint = _endpoint(settings, "logs")
    if endpoint is None:
        return None
    headers = _headers(settings, "logs")
    if settings.otel_exporter_otlp_protocol == "http/protobuf":
        return HttpLogExporter(endpoint=endpoint, headers=headers)
    return GrpcLogExporter(endpoint=endpoint, headers=headers)
