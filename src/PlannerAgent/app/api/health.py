from fastapi import APIRouter, HTTPException, Request, status

router = APIRouter(tags=["health"])


@router.get("/health")
async def health() -> dict[str, str]:
    return {"status": "ok"}


@router.get("/health/ready")
async def readiness(request: Request) -> dict[str, str]:
    rabbitmq = getattr(request.app.state, "rabbitmq", None)
    if rabbitmq is None or not rabbitmq.is_connected:
        raise HTTPException(
            status_code=status.HTTP_503_SERVICE_UNAVAILABLE,
            detail="RabbitMQ is not connected.",
        )

    return {"status": "ready", "rabbitmq": "connected"}
