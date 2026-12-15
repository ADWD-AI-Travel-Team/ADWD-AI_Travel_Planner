import logging
from datetime import UTC, datetime
from uuid import UUID, uuid4

from langgraph.graph.state import CompiledStateGraph

from app.agent.graph1_runtime import execute_command
from app.agent.mcp_client import HttpPlanningToolClient
from app.agent.SchedulingGraph.cloudinary_storage import (
    CloudinaryConfirmedContextStore,
    CloudinaryJsonClient,
    CloudinaryRunContextLoader,
)
from app.agent.SchedulingGraph.contracts import GraphDependencies
from app.agent.SchedulingGraph.gemini_provider import GeminiItineraryModel
from app.agent.SchedulingGraph.graph import build_planning_graph
from app.agent.SchedulingGraph.state import AgentState
from app.config import Settings, get_settings
from app.messaging.events import (
    EventRoutingKey,
    PlacesConfirmedIntegrationEvent,
    PlanningChangedToAwaitingConfirmationIntegrationEvent,
    PlanningCompletedIntegrationEvent,
    PlanningRequestedIntegrationEvent,
)
from app.messaging.publisher import MessagePublisher

logger = logging.getLogger(__name__)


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
            logger.exception(
                "Rejected invalid planning-requested event (message_id=%s).",
                event.id,
            )
            raise RuntimeError("Invalid Graph 1 command.") from error
        logger.info(
            "Received planning-requested event (run_id=%s, message_id=%s).",
            run_id,
            event.id,
        )
        try:
            await execute_command(self._settings, run_id, event.id)
        except Exception:
            logger.exception("Graph 1 command failed (run_id=%s).", run_id)
            raise
        logger.info("Graph 1 command completed (run_id=%s).", run_id)


class PlanningChangedToAwaitingConfirmationIntegrationEventHandler:
    async def handle(
        self,
        event: PlanningChangedToAwaitingConfirmationIntegrationEvent,
    ) -> None:
        pass


class PlacesConfirmedIntegrationEventHandler:
    def __init__(
        self,
        settings: Settings | None = None,
        graph: CompiledStateGraph | None = None,
        *,
        publisher: MessagePublisher,
    ) -> None:
        self._settings = settings or get_settings()
        self._graph = graph
        self._publisher = publisher

    async def handle(self, event: PlacesConfirmedIntegrationEvent) -> None:
        run_id = str(event.run_id)
        logger.info("Received places-confirmed event (run_id=%s).", run_id)
        logger.info("Starting Graph 2 (run_id=%s).", run_id)
        try:
            if self._graph is None:
                result = await self._invoke_configured_graph(run_id)
            else:
                result = await self._graph.ainvoke({"run_id": run_id})
        except Exception:
            logger.exception("Graph 2 invocation raised an exception (run_id=%s).", run_id)
            raise

        status = result.get("status")
        if status == "draft_ready":
            validation = result.get("validation_result")
            if not isinstance(validation, dict) or validation.get("valid") is not True:
                raise RuntimeError("Graph 2 returned draft_ready without a valid plan.")
            message_id = str(uuid4())
            try:
                await self._publisher.publish(
                    EventRoutingKey.PLANNING_COMPLETED,
                    {
                        "id": message_id,
                        "creationDate": datetime.now(UTC).isoformat(),
                        "runId": run_id,
                    },
                    message_id=message_id,
                    correlation_id=str(event.id),
                )
            except Exception:
                logger.exception(
                    "Failed to publish planning-completed event (run_id=%s).",
                    run_id,
                )
                raise
            logger.info(
                "Graph 2 finished (run_id=%s, status=%s, tool_calls=%s, "
                "repair_rounds=%s, active_execution_ms=%s).",
                run_id,
                status,
                result.get("tool_calls", 0),
                result.get("repair_rounds", 0),
                result.get("active_execution_ms", 0),
            )
            logger.info("Published planning-completed event (run_id=%s).", run_id)
            return
        failure = result.get("failure")
        failure_code = failure.get("code") if isinstance(failure, dict) else "unknown"
        failure_message = failure.get("message") if isinstance(failure, dict) else None
        failure_detail = _safe_failure_detail(failure_message)
        if status == "limit_reached":
            logger.warning(
                "Graph 2 finished (run_id=%s, status=%s, code=%s, detail=%s, tool_calls=%s, "
                "repair_rounds=%s, active_execution_ms=%s).",
                run_id,
                status,
                failure_code,
                failure_detail,
                result.get("tool_calls", 0),
                result.get("repair_rounds", 0),
                result.get("active_execution_ms", 0),
            )
        else:
            logger.error(
                "Graph 2 finished (run_id=%s, status=%s, code=%s, detail=%s, tool_calls=%s, "
                "repair_rounds=%s, active_execution_ms=%s).",
                run_id,
                status,
                failure_code,
                failure_detail,
                result.get("tool_calls", 0),
                result.get("repair_rounds", 0),
                result.get("active_execution_ms", 0),
            )

    async def _invoke_configured_graph(self, run_id: str) -> AgentState:
        storage = CloudinaryJsonClient.from_settings(self._settings)
        tools = HttpPlanningToolClient.from_settings(self._settings)
        model: GeminiItineraryModel | None = None
        try:
            await tools.claim_graph2(run_id)
            model = GeminiItineraryModel.from_settings(self._settings)
            dependencies = GraphDependencies(
                run_context_loader=CloudinaryRunContextLoader(storage),
                confirmed_context_store=CloudinaryConfirmedContextStore(storage),
                tools=tools,
                model=model,
            )
            graph = build_planning_graph(dependencies)
            result = await graph.ainvoke({"run_id": run_id})
            graph_status = result.get("status")
            best_draft = result.get("best_draft")
            if graph_status == "draft_ready" and not isinstance(best_draft, dict):
                raise RuntimeError("Graph 2 returned draft_ready without a draft payload.")
            if graph_status in {"draft_ready", "limit_reached"} and isinstance(best_draft, dict):
                validation = best_draft.get("validationResult")
                draft_status = (
                    "draft_ready"
                    if isinstance(validation, dict) and validation.get("valid") is True
                    else "draft_with_issues"
                )
                draft_asset = {
                    "runId": run_id,
                    "status": draft_status,
                    **best_draft,
                }
                public_id = f"{run_id}_drafting.json"
                await storage.upload_json(public_id, draft_asset)
                logger.info(
                    "Uploaded Graph 2 draft to Cloudinary (run_id=%s, public_id=%s, status=%s).",
                    run_id,
                    public_id,
                    draft_status,
                )
            return result
        finally:
            await tools.aclose()
            if model is not None:
                await model.aclose()


class PlanningCompletedIntegrationEventHandler:
    async def handle(self, event: PlanningCompletedIntegrationEvent) -> None:
        await send_email(event)
        await send_notification(event)


async def send_email(event: PlanningCompletedIntegrationEvent) -> None:
    plan_id = event.payload.get("planId")
    if not plan_id:
        logger.warning(
            "Email handler received planning-completed event without planId (run_id=%s); "
            "no email sent.",
            event.payload.get("runId", "unknown"),
        )
        print("Sending email for None")
        return
    logger.info("Email handler invoked (plan_id=%s).", plan_id)
    print(f"Sending email for {plan_id}")


async def send_notification(event: PlanningCompletedIntegrationEvent) -> None:
    plan_id = event.payload.get("planId")
    if not plan_id:
        logger.warning(
            "Notification handler received planning-completed event without planId "
            "(run_id=%s); no notification sent.",
            event.payload.get("runId", "unknown"),
        )
        print("Sending notification for None")
        return
    logger.info("Notification handler invoked (plan_id=%s).", plan_id)
    print(f"Sending notification for {plan_id}")


def _safe_failure_detail(value: object) -> str:
    if not isinstance(value, str):
        return "unavailable"
    return " ".join(value.split())[:300] or "unavailable"
