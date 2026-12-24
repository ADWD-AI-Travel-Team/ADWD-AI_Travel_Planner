import logging
import os
from collections.abc import Callable

import pytest
from fastapi import FastAPI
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

from app.config import Settings
from app.observability.logging import StructuredJsonFormatter
from app.observability.metrics import configure_metrics
from app.observability.otlp import (
    create_log_exporter,
    create_metric_exporter,
    create_span_exporter,
)
from app.observability.tracing import configure_tracing

_FAKE_BASIC = "Authorization=Basic dGVzdDpzZWNyZXQ="


@pytest.fixture(autouse=True)
def clear_otel_env(monkeypatch: pytest.MonkeyPatch) -> None:
    for key in list(os.environ):
        if key.startswith("OTEL_"):
            monkeypatch.delenv(key)


def configure_otel_env(monkeypatch: pytest.MonkeyPatch, protocol: str = "http/protobuf") -> None:
    monkeypatch.setenv("OTEL_SERVICE_NAME", "custom-planner")
    monkeypatch.setenv("OTEL_EXPORTER_OTLP_ENDPOINT", "https://otlp-gateway.example.com")
    monkeypatch.setenv("OTEL_EXPORTER_OTLP_PROTOCOL", protocol)
    monkeypatch.setenv("OTEL_EXPORTER_OTLP_HEADERS", _FAKE_BASIC)


def test_settings_read_standard_otel_env_vars(monkeypatch: pytest.MonkeyPatch) -> None:
    configure_otel_env(monkeypatch)

    settings = Settings(_env_file=None)

    assert settings.otel_service_name == "custom-planner"
    assert settings.otel_exporter_otlp_endpoint == "https://otlp-gateway.example.com"
    assert settings.otel_exporter_otlp_protocol == "http/protobuf"
    assert settings.otel_exporter_otlp_headers is not None
    assert settings.otel_exporter_otlp_headers.get_secret_value() == _FAKE_BASIC
    assert "dGVzdDpzZWNyZXQ=" not in repr(settings)


@pytest.mark.parametrize(
    ("factory", "signal_path", "http_type"),
    [
        (create_span_exporter, "v1/traces", HttpSpanExporter),
        (create_metric_exporter, "v1/metrics", HttpMetricExporter),
        (create_log_exporter, "v1/logs", HttpLogExporter),
    ],
)
def test_http_protobuf_exporters_use_signal_path_and_headers(
    monkeypatch: pytest.MonkeyPatch,
    factory: Callable[[Settings], object],
    signal_path: str,
    http_type: type,
) -> None:
    configure_otel_env(monkeypatch)
    settings = Settings(_env_file=None)

    exporter = factory(settings)

    assert isinstance(exporter, http_type)
    assert exporter._endpoint == f"https://otlp-gateway.example.com/{signal_path}"
    assert exporter._client._headers["authorization"] == "Basic dGVzdDpzZWNyZXQ="


@pytest.mark.parametrize(
    ("factory", "grpc_type"),
    [
        (create_span_exporter, GrpcSpanExporter),
        (create_metric_exporter, GrpcMetricExporter),
        (create_log_exporter, GrpcLogExporter),
    ],
)
def test_grpc_exporters_honor_endpoint_and_headers(
    monkeypatch: pytest.MonkeyPatch,
    factory: Callable[[Settings], object],
    grpc_type: type,
) -> None:
    configure_otel_env(monkeypatch, protocol="grpc")
    settings = Settings(_env_file=None)

    exporter = factory(settings)

    assert isinstance(exporter, grpc_type)
    assert exporter._endpoint == "otlp-gateway.example.com"
    assert exporter._insecure is False
    assert ("authorization", "Basic dGVzdDpzZWNyZXQ=") in exporter._headers


@pytest.mark.parametrize(
    "factory",
    [create_span_exporter, create_metric_exporter, create_log_exporter],
)
def test_exporters_disabled_without_endpoint(factory: Callable[[Settings], object]) -> None:
    settings = Settings(_env_file=None)

    assert factory(settings) is None


def test_signal_specific_overrides_take_precedence(monkeypatch: pytest.MonkeyPatch) -> None:
    configure_otel_env(monkeypatch)
    monkeypatch.setenv("OTEL_EXPORTER_OTLP_TRACES_ENDPOINT", "https://traces.example.com/v1/traces")
    monkeypatch.setenv("OTEL_EXPORTER_OTLP_TRACES_HEADERS", "Authorization=Basic dHJhY2Vz")
    settings = Settings(_env_file=None)

    exporter = create_span_exporter(settings)

    assert isinstance(exporter, HttpSpanExporter)
    assert exporter._endpoint == "https://traces.example.com/v1/traces"
    assert exporter._client._headers["authorization"] == "Basic dHJhY2Vz"


def test_service_name_applies_to_traces_metrics_and_logs(monkeypatch: pytest.MonkeyPatch) -> None:
    configure_otel_env(monkeypatch)
    settings = Settings(_env_file=None)

    provider = configure_tracing(FastAPI(), settings)
    assert provider.resource.attributes["service.name"] == "custom-planner"

    meter_provider, _ = configure_metrics(settings)
    assert meter_provider._sdk_config.resource.attributes["service.name"] == "custom-planner"

    formatter = StructuredJsonFormatter(settings.otel_service_name)
    assert '"service": "custom-planner"' in formatter.format(
        logging.LogRecord("test", 20, "app", 1, "message", (), None)
    )

    provider.shutdown()
    meter_provider.shutdown()
