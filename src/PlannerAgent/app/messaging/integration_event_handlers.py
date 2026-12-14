from uuid import UUID

from app.agent.graph1_runtime import execute_command
from app.config import Settings, get_settings
from app.messaging.events import (
    PlanningChangedToAwaitingConfirmationIntegrationEvent,
    PlanningCompletedIntegrationEvent,
    PlanningRequestedIntegrationEvent,
)


class PlanningRequestedIntegrationEventHandler:
    def __init__(self, settings: Settings | None = None) -> None:
        self._settings = settings or get_settings()

    async def handle(self, event: PlanningRequestedIntegrationEvent) -> None:
        payload = event.payload
        try:
            run_id = UUID(str(payload["runId"]))
            correlation_id = UUID(str(payload["correlationId"]))
            if payload["schemaVersion"] != 1 or correlation_id.int == 0:
                raise ValueError("Invalid command.")
        except (KeyError, ValueError, TypeError) as error:
            raise RuntimeError("Invalid Graph 1 command.") from error
        await execute_command(self._settings, run_id, event.id)


class PlanningChangedToAwaitingConfirmationIntegrationEventHandler:
    async def handle(
        self,
        event: PlanningChangedToAwaitingConfirmationIntegrationEvent,
    ) -> None:
        pass


class PlanningCompletedIntegrationEventHandler:
    async def handle(self, event: PlanningCompletedIntegrationEvent) -> None:
        await send_email(event)
        await send_notification(event)


async def send_email(event: PlanningCompletedIntegrationEvent) -> None:
    print(f"Sending email for {event.payload.get('planId')}")


async def send_notification(event: PlanningCompletedIntegrationEvent) -> None:
    print(f"Sending notification for {event.payload.get('planId')}")
