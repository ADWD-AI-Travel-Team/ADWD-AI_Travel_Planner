from types import SimpleNamespace

from fastapi import FastAPI
from fastapi.testclient import TestClient

from app.api.health import router


def create_test_app(connected: bool) -> FastAPI:
    application = FastAPI()
    application.state.rabbitmq = SimpleNamespace(is_connected=connected)
    application.include_router(router)
    return application


def test_health_reports_process_liveness() -> None:
    response = TestClient(create_test_app(connected=False)).get("/health")

    assert response.status_code == 200
    assert response.json() == {"status": "ok"}


def test_readiness_requires_rabbitmq() -> None:
    response = TestClient(create_test_app(connected=False)).get("/health/ready")

    assert response.status_code == 503


def test_readiness_reports_connected_rabbitmq() -> None:
    response = TestClient(create_test_app(connected=True)).get("/health/ready")

    assert response.status_code == 200
    assert response.json() == {"status": "ready", "rabbitmq": "connected"}
