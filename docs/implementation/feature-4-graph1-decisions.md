# Feature 4: Graph 1 decisions

These decisions describe the intended Graph 1 delivery, not completed
implementation. The [F4 specification](../Specs/feature-4-agent-through-seven-tools.md)
and [MCP contract](../contract/feature-4/post-mcp-tools.md) define the API and
tool details. The [implementation plan](feature-4-graph1-implementation-plan.md)
records the milestones, dependencies and verification gates.

## Scope and model

- Graph 1 finds and proposes candidates, retrieves their menus, and presents
  the result for human review. The backend then saves the user's selection and
  reports it saved. This delivery does not start Graph 2 or return a schedule.
- Gemini is the temporary provider for research. `gemini-4-hydrogen` is a
  proposed model; availability, quota, and dependency compatibility must be
  verified before implementation. The model name and API key belong in backend
  configuration, never source control.
- Gemini Free experiments use synthetic data only. Do not send real user
  profiles, personal or sensitive information, or secrets to an external
  service. Structured output does not replace server-side validation.

## Graph and state

The proposed sequence is:

```text
load_context -> get_profile -> search_places
    -> score_candidates -> generate_day_framework
    -> validate_and_save_proposal -> get_menu
    -> save_snapshot_and_prepare_response -> END
```

Graph state passes run context, profiles, search results and proposal data
between nodes. It is not automatically persisted and must not be sent wholesale
to the model. Build an explicit prompt allowlist: exclude identities, secrets,
budgets, prices, menus, `priceLevel`, opening hours and information derived
from opening hours. The user also excluded `visitedPlaceIds`,
`startingPlaceId` and place descriptions from Graph 1 prompts; this does not
filter out visited places. These exclusions do not change trusted tool responses
or filters. The approved planning-data fields and outstanding bounds are in the
[candidate contract](../contract/feature-4/graph1-candidates.md). The model
must not read the database directly.

Call `get_profile` with `{"member":"group"}`. `search_places` persists a pool
of up to 50 IDs. Validate the model proposal against a closed schema and the
current pool before saving: it must contain 8-12 unique candidate IDs, scores
and reasons for all run-scoped aliases, and a valid day framework. The score
list is named `scores` in both the proposal and public response. Check
references and field constraints; schema compliance alone cannot prove that a
model's reasons are grounded. The user chose `dayFramework` as the sole
representation of suggested dates and times of day; do not duplicate it with
per-candidate `suggestedTimeOfDay`. See the
[working candidate contract](../contract/feature-4/graph1-candidates.md) for
illustrations and validation decisions still open.

The framework contains every run date exactly once with morning, afternoon and
evening arrays. Slots may be empty, but at least one candidate must be assigned
overall. Referenced IDs must belong to the proposal and appear at most once;
unassigned candidates remain available for user selection.
Because opening data is not provided to the model, a suggested slot may be
outside opening hours and is not a validated schedule.

Call `get_menu` once with `{"place":"candidate-shortlist"}` after saving the
validated proposal. Persist the complete menu snapshot and transition the run
to ready atomically, only if the proposal still matches. Never pass menu results
back into a model prompt.

## Human confirmation

The backend authenticates and authorizes the run owner and requires a matching
proposal and menu snapshot. `selectedPlaceIds` must contain 1-12 distinct
proposal IDs; `pinnedPlaceIds` must be a distinct subset of that selection.
Omitted candidates are removed.

Save `ConfirmedSelection` and `candidates_confirmed` together. The confirmation
endpoint returns `200` with the stored selection, without generating a draft.
Duplicate confirmations return `409`. How Graph 2 is started and how its result
is returned must be specified during its later integration.

## Run creation and service boundary

ASP.NET owns authentication, run ownership, planning context and persistent
state. The target architecture uses RabbitMQ commands and correlated replies;
PlannerAgent accesses the trusted context and writes results through an
authenticated internal boundary. A run ID or service secret alone is not proof
of user authorization.

`POST /agent/runs` requires a canonical UUID `Idempotency-Key` header, scoped to
the owner and stored as `ClientSubmissionId`. The same key and semantic request
must not create a second run; a different request with the same key returns
`409`. Recheck authorization before replay. If the matching run is still
processing, return `409 run-in-progress` with `runId` so its owner can query
the run. A `201` candidate response is only valid when the proposal is ready.

Snapshot the authenticated session's active group, membership, budgets and
profile data along with the run; reject invalid context rather than trusting
client-supplied identity. The precise command/reply schema, reliable dispatch,
internal API contracts, concurrent snapshot strategy and completed/failed
replay behavior remain to be designed before implementation.

## Limits and verification

The shared run budget remains 12 tool calls, two repair rounds and 90 seconds of
active execution. No automatic tool retry is assumed; any new attempt counts.
Failures must be explicit, not partial or success-shaped results.

Graph 1, run creation, proposal/snapshot writers and confirmation remain
unimplemented. Verify them with focused node and contract tests, authorization
and idempotency tests, and isolated PostgreSQL/RabbitMQ integration tests.
