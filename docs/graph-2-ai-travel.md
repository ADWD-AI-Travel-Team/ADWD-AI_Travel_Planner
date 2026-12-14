# Graph 2 - Itinerary Planning

## Status and purpose

This document describes the target Graph 2 design: generate a private itinerary
draft only after the user has confirmed candidate places. It is not a claim that
the full production flow is integrated. PlannerAgent now contains a
dependency-injected graph builder and typed state in
[`graph.py`](../src/PlannerAgent/app/agent/SchedulingGraph/graph.py) and
[`state.py`](../src/PlannerAgent/app/agent/SchedulingGraph/state.py). The
places-confirmed event invokes the graph with configured Cloudinary, MCP, and
Gemini adapters.

Graph 2 is a separate execution from candidate discovery. It starts with the
backend-confirmed candidate selection, produces an itinerary draft, and returns
it for the user's review. The graph does not perform the final Save or publish a
schedule to group members.

## Entry conditions and result

Graph 2 starts only when all of the following are true:

1. The authenticated owner has confirmed the candidate selection from Graph 1.
2. The backend has verified the run and resolved the trusted reference to its
   confirmed-context JSON object in private cloud storage; Graph 2 loads and
   validates that object.
3. Selected and pinned place IDs belong to that run; pinned places are selected.
4. The shared run budget has not expired or been exhausted.

The JSON object is the source of truth for the confirmed context. Graph 2 loads
it through a backend-only storage adapter using a trusted reference resolved
from the run; it must not accept an object path or public URL from the client or
model. Validate the object's schema and run/selection references before
planning. Missing, malformed, stale, or unauthorized context is an explicit
failure; do not silently fall back to an older in-memory copy.

The graph returns one of:

- `draft_ready`: a schema-valid draft whose backend validation passed.
- `limit_reached`: the best usable private draft plus a warning and known
  validation status.
- `failed`: no usable schema-valid draft could be produced.

None of these results means the plan is saved or group-visible. The user may
review and edit the draft; the final Save endpoint must independently
authenticate, authorize, validate, recalculate costs, and persist the submitted
revision before sharing it.

## Graph state

`Graph2State` is the state carried between LangGraph nodes. The state may hold
trusted backend data, but the complete state must never be serialized into an
LLM prompt. Build an explicit model-input object from the allowlisted fields.

| State field | Purpose | Visibility |
|---|---|---|
| `run_id` | Correlate this execution with the authorized planning run. | Backend only |
| `trip_request` | User-provided destination, dates, time window, and other trip instructions. | Model-eligible |
| `traveler_aliases` | Map each member's interests and planning values to run-scoped aliases such as `traveler-1`. | Use aliases to key any model-visible interests, caps, or costs; never expose member IDs |
| `confirmed_context_ref` | Trusted reference used to load the confirmed-context JSON. | Backend only |
| `confirmed_context` | Validated confirmed-context JSON, including candidates and confirmation selection. Selected candidates, IDs, and pinned IDs are derived from it when needed rather than stored again. | Backend source; project only task-relevant fields into `model_context` |
| `reference_data` | Authoritative menu/catalog data, travel-time results, weather, holidays, and other tool results. | Backend source; project only current-run results needed at each model step |
| `model_context` | Trip request, current itinerary, selected model-safe place summaries/interests/menu details, and stage-specific weather, travel, cap, cost, or sanitized validation feedback. | Model input; no direct user identifiers |
| `pending_planning_tools` | Model-selected tool order, saved before the initial schedule exists and consumed after it is schema-valid. | Backend only |
| `planning_tools_selected` | Distinguishes a completed selection with no tools from a selection not yet performed. | Backend only |
| `model_output` | Raw, untrusted itinerary JSON returned by the model. | Backend until validated |
| `validated_schedule` | Parsed schedule after closed-schema and reference checks. | Backend; safe to return as a private draft |
| `cost_summary` | Per-member and group totals from deterministic `compute_cost`. | Backend source; may be projected by alias for the cost-feedback revision |
| `validation_result` | V1-V5 result from deterministic `validate_plan`. | Backend; only sanitized feedback may be projected |
| `repair_feedback` | The latest sanitized schema or plan-validation violations. | Model input with direct identities removed |
| `best_draft` | Best schema-valid draft retained for a warning response if execution stops. | Backend/private response |
| `tool_calls`, `repair_rounds`, `active_execution_ms` | Shared monotonic run counters and active time. | Backend only |
| `status`, `warning`, `failure` | Terminal result and explicit error/limit information. | Backend; only the documented result is returned to the owner |

A typed state sketch:

```python
class Graph2State(TypedDict, total=False):
    run_id: str
    trip_request: dict[str, object]
    confirmed_context_ref: str
    traveler_aliases: list[str]
    traveler_interests: list[dict[str, object]]
    confirmed_context: dict[str, object]
    member_caps: dict[str, int]
    group_budget: int
    reference_data: dict[str, object]
    model_context: dict[str, object]
    revision_stage: str
    pending_planning_tools: list[str]
    planning_tools_selected: bool
    model_output: str | dict[str, object]
    validated_schedule: dict[str, object]
    schema_valid: bool
    schema_errors: list[str]
    cost_summary: dict[str, object]
    validation_result: dict[str, object]
    repair_feedback: list[dict[str, object]]
    best_draft: dict[str, object]
    tool_calls: int
    repair_rounds: int
    active_execution_ms: int
    status: str
    warning: str | None
    failure: dict[str, object] | None
```

The sketch is a target contract, not the current `AgentState`. Never put
provider credentials, access tokens, account/group/member IDs, names, email
addresses, raw profiles, unrelated account data, or client-supplied
identity/authorization data or budgets into `model_context`. Server-resolved
caps and task-relevant tool results may be included in a minimized, alias-based
projection.


### Node responsibilities

```mermaid
flowchart TD
    A([START: candidates confirmed]) --> B[load_confirmed_context_node]
    B --> C[get_weather_node]
    C --> D[planning_tools_node: select tools or none; no schedule yet]
    D --> E[repair_itinerary_node: generate and check initial schedule]
    E -- schema-valid --> F[planning_tools_node: execute selected tools and compute cost]
    E -- schema-invalid; repair available --> E
    E -- tool-informed revision is schema-valid --> G[validate_plan_node]
    E -- repair limit reached --> Z[return best usable draft + warning or explicit failure]
    F -- tool results ready; repair available --> E
    F -- repair budget exhausted --> G
    G --> H[update_best_draft_node]
    H --> I{Plan valid?}
    I -- yes --> J[save_draft_node: private draft]
    J --> K([END: draft_ready])
    I -- no; repair available --> F
    I -- no; repair limit reached --> L[return best draft + warning]
    L --> M([END: limit_reached])
    Z --> N([END: failed or limit_reached])
```

`repair_itinerary_node` owns schedule generation and model revisions.
`planning_tools_node` first selects tools before the initial schedule exists,
then executes the selected tools when the schedule is available. The model may
return `none` when it does not need additional planning data:

1. On its first entry, `planning_tools_node` asks the model to order
   `get_travel_time` and `compute_cost`, or return `none`, and stores its
   selection in `pending_planning_tools`. `planning_tools_selected` records
   that even an empty selection is complete. No backend planning tool is
   executed yet.
2. `repair_itinerary_node` generates the initial schedule and validates its
   schema and confirmed references. This initial generation does not consume
   a repair round.
3. `planning_tools_node` executes the saved choices at most once, with
   arguments built from the current schema-valid itinerary. If the model
   selected `none`, it skips optional travel-time lookup. The backend still
   calls `compute_cost` when needed to populate the required `costSummary`;
   `validate_plan` independently checks costs and budget rules.
4. If the repair budget allows, the graph calls `repair_itinerary_node` with
   the latest schedule and available tool results. It revises the schedule,
   validates schema and references, and consumes one repair round.
   Schema-invalid output is repaired there using sanitized schema feedback.
5. A schema-valid tool-informed revision proceeds to `validate_plan`. If the
   validator rejects it, call `planning_tools_node` again with the latest
   schedule and sanitized violations. That invocation may select tools or
   `none`; the per-invocation allowance resets, but shared run budgets do not.

The model may choose the order of the two tools or choose `none`, but cannot
provide their arguments or call either tool twice in one invocation. The first
`planning_tools_node` call only selects; the next call executes the saved
choices after a schedule exists. A `none` selection is not mistaken for an
unfinished selection or queried again for the same initial schedule.
`planning_tools_node` does not generate or revise schedules. Every schedule generated or revised by
`repair_itinerary_node` passes schema/reference validation before it can reach
tools or `validate_plan`. If the plan still fails after repair 2, return the
best available private draft with a warning; do not make a third model
revision. Schema-error repairs also consume this same shared two-repair
budget.

| Node | Kind | Responsibility |
|---|---|---|
| `load_confirmed_context_node` | Backend | Resolve the trusted cloud-object reference from the authorized run, load and validate its confirmed-context JSON, and reject missing, stale, unauthorized, removed, or mismatched place references. |
| `get_weather_node` | Backend tool | Obtain hourly rain probabilities and public-holiday information through `get_weather`; do not fabricate missing data. |
| `prepare_model_context_node` | Backend | Build a stage-specific, minimized model input from the trip request, relevant place summaries/interests/menu details, and needed current-run results such as weather, travel times, alias-based caps/costs, and sanitized feedback. Never pass all of `Graph2State`. |
| `planning_tools_node` | Model/tool orchestration | Before the initial schedule exists, let the model select tools or `none` without executing tools. Once a schema-valid schedule exists, execute saved selections; on later passes, the model may again select tools or `none`. Compute trusted cost when required for `costSummary`; call each tool at most once per invocation with backend-built arguments. It does not generate or revise schedules. |
| `repair_itinerary_node` | Model, bounded | Generate and schema-check the initial schedule on first entry; on later entries, revise the latest schedule using tool results or repair schema-invalid output using sanitized feedback. Initial generation does not consume a repair round; each revision or repair does. |
| `validate_plan_node` | Backend validator | Check V1-V5 using the final schema-valid schedule and trusted place, menu, travel, weather, cost, and budget data. It does not trust model claims. |
| `update_best_draft_node` | Deterministic | Retain the best schema-valid draft and its backend validation metadata for a bounded warning result. Never treat an invalid draft as saved. |
| `save_draft_node` | Backend/application | Persist or return a private draft and counters. It must not call the final Save operation or publish group-visible state. |

The graph has no separate itinerary-generation or schema-validation node.
After weather, `planning_tools_node` first selects tool order without calling
the tools. `repair_itinerary_node` then generates and schema-checks the initial
schedule. `planning_tools_node` executes the saved tool choices against that
schedule, then the graph returns to `repair_itinerary_node` for a bounded,
tool-informed revision before `validate_plan`. A failed validator result
becomes sanitized feedback for the next bounded pass.

## State transitions

1. **Load:** Verify the command, resolve the private cloud JSON reference from
   authorized run metadata, and load and validate the confirmed context. Graph
   2 never falls back to the original unconfirmed search results or an
   unvalidated local copy.
2. **Select tool order:** After weather, `planning_tools_node` asks the model
   to order the two planning tools and stores the choices; it does not execute
   them before a schedule exists.
3. **Initial schedule:** `repair_itinerary_node` generates the initial
   schedule and schema/reference-validates it internally.
4. **Current-schedule feedback:** `planning_tools_node` executes the saved
   tool choices using arguments built from that valid schedule. Each tool is
   called at most once in the node invocation.
5. **Revise and validate:** After both tool results are available,
   `repair_itinerary_node` revises once if repair budget remains and validates
   the output internally. The graph then runs backend V1-V5 validation. If no
   repair budget remains, validate the current schedule without another model
   revision.
5. **Route result:** If valid, end with a private draft. If invalid and repair
   budget remains, loop to `planning_tools_node` with the latest itinerary
   and sanitized violations. Otherwise return the best available private
   draft with a warning or an explicit failure.
6. **Return:** Return a private draft and its status/counters/warning, or an
   explicit failure. Only the later user Save flow can produce group-visible
   state.

Each model revision after initial generation consumes one repair round, whether
it responds to tool feedback, schema errors, or plan-validation violations.
The cap is two repairs for the entire run, including any earlier
candidate-stage repair. The tool-call limit is 12 attempted calls total across
both graphs; tool errors and malformed attempts count. The 90-second limit
covers active backend/model/tool execution and pauses while waiting for the
user's candidate confirmation. None of these counters reset when Graph 2
starts.

## Function layers

Worker/orchestration functions call the graph; graph nodes perform the
planning steps; tool functions are the only approved interface for protected
data reads.

| Function | Layer | Role |
|---|---|---|
| `validate_command(message)` | Worker | Validate command type, version, run ID, correlation ID, and payload before graph execution. |
| `dispatch_command(command)` | Worker | Route a confirmed-candidate command to `build_planning_graph()`. |
| `load_run_context(run_id)` | Application/backend | Resolve authorized run metadata and the trusted reference to its confirmed-context JSON object; do not accept caller identity, object paths, or budget values. |
| `build_planning_graph()` | Graph assembly | Define nodes, edges, conditional routing, shared execution budget, and terminal results. |
| `load_confirmed_context_node(state)` | Graph node | Load the confirmed-context JSON from private cloud storage through the backend adapter and verify its schema, run association, and candidate confirmation. |
| `get_weather_node(state)` | Graph node/tool adapter | Fetch weather before initial schedule generation. |
| `prepare_model_context_node(state)` | Graph node | Project the full backend state to a stage-specific R5 allowlist, including only needed current-run tool results and alias-based menu/prices/caps/costs. |
| `planning_tools_node(state)` | Graph node/model and tool orchestration | Let the model select one tool per request; execute each of `get_travel_time` and `compute_cost` at most once per invocation using backend-built arguments. Does not generate or revise schedules. |
| `repair_itinerary_node(state)` | Graph node/model | Generate the initial schedule on first entry, then revise or schema-repair the latest schedule using tool results or sanitized feedback; validate each output internally and count revisions against R4. |
| `validate_plan_node(state)` | Graph node/tool adapter | Invoke deterministic `validate_plan` for V1-V5. |
| `save_draft_node(state)` | Graph node/application | Return or persist the private draft; do not perform final Save or sharing. |
| `publish_reply(reply_to, correlation_id, result)` | Worker | Return the result/error to ASP.NET using the command correlation data. |
| `handle_processing_error(error, message)` | Worker | Classify explicit failures, apply bounded retry policy, and dead-letter exhausted/non-retryable deliveries. |

Tool adapters such as `get_menu`, `get_travel_time`, `get_weather`,
`compute_cost`, and `validate_plan` must validate arguments and use the
authenticated run context. Protected travel data must not be read directly
from a database, filesystem, or arbitrary URL. Model-provider calls must go
through a server-side provider adapter.

## R1-R5 and model-context boundary

- **R1:** Protected data is read through the seven allowlisted tools.
  Necessary current-run tool results may be projected to the model.
  `compute_cost` alone computes monetary values; the model cannot supply
  authoritative prices or totals.
- **R2:** Every model schedule passes the versioned closed schema and
  reference checks before `validate_plan`.
- **R3:** Candidate confirmation gates Graph 2. The draft stays private; the
  final user-edited version is independently checked by F6 before it can be
  saved/shared.
- **R4:** Enforce two repairs, 12 attempted tool calls, and 90 seconds of active
  execution in backend orchestration.
- **R5:** The model may receive minimized task-relevant data, including
  relevant menu details, weather, travel times, server-resolved caps, computed
  cost summaries, and sanitized feedback. Secrets, direct identities, raw
  profiles, and unrelated account data remain server-side; members are
  represented by run-scoped aliases.

### Model-context privacy boundary

`prepare_model_context_node` builds an explicit, stage-specific projection;
never serialize the complete state or confirmed-context JSON. Include the
latest schema-valid itinerary in a revision prompt. Current-run weather,
travel results, server-derived caps, cost summaries, and sanitized validation
feedback may be included when needed. Use run-scoped aliases and exclude
direct identifiers, credentials, raw profiles, unrelated account fields, and
client-supplied identity, authority, or budget values. Model output remains
untrusted: the backend must validate its schema and recompute cost regardless
of what the model returns.

## Current implementation boundary

The current Python
[`build_planning_graph()`](../src/PlannerAgent/app/agent/SchedulingGraph/graph.py)
assembles the Graph 2 nodes and bounded routing, and
[`AgentState`](../src/PlannerAgent/app/agent/SchedulingGraph/state.py) defines
its working state. Cloudinary, MCP, and Gemini adapters are implemented and
invoked from the places-confirmed event handler. A `draft_ready` result causes
the handler to publish `PlanningCompletedIntegrationEvent` with the `runId`.
Durable counter persistence, draft persistence/response delivery, and F6 Save
integration are not implemented here.
