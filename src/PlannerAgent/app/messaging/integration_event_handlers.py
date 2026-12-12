from app.messaging.events import (
    PlanningChangedToAwaitingConfirmationIntegrationEvent,
    PlanningCompletedIntegrationEvent,
    PlanningRequestedIntegrationEvent,
)


class PlanningRequestedIntegrationEventHandler:
    async def handle(self, event: PlanningRequestedIntegrationEvent) -> None:
        pass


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
