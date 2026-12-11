from dataclasses import dataclass

from opentelemetry import metrics
from opentelemetry.exporter.otlp.proto.grpc.metric_exporter import OTLPMetricExporter
from opentelemetry.sdk.metrics import MeterProvider
from opentelemetry.sdk.metrics.export import PeriodicExportingMetricReader
from opentelemetry.sdk.resources import Resource

from app.config import Settings


@dataclass(frozen=True)
class MessagingMetrics:
    messages_published: metrics.Counter
    messages_consumed: metrics.Counter
    messages_retried: metrics.Counter
    messages_dead_lettered: metrics.Counter


def configure_metrics(settings: Settings) -> tuple[MeterProvider, MessagingMetrics]:
    resource = Resource.create({"service.name": settings.otel_service_name})
    readers: list[PeriodicExportingMetricReader] = []
    if settings.otel_exporter_otlp_endpoint:
        exporter = OTLPMetricExporter(endpoint=settings.otel_exporter_otlp_endpoint)
        readers.append(PeriodicExportingMetricReader(exporter))

    provider = MeterProvider(resource=resource, metric_readers=readers)
    metrics.set_meter_provider(provider)
    meter = metrics.get_meter("project_planner_agent.messaging")
    messaging_metrics = MessagingMetrics(
        messages_published=meter.create_counter("rabbitmq.messages.published"),
        messages_consumed=meter.create_counter("rabbitmq.messages.consumed"),
        messages_retried=meter.create_counter("rabbitmq.messages.retried"),
        messages_dead_lettered=meter.create_counter("rabbitmq.messages.dead_lettered"),
    )
    return provider, messaging_metrics
