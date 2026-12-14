# Agent through the seven tools

Status: normative for implementation · Owner: team · Feature of: AI Travel Planner

Team scope decision (approval required): every planning run is bound to an
authorized active group; a group may contain only its creator for a solo trip
and may be reused across multiple plans. The course project brief explicitly
includes both individual and group budgets; confirm this narrower group-only
scope with the product owners/instructor before claiming full project-scope
compliance.

## Goal

Build a travel-plan draft with a real backend model while ensuring all travel data access and money calculations happen through the seven validated backend tools.

## Fixed rules R1-R5

These rules are normative and may not be weakened in an implementation or test.

1. **R1 - Tool-only data and code-only money.** The backend is the only
   component that may read profiles, catalog/menu data, matrix data, weather,
   holidays, budgets, or schedules; every such read is made through the seven
   allowlisted tools. Graph 2 may also load its confirmed-context JSON from
   private cloud storage through the authorized backend adapter; that artifact
   contains only current-run context and data previously obtained through the
   approved flow. The model may receive the minimum validated, current-run
   tool results needed to plan and revise a schedule. It never reads the
   database, filesystem, network, provider output unrelated to the current run,
   or arbitrary code. `compute_cost` is the only source of computed monetary
   values; model-proposed prices and totals are never authoritative.
2. **R2 - Schema before validator.** Every candidate proposal and schedule draft
   produced by the model must pass a versioned closed JSON schema and
   reference-boundary validation before it is displayed or passed to
   `validate_plan`. Unknown fields, invalid IDs, missing fields, cost fields,
   and model-supplied identities are rejected. Schema failures enter the repair
   cycle rather than bypassing validation.
3. **R3 - Backend confirmation and Save gate.** Candidate confirmation and
   schedule review are both human confirmations. A confirmed candidate set is
   required before schedule generation. The final submitted revision is
   revalidated in the backend by F6 before it can become a saved, shared
   schedule. No agent draft is published before Save, and no tool or preview
   result changes saved/group-visible state.
4. **R4 - Finite execution.** A run has at most 2 repair rounds, 12 attempted
   tool calls, and 90 seconds of accumulated active backend/model/tool
   execution. Candidate-confirmation wait time is excluded. Counters are
   monotonic and backend-enforced. Each limit has a fake-model/no-network test
   and returns a private red-warning draft or explicit failure.
5. **R5 - Backend secrets and user privacy.** Model/provider credentials exist
   only in backend secret configuration. The browser/React bundle must contain
   no key or provider secret. The model may receive minimum, current-run
   planning data, including relevant place summaries and interests, necessary
   menu details/prices, weather, travel times, server-resolved budget caps,
   computed cost summaries, and sanitized validation feedback. It must not
   receive account/group/member
   identifiers, names, email addresses, session tokens, API keys, raw profiles,
   unrelated account data, client-supplied identity/authorization context, or
   client-supplied budget values. Only server-resolved caps may be provided.
   Group members are represented only by run-scoped aliases.

## Scope

### In

- Start an authenticated planning run for a group selected from the authenticated member's group memberships.
- Support a one-member group for a member planning alone.
- Collect candidate places and score them against each member's interests.
- Wait for the member's candidate confirmation before creating the itinerary.
- Build and repair a JSON schedule through the seven tools.
- Enforce at most 2 repair rounds, 12 tool calls, and 90 seconds of active execution.
- Return the best available draft with a red warning when a limit is reached.
- Keep model credentials on the backend, pseudonymize member identities, and log tool activity without logging credentials or names/emails.

### Out

- The candidate-selection and Save screens themselves; the interaction contract here connects to the two confirmation gates in F5.
- Final validation and publication. Save must use the backend validator in [F6](./feature-6-backend-validator.md).
- Manual schedule creation, group administration, budget editing, collaborative editing, reporting, or analytics dashboards.
- A free-form chat interface or unrestricted model-generated database queries.
- Model-generated or model-accepted costs.

## Flow

1. A signed-in member either joins a group through an invitation or creates a group. For a solo trip, the member creates a group containing only themselves. The member configures the group total and each member's cap, selects a suitable group as active, and starts a run with travel dates, a daily time window, and a starting place. The same group may be used for multiple plans; each plan starts a separate run and planning session.
2. The backend creates an opaque `runId`, associates it with the authenticated account and server-resolved group context, and calls the candidate tools.
3. The model proposes 8–12 eligible places. It provides a 0–10 score and one sentence of evidence-based reasoning for each member/place pair, plus a suggested time-of-day frame. The orchestrator validates and persists this shortlist, then retrieves the complete menus for exactly those places in one bulk `get_menu` call before returning the candidate response. Menu data, especially prices, is not sent back to the model.
4. The run pauses while the user removes or pins candidates and confirms the selection. No itinerary is built before this confirmation. User wait time does not consume the 90-second active-execution budget.
5. After confirmation, Graph 2 reads the persisted confirmed selection and menu
   snapshot; it does not call `get_menu` again. Save-time validation checks
   current catalog data. The backend fetches weather and holiday data through
   `get_weather`.
6. On its first entry, `planning_tools_node` asks the model to order
   `get_travel_time` and `compute_cost`, then saves that order without calling
   either tool because no schedule exists yet. `repair_itinerary_node` then
   generates the initial schedule using confirmed context and weather, and
   validates its schema and confirmed references internally. This initial
   generation does not consume a repair round. The next `planning_tools_node`
   entry executes the saved tool choices, at most once each, with
   backend-built arguments from the current schema-valid schedule.
   `planning_tools_node` never generates or revises schedules. After tool
   results are available, `repair_itinerary_node` revises the latest schedule
   if the shared repair budget allows and checks every model output internally
   before `validate_plan`. Schema-invalid output returns to the bounded repair
   node with sanitized feedback. After a failed plan validation, the graph
   repeats the tool-and-revision pass with the latest schema-valid itinerary
   and sanitized violations. All actual repairs/revisions share the same
   two-round limit.
7. The agent returns an unsaved draft. The user reviews and may edit it. The draft is never shared by this feature; pressing Save invokes F6, which validates the final submitted revision again.
8. If the 12-call or 90-second limit is reached, the backend returns a best
available draft with a red warning only when the relevant phase's contract
allows it. Before Graph 1 is ready, return an explicit failure instead. A
warning does not mean a draft passed validation or was saved.

Tool selection is model-directed: the model chooses one currently available
tool per request, while the backend constructs and validates its arguments.
The model does not generate schedules in `planning_tools_node`; schedule
generation and revision are handled by `repair_itinerary_node`. Model-visible
data comes only from the user request, the validated confirmed-context
artifact, and current-run tool outputs projected under R5; every tool call is
subject to this contract.

## Contract

### Session and privacy rules

- These rules implement R5. They are more specific than UI or model-prompt conventions.
- Agent endpoints require a valid authenticated session. A missing session returns `401`.
- The server derives the account, active group, membership, interests, and budgets from authenticated server state. Tool arguments and request bodies cannot select another user or group.
- For Graph 1 run reads, confirmation and replay, authorize the owner against
  the run's original group, not the current active group. An unauthenticated
  caller receives `401`. A missing run or a non-owner accessing a run ID
  receives `404`; an owner who is no longer in the original group receives
  `403` without run data. Changing active group alone does not remove access.
  Replay keys are owner-scoped: another owner's identical key is not a match
  and must not reveal that owner's run.
- After checking owner membership, compare the original group's current member
  set with the run's frozen member set for reads, confirmation and replay. If
  they differ, return `409 planning-context-changed` without candidate data,
  snapshots or confirmation. A new run for the changed group needs a new key.
  If the sets match, continue normally. Later interest or budget edits do not
  alter the run snapshot; existing budget validation remains applicable.
  Protect these checks against concurrent membership changes. Before committing
  ready state, Core must recheck owner and member set within the transaction
  that protects that transition. The exact isolation/locking strategy must be
  reviewed and verified against the actual writers.
- The model and tool schemas never receive `accountId`, `groupId`, email, display name, session cookie, access token, or API key. Group members are represented to the model using run-scoped aliases such as `traveler-1`.
- For Graph 1, the model-visible prompt contains only the user's trip request,
  checked place summaries/tool results needed to score or frame places, and
  member interests. It excludes budgets, catalog/menu prices, raw profiles,
  direct identifiers, and secrets. Graph 1 also excludes `priceLevel` and
  information derived from opening
  hours from prompts. Trusted tool results and permitted filters are unchanged.
  The day framework can suggest a closed time and is not proof of opening-hour
  compatibility.
- For Graph 2, the model-visible prompt may contain the user's trip request, checked
  trip-relevant place summaries, interests, and the minimum validated
  current-run tool results needed for planning and bounded revisions. This may
  include relevant menu data/prices, travel times, weather/holidays,
  server-resolved caps, computed cost summaries, and sanitized validation
  feedback. Members are represented by run-scoped aliases. The prompt must not contain account/group
  IDs, member IDs, names, emails, session tokens, API keys, raw profiles, or
  unrelated account data. Tool results in a prompt do not make model-generated
  prices or totals authoritative; the backend still recalculates them.
- The provider/model is called only from the backend. Credentials are read from backend secret configuration and are never returned to the browser or written to prompts, tool logs, or traces.
- The `/mcp/tools` endpoint requires `X-MCP-Secret-Key` from the Python
  PlannerAgent. The browser must never receive or send this secret, and its
  value must not appear in frontend configuration, prompts, traces, or logs.
- Core validates both the MCP service secret and the server-resolved run
  owner/context. Possession of a run ID alone or a secret header alone is not
  authorization to read or execute planning data.
- Tool argument objects use closed JSON schemas (`additionalProperties: false`). Every argument is validated before execution. Identity and group context are injected as trusted server-side context, never accepted as tool arguments.
- Tool-call results and run logs contain no secrets or direct account identifiers. Access to run details and logs is restricted to the run owner and authorized operations staff.

### Public HTTP conventions

- Every Graph 1 response, including errors and `303`, uses
  `Cache-Control: no-store`; JSON uses UTF-8. Clients may ignore additive
  response fields.
- Both run creation and candidate confirmation require `X-CSRF-TOKEN`. If
  `Origin` is present, it must exactly match the configured frontend origin.
  A missing/invalid token or disallowed origin returns
  `403 security-validation-failed` without changing state. GET does not
  require a CSRF token.
- Run creation requires the selected canonical UUID `Idempotency-Key`;
  confirmation does not require that header and duplicate confirmation remains
  a `409`.
- Graph 1 Problem Details `type` is
  `https://ai-travel.example/problems/{code}`, consistent with the MCP URI
  convention. The `.example` domain is a placeholder identifier, not a claim
  that a documentation page is reachable.

### `POST /agent/runs`

Starts candidate collection for a new plan.

The request requires a canonical UUID `Idempotency-Key` header. The key is
scoped to the authenticated owner and stored as the planning session's client
submission ID. Reusing the key with the same semantic request must not create
a second run; reusing it with different request content returns `409`. Replay
must recheck authorization. If a matching run is still processing, return
`409 run-in-progress` with its `runId` in the Problem Details extension so
the authorized owner can check its status with `GET /agent/runs/{runId}`.
For the same key and semantic request after processing ends, including ready,
confirmed or failed runs, return `303 See Other` with
`Location: /agent/runs/{runId}`. Do not create or rerun a run. The authorized
client reads its current state through GET; a failed run exposes a safe failure
code there. To start a new attempt after failure, use a new key. Recheck
authorization on replay and on GET.

The owner-scoped key remains associated with the existing run for as long as
its planning session is retained; it does not expire after 24 hours. Starting a
new run, including after failure, requires a new key. Session deletion,
retention and key reuse after deletion are outside this contract decision.

Compare request semantics using a fingerprint of the validated `dates`,
`dailyWindow.startTime`, `dailyWindow.endTime` and `startingPlaceId`. Represent
validated dates chronologically and times as `HH:mm`; compare the starting
place ID exactly as resolved from the source. JSON property order and whitespace
do not change the fingerprint. Validation occurs before canonicalization;
normalization must not make an invalid request valid.

Fingerprint version 1 serializes the UTF-8 JSON array
`["graph1-request-v1", dates, startTime, endTime, startingPlaceId]` in that
fixed order and stores its SHA-256 hash and version. Core must use a stable
versioned serialization and retain either the canonical value or the validated
fields for equality checks; hash equality alone is insufficient. Preserve the
exact starting-place ID without trimming, case conversion or Unicode
normalization.

The active group is not part of the request body or fingerprint. On replay,
use and authorize the existing run's original group context even if the caller
has since changed active group; never retarget the run. Creating a run for the
new active group requires a new key. Persist the session, frozen context, run
and outgoing command in one transaction. If a concurrent same-owner/key
creation loses the unique-index race, roll it back and read the winner in a new
transaction; authorize its original group before comparing the validated
request and applying the existing replay rules. Do not publish a second
command. Verify the transaction and serialization against real race tests.

Graph 1 HTTP failures use `application/problem+json` with `type`, `title`,
`status`, `detail`, `instance` and stable `code`, following the
[MCP error convention](../contract/feature-4/post-mcp-tools.md). The HTTP
status and `status` agree. Details must not reveal raw model output,
profiles, credentials or exceptions. `run-in-progress` additionally includes
the authorized `runId`. Remaining error codes are still open.

Selected Graph 1 error codes, in addition to the candidate-stage limits
defined below:

| HTTP | Code | Condition |
| --- | --- | --- |
| `400` | `invalid-json` | The request body cannot be parsed as JSON. |
| `400` | `invalid-agent-request` | The run-creation body or header is invalid. |
| `400` | `invalid-candidate-confirmation` | The confirmation body is invalid. |
| `401` | `unauthenticated` | No valid session. |
| `403` | `group-membership-required` | The run owner has left the run's original group. |
| `403` | `security-validation-failed` | CSRF token is missing/invalid or Origin is disallowed. |
| `404` | `run-not-found` | The run does not exist or is not owned by the caller. |
| `404` | `starting-place-not-found` | The run's requested starting place is unknown. |
| `409` | `idempotency-key-reused` | The same owner/key is reused for different request content. |
| `409` | `candidate-confirmation-already-recorded` | The run has already been confirmed. |
| `409` | `candidate-proposal-not-ready` | Confirmation cannot proceed because the run or matching snapshots are not ready. |
| `409` | `candidate-catalog-changed` | Relevant catalog data changed between staging and the ready commit. |
| `422` | `budget-not-configured` | Group total or a member cap is missing. |
| `422` | `insufficient-candidates` | A completed search has fewer than eight eligible places. |
| `503` | `worker-interrupted` | A claimed worker was interrupted before completion. |
| `503` | `candidate-dispatch-timeout` | The command was not claimed within its waiting deadline. |
| `500` | `internal-error` | An unexpected internal failure; details must be safe. |

`run-in-progress`, `planning-context-changed` and the candidate-stage codes
retain their previously specified statuses. Specific MCP errors keep the MCP
contract's mappings.

Request:

```json
{
  "dates": ["2026-12-10", "2026-12-11"],
  "dailyWindow": {
    "startTime": "09:00",
    "endTime": "21:00"
  },
  "startingPlaceId": "place-start"
}
```

Rules:

- The request is a closed object requiring `dates`, `dailyWindow` and
  `startingPlaceId`. `dailyWindow` is closed and requires `startTime` and
  `endTime`. Missing, null, wrong-type or unknown fields return `400`.
- The request contains no `userId`, `accountId`, or `groupId`.
- The backend resolves the active group from the authenticated server session. It must contain the caller and have a configured total and a cap for every current member. A one-member group is valid when its creator has configured both the group total and their own cap.
- A group may be bound to multiple agent or manual planning sessions. Each request creates a distinct session bound to the current group context; an active-group change never retargets an existing session.
- At planning-session creation, persist the resolved member set and budget context as the session-start snapshot. F6 later rejects changed membership with `409 planning-context-changed`; cap/total changes are revalidated against current values at Save.
- `dates` contains 1–7 valid local dates in exact `yyyy-MM-dd` format, strictly
  increasing and consecutive. No additional prohibition on past dates is
  selected here.
- Times are exact `HH:mm` in `Asia/Ho_Chi_Minh`, from `00:00` through `23:59`.
  The end must be later than the start on the same day; `24:00` and overnight
  windows are not accepted by this public request.
- `startingPlaceId` must be a nonblank string and match a known catalog or
  travel-matrix location exactly. Do not silently trim or alter it. Malformed
  input returns `400`; a well-formed but unknown ID returns
  `404 starting-place-not-found`.
- Unknown fields, including the removed `budgetMode` and `personalBudgetVnd` properties, return `400`.

Responses:

- `201`: candidate proposal is ready; response includes a `runId` and 8–12 candidates.
- `202`: the run and outgoing command are durably committed but the run is
  still collecting candidates after the initial request's wait. Return
  `{ "runId": "...", "status": "collecting_candidates" }` and
  `Location: /agent/runs/{runId}`. This means accepted, not candidate-ready;
  the status may change immediately after the response is built.
- `303`: an authorized replay refers to an existing run that is no longer
  processing; `Location` identifies the GET endpoint for its current state.
- `200`: a time/tool limit was reached after an eligible best available draft
  was produced in a later phase whose contract permits it. This is not a Graph
  1 creation response: Graph 1 must not return a success-shaped candidate
  response before its proposal and matching snapshots are ready.
- `400`: malformed JSON, unknown properties, or invalid dates/times.
- `401`: no session.
- `403`: no valid active group membership.
- `422 budget-not-configured`: the active group's total or a current member's cap is not configured; reject before creating a run or calling a model.
- `404`: starting place is unknown.
- `409`: the idempotency key was reused with different request content, or a
  matching request is still processing (`run-in-progress`, with `runId`), or
  the original group's member set changed (`planning-context-changed`).
- `422 insufficient-candidates`: a completed candidate search found fewer than 8 eligible candidates;
  no place may be invented to fill the list. If a limit stops an incomplete
  search first, return the applicable explicit candidate-stage limit error.
- `503 provider-unavailable`: the model provider is unavailable or its quota
  is exhausted before a candidate result is ready; do not retry automatically.
- `503 model-input-too-large`: the serialized UTF-8 Graph 1 planning-data
  projection exceeds 262,144 bytes; do not truncate it or call the model.
- `502 candidate-repair-limit`: the Graph 1 proposal remains invalid after the
  available repair rounds. See the [candidate contract](../contract/feature-4/graph1-candidates.md).
- `504 candidate-time-limit`: the active time limit expires before Graph 1 is ready.
- `503 candidate-tool-limit`: another tool call is needed after the 12-call
  budget is exhausted; call 13 is not executed. Completing with exactly 12
  calls remains allowed.
- `503 worker-interrupted`: a claimed worker was interrupted before completing
  the run; do not automatically rerun it.

After committing the initial run and outbox command, the creation request waits
up to 20 seconds of wall-clock time for completion. If the run becomes ready,
return `201`; if it fails, return its applicable error; if it is still
collecting when the wait ends, return `202` as above. The `202` server body is
a closed object with only `runId` and `status`; clients may ignore additive
fields. Recheck authorization and membership before returning run data. This
20-second HTTP wait does not reset or replace the separate 90-second active
execution budget. Same-key in-progress replay remains `409`; it does not
replay `202`.

The database remains authoritative if a completion notification is lost;
check the persisted state before returning `201`, `202` or a failure.
As a client UX recommendation, poll GET initially after `202`, then about
every two seconds while collecting; stop when the run leaves collecting, the
user cancels or the view closes. A client may back off on network errors but
must not automatically create a new run or key. Polling does not guarantee
completion within a fixed time.

If the command is still unclaimed 5 minutes after the run/outbox commit, fail
the run with `candidate-dispatch-timeout` (`503` if the initial HTTP request
can still return it). Claim and timeout must be mutually exclusive and checked
using the database clock. A command that arrives after failure must not launch
the graph. Once claimed before the deadline, the run follows the lease and
active execution limits instead. The recovery process records the timeout when
infrastructure is available; detection need not occur at exactly 5 minutes.

Successful candidate response:

```json
{
  "runId": "run-opaque-id",
  "status": "awaiting_candidate_confirmation",
  "candidates": [
    {
      "placeId": "place-123",
      "name": "City History Museum",
      "category": "museum",
      "district": "District 3",
      "address": "Example address",
      "indoorOutdoor": "indoor",
      "openingHours": {
        "mon": [], "tue": [], "wed": [],
        "thu": [{"opensAt": "09:00", "closesAt": "17:00"}],
        "fri": [], "sat": [], "sun": []
      },
      "priceLevel": 2,
      "scores": [
        {
          "travelerAlias": "traveler-1",
          "score": 8,
          "reason": "The museum category matches the member's stated interest in history."
        }
      ],
      "menuItems": [
        {
          "itemId": "item-123",
          "name": "General admission",
          "kind": "ticket",
          "priceVnd": 40000
        }
      ]
    }
  ],
  "dayFramework": [
    {
      "date": "2026-12-10",
      "morning": ["place-123"],
      "afternoon": [],
      "evening": []
    }
  ],
  "warning": null
}
```

This example is abbreviated; a successful proposal contains 8–12 candidates.
The model-generated candidate proposal is validated before menu retrieval and
does not contain `menuItems` or catalog display fields. The server enriches
the response with catalog fields and the trusted `get_menu` snapshot. The
approved display fields and remaining questions are in the
[candidate contract](../contract/feature-4/graph1-candidates.md). Each candidate
has one score and reason per current trip member. The shortlist contains no
model-invented place or menu identifier. Menus are not added to a model prompt.
The `201` output uses the closed server-side schema in that contract, with
`status: "awaiting_candidate_confirmation"` and `warning: null`. Clients
should ignore unknown response fields for forward compatibility.
Candidate and slot order preserve the model proposal, scores follow stable
member alias order, framework days are chronological, and menu items follow
`get_menu` order. Later authorized reads reproduce the same ordering; the
candidate and slot order do not imply a verified ranking or itinerary.
Persist the approved catalog display fields and complete menu snapshot against
the same proposal before transitioning to ready; the initial response and
authorized later reads use these historical snapshots, not live enrichment.
The snapshot must not be treated as proof that current catalog data is unchanged.

### `POST /agent/runs/{runId}/candidate-confirmations`

For the Graph 1 delivery, records the first human confirmation and stops.
It does not start schedule generation. Graph 2 integration and its start
contract are future work.

Request:

```json
{
  "selectedPlaceIds": ["place-123", "place-456"],
  "pinnedPlaceIds": ["place-123"]
}
```

Rules:

- The request is a closed object requiring both `selectedPlaceIds` and
  `pinnedPlaceIds` arrays. Missing, null or unknown fields return `400`; do
  not substitute an empty array.
- `selectedPlaceIds` contains 1–12 distinct IDs from this run's candidate proposal.
- `pinnedPlaceIds` may be empty; its distinct IDs must be a subset of
  `selectedPlaceIds`. Every pinned place must appear in the generated draft;
  every candidate omitted from `selectedPlaceIds` must not appear.
- A place outside the candidate proposal returns `400`; this endpoint cannot add a candidate.
- Confirmation requires available menu and catalog snapshots matching the
  current proposal.
- Confirmation is accepted once. A duplicate confirmation returns `409`.
- Persist the selection and the `candidates_confirmed` status atomically.
- Preserve the submitted order of each array in storage and subsequent reads;
  this does not define itinerary order.
- For concurrent valid confirmations of the same run, only one succeeds; the
  other receives `409 candidate-confirmation-already-recorded`.

Responses:

- `200`: returns `{ "runId": "...", "status": "candidates_confirmed", "confirmation": { "selectedPlaceIds": [...], "pinnedPlaceIds": [...] } }` after the selection is saved. The server response and nested `confirmation` are closed objects; clients may ignore additive fields.
- `400`: malformed body, duplicate IDs, selected/pinned mismatch, or an ID not in this run's shortlist.
- `401`: no session.
- `403`: run owner is no longer a member of its group.
- `404`: run does not exist or caller is not its owner.
- `409`: candidates have already been confirmed, a matching snapshot is
  unavailable, the run is not awaiting confirmation, or membership has changed
  (`planning-context-changed`).

No schedule is built by this endpoint in the Graph 1 delivery. A later Graph 2
contract must describe how generation starts and how its result is returned.

### `GET /agent/runs/{runId}`

Returns the current run result to its owner.

- `200`: the run was read successfully; it does not mean planning succeeded.
- `401`: no session.
- `403`: the owner is no longer a member of the run's original group.
- `404`: run is missing or caller is not its owner.
- `409 planning-context-changed`: current membership differs from the frozen
  member set; no candidate result or confirmation is returned.

For Graph 1, every authorized `200` has `runId`, `status`, `repairCount` and
`warning`. `repairCount` is an integer from 0 to 2 and `warning` is null.
Additional fields depend on the state:

| State | Additional fields |
| --- | --- |
| `collecting_candidates` | None; no `candidates` or `dayFramework` because the result is not ready. |
| `awaiting_candidate_confirmation` | `candidates` and `dayFramework` from the proposal and matching snapshots. |
| `candidates_confirmed` | The same candidate data and `confirmation` with saved `selectedPlaceIds` and `pinnedPlaceIds`; no schedule. |
| `failed` | `error: {"code": "..."}` containing a safe failure code; no incomplete proposal or menu. |

Authorization and the member-set comparison are checked on every read. The
server emits only the fields listed for each Graph 1 state and uses the
candidate and framework structures from the `201` contract. The confirmation
object contains only `selectedPlaceIds` and `pinnedPlaceIds`; the failed error
object contains only `code`. Clients should ignore unknown response fields for
forward compatibility. Graph 2 states and warnings remain to be specified.

On a Graph 1 failure before readiness, persist `failed` with its safe error code
for an existing run. If that state cannot be persisted, surface and log the
persistence failure rather than claiming success. Crash recovery and concurrent
state transitions remain to be designed.

Run status values are `collecting_candidates`, `awaiting_candidate_confirmation`, `candidates_confirmed`, `generating_schedule`, `draft`, `limit_reached`, and `failed`. A draft returned with `limit_reached` is not considered validated or saved.

### Seven tool contracts

Every tool is a backend JSON function with its own closed input schema. `runId` and the authenticated context are attached by the orchestrator and are not model-supplied arguments.

All seven tools and their shared `POST /mcp/tools` envelope are specified in
the single normative
[`post-mcp-tools.md`](../contract/feature-4/post-mcp-tools.md) contract. The
table below summarizes those contracts; the shared contract is the source of
truth for each tool's exact arguments, results, errors, ordering, and call
accounting.

| Tool | Model-supplied arguments | Result and rules |
| --- | --- | --- |
| `get_profile` | `member` | Returns each current member's run-scoped alias, interests, and visited place identifiers, read from the session's frozen member snapshot. `"group"` returns every member; a traveler alias returns that member. Never returns account IDs, names, email addresses, or unrelated profile fields. |
| `search_places` | Optional `type`, `district`, `setting`, `priceLevel`, `date`, and `time`. | Returns only checked, active HCMC places eligible for planning, using the same eligibility policy as the F1 places endpoint: usable hours, known ticket price, a valid menu with at least one item, and a known indoor/outdoor classification. `setting` accepts only `"indoor"` or `"outdoor"` and applies an exact filter. `date` plus `time` matches "open at that local instant"; final scheduled stops are still revalidated by F6. At most 50 results per call, ordered by place ID. |
| `get_menu` | `place` | Returns the supplied checked menu items or tickets for a place, each with item ID, display name, kind, and integer VND unit price. The reserved value `"candidate-shortlist"` returns all places in the persisted, schema-validated 8–12-place proposal in one call before candidate confirmation. After confirmation, Graph 2 filters the persisted menu snapshot to the user's selection and does not call `get_menu` again. The PO supplies 3–8 items for restaurants/cafes/bars/malls; attractions may have one valid item, including free entry at 0 VND. Planning requires at least one valid linked item, not a universal minimum of three. Do not invent, pad or truncate items. If any proposal place is missing or ineligible, fail the whole call; do not return a partial array. |
| `get_travel_time` | `fromPlaceIds`, `toPlaceIds` | Returns precomputed motorbike travel durations for equal-length, index-paired origin/destination arrays. It does not call a live routing service or estimate a missing matrix value. |
| `get_weather` | `startDate`, `endDate` (maximum 7 consecutive local dates) | Returns one ordered day entry per requested date, each with exactly 24 rain probabilities for local hours 00:00–23:00, plus public-holiday information from the configured weather/holiday source. |
| `compute_cost` | Schedule days/stops and item selections by run-scoped traveler alias, item ID, and quantity. No costs, prices, user IDs, group IDs, or budgets. | Deterministic backend code looks up prices from the catalog and the planning session's total budget and member caps from trusted planning context, then returns member and group totals only. V4 budget-limit violations are reported by `validate_plan`. It does not call a model. |
| `validate_plan` | Schema-valid schedule days/stops/item selections. No costs, user IDs, group IDs, or client-supplied reference data. | Deterministic backend code returns `valid` and named V1–V5 violations using trusted session/context data. It does not call a model. The final Save still invokes F6 independently. |

Tool execution rules:

- Every tool validates argument types, required fields, ranges, IDs, list sizes, and unknown properties before reading data.
- `get_profile`, `compute_cost`, and `validate_plan` use the authenticated run context, never an identity from model arguments.
- `compute_cost` is the only source of computed money values. The model's own totals, estimates, or budget claims are not accepted or used by the backend.
- `validate_plan` is not a substitute for the F6 Save-time validator. No run result can set a schedule's saved/shared status.
- A malformed tool call is an explicit tool error and still consumes one tool call from the run budget.
- Each stop may contain independent item allocations for multiple travelers.
  A member may choose a different menu item from another member at the same
  place; for example, traveler-1 may choose Phở while traveler-2 chooses Bún
  bò. Members may also choose the same item. Item quantities belong to the
  specified traveler, not to the stop or the whole group.

### Model output schemas

The candidate proposal and schedule draft are validated against versioned JSON schemas before being displayed or passed to `validate_plan`. R2 forbids using schema-invalid model output as if it were a valid schedule.

Candidate output requires:

- 8–12 distinct `placeId` values from tool results.
- For each place and each run-scoped traveler alias, an integer score from 0 through 10 and exactly one concise evidence-based sentence.
- Each `reason` is 1–300 Unicode code points after trimming. If a member has
  no interests, the model must use a neutral score of `5` for that member on
  every candidate and explain that interests were not provided. The backend
  checks the score and reason format; schema validation cannot prove the
  reason's meaning. Display the reason with the placeholder score.
- A `dayFramework` grouping candidate references by run date and broad
  morning, afternoon and evening slots. Do not generate a separate
  `suggestedTimeOfDay` per candidate.
- Include each run date once with all three slot arrays. Slots may be empty,
  but at least one candidate must appear in the framework overall. Every
  referenced ID must belong to the proposal and appear at most once across
  all dates and slots. Unassigned candidates remain selectable.
- No extra properties, invented place/item IDs, cost totals, user IDs, group IDs, names, or emails.

Schedule output requires:

- The F6 schedule shape: dates, ordered stops, place IDs, local start/end times, and selected item IDs/quantities assigned to run-scoped traveler aliases.
- Each traveler has independent item allocations. The schedule must not assume
  or invent a single shared dish for all travelers. Different allocations may
  use different items from the same stop menu.
- Every place and item reference must have appeared in the current run's tool results; every place must be in the user-confirmed candidate set.
- Every pinned candidate must appear and every removed candidate must be absent. A mismatch is treated as schema/reference failure and counts toward the repair limit.
- No calculated totals, budget overrides, opening-hours values, outdoor/indoor values, travel durations, or weather values.
- Unknown fields, invalid types, missing required fields, and invalid identifiers fail schema/reference validation before `validate_plan` is called.
- Before handing the draft to F6, the backend maps run-scoped traveler aliases to current server-side member IDs; the model never supplies account identifiers.

Schema-validation errors are shown to the model as repair feedback and count toward the repair-round limit. They are never passed to `validate_plan` as valid schedules.

For Graph 1, send sanitized error types and locations with the allowed planning
input, not raw invalid model output or excluded data. Do not persist or display
an invalid candidate proposal or call `get_menu` for it. If repairs are
exhausted, return the explicit candidate repair error; if the active time limit
expires before readiness, return `504 candidate-time-limit`. The run recovery
contract remains open.

### Run limits and warnings

- These limits implement R4 and must be enforced in orchestration, never by prompt instructions or frontend timers.
- **Tool calls:** at most 12 authorized attempts of the seven tools for one run,
  across candidate collection, schedule generation, and all repairs. Reserve
  each slot before validating arguments or executing; malformed attempts and
  tool errors consume a slot. Unauthorized requests do not change the counter.
  At the limit, further requests are rejected and audited without executing or
  increasing the reserved count beyond 12. UI reads and confirmation do not
  count as tool calls.
- **Repair rounds:** at most 2 model repair cycles across the complete run. A cycle is one model revision after the initial candidate/schedule output in response to schema or tool validation feedback. Candidate-stage and schedule-stage repairs share this same cap; every tool call within a repair cycle still counts toward the 12-call maximum.
- **Execution time:** at most 90 seconds of accumulated active execution for one
  run. Count Core/worker processing, tool calls, provider wait and repair from
  the initial POST onward; exclude outbox/queue wait, user-confirmation wait
  and client GET/replay wait. Persist segments without double-counting overlaps.
  Graph 2 shares the remaining budget. A result arriving after the active
  deadline must not commit. The clock/accounting protocol remains to be designed.
- When a tool-call or time limit stops the run, return an eligible best
  available result with `status: "limit_reached"` and a red `TOOL_CALL_LIMIT`
  or `TIME_LIMIT` warning only where the phase contract permits it. Before
  Graph 1 readiness, return an explicit failure rather than a candidate response
  without both snapshots. Candidate-stage limit errors use the mappings above.
- If two repairs do not produce a schema-valid and tool-validated schedule, return the best available draft with `status: "limit_reached"` and warning code `REPAIR_LIMIT`, including known violations.
- A red-warning draft is always private and unsaved. The normal F6 Save validator must run on the final user-edited version before any sharing.
- Limits are enforced in backend orchestration, not by prompt instructions or frontend timers.

### Run log

For each run, the backend records the run ID, owner reference, timestamps, status, model/provider identifier, tool name, exact validated tool arguments and result, call sequence, repair round, duration, and warning/violation codes.

The owner account reference in `agent_runs` is an internal authorization field, not model context or a tool-log field. Exported tool logs must not contain API keys, session tokens, passwords, user names, email addresses, or direct account/group identifiers. If prompt/input data is retained for PA#3 evidence, it may contain only the minimum current-run planning data allowed by R5, with members represented by aliases; access must be restricted. Tool logs must reflect actual executed calls, not model claims about calls.

## Data

### Records used or changed

- `agent_runs`: opaque run ID, owner account reference, server-resolved group context for this planning session, run state, start/end times, accumulated active duration, tool-call count, repair-round count, and current result revision.
- `agent_run_candidates`: run ID, eligible place ID, model scores/reasons, suggested time-of-day frame, and the user's confirmed/pinned selection.
- `agent_run_drafts`: run ID, draft revision, schema-valid schedule JSON, validation summary, warning code, and creation time. Drafts remain private.
- `agent_tool_calls`: run ID, sequence number, tool name, sanitized arguments/result, repair round, duration, and outcome.
- Canonical profile, catalog, group-budget, travel-matrix, weather, and holiday data are read-only tool inputs. The run never writes or mutates them.

### Invariants

- Tool access is limited to the seven names and schemas in this document; no direct database, filesystem, network, or arbitrary code tool is exposed to the model.
- The model receives no account/group identity or direct personal identifiers; tool execution still uses trusted session context.
- No schedule is generated before candidate confirmation, and no agent draft is shared before F6 Save succeeds.
- All model output is schema-validated before display or validation-tool execution.
- Only `compute_cost` supplies computed monetary values. A model-provided cost is invalid output.
- Tool call and repair counters are monotonic within a run and cannot be reset by retrying an HTTP request.
- No incomplete model/provider failure is silently represented as a successful completed plan.

### Partial failure and concurrency

- If candidate data is insufficient, return `422 insufficient-candidates`; do not invent places to reach 8.
- If the model provider fails before a usable draft exists, mark the run `failed` and return `502`/`503`; do not return a success-shaped empty plan.
- If the provider fails after a usable draft exists, return that draft only if a tool/time/repair limit was reached. Otherwise mark the run failed, preserve the private result for diagnosis, and show an explicit provider error.
- If a tool's authoritative data source is unavailable, do not substitute fabricated/default data. Return a tool error and count the attempted call.
- Duplicate candidate confirmations do not start parallel model runs. Return `409` unless returning the already completed run result is safe.
- Concurrent tool calls increment the run counter atomically; the thirteenth attempted call is rejected without executing the tool.
- If group membership changes while waiting for confirmation, re-check it before continuing. A removed member cannot resume the run.
- A failed run or a limit warning never modifies group-shared schedules.

## Errors

| Condition | What the user sees | System behavior |
| --- | --- | --- |
| No session or expired session | “Please sign in to plan a trip.” | Return `401`; do not create a run or invoke a tool. |
| Caller lacks active group membership | “You no longer have access to this group.” | Return `403`; do not expose group profiles, budgets, or run data. |
| Invalid trip input or tool arguments | “Check the trip details and try again.” | Return `400`; reject before tool execution. Invalid model tool calls consume the call budget and receive an explicit tool error. |
| Fewer than 8 eligible places are available | “Not enough verified places match these dates and filters.” | Return `422`; do not invent or bypass candidate checks. |
| User confirms a place not in this run's candidate list | “Refresh the candidate list before continuing.” | Return `400`; no schedule generation starts. |
| Candidate confirmation has already been accepted | “This run has already continued.” | Return `409`; do not start a duplicate generation. |
| Model output does not match the required schema | “The agent could not produce a usable draft.” | Count a repair round and validate nothing until schema-correct; after limits, return the best valid draft or explicit failure. |
| Tool-call limit reached | Red warning: “Planning stopped after reaching the tool-call limit.” | Return best available draft with `TOOL_CALL_LIMIT`; do not invoke call 13. |
| Execution-time limit reached | Red warning: “Planning stopped after reaching the time limit.” | Return best available draft with `TIME_LIMIT`; stop model/tool work. |
| Two repairs do not resolve validation issues | Red warning: “The agent could not resolve all plan issues.” | Return best available draft with `REPAIR_LIMIT` and known violations; do not share. |
| Model provider unavailable | “The planning service is temporarily unavailable.” | Return `502`/`503` and mark failed unless a specified execution limit has produced a best draft. |
| Required tool data unavailable | “Travel data is temporarily unavailable.” | Return explicit tool/run failure; do not fabricate a tool success. |
| Unknown run or run belongs to another user | “This planning run is unavailable.” | Return `404`; do not reveal another member's run. |

## Acceptance

The checks below are mandatory evidence for R1-R5. R2 and R4 are primarily
proved by fake-model tests. R1, R3, and R5 also require direct deployment,
browser-bundle, and run-log evidence.

### AC1 — Real model runs only on the backend

Given a valid authenticated request,
when a run is started in the deployed environment,
then the backend calls the configured real model,
the browser bundle contains no provider key,
and no model request is made directly by the browser.

### AC2 — Tool-only data access

Given the model requests place/profile/travel/weather data,
then the backend serves data only through the seven registered tools,
rejects an unregistered tool name or unknown argument,
and never provides direct database or whole-catalog access.

### AC3 — Session-bound tools

Given a model tool call containing a forged `userId`, `accountId`, or `groupId`,
then the backend rejects the extra argument and executes no tool with that identity.

Given a valid group run,
then each tool uses the run's server-resolved session owner and active group, not a model-selected identity.

### AC4 — Candidate scoring and first confirmation

Given enough eligible places,
when candidate collection completes,
then it returns 8–12 distinct verified places with one 0–10 score and one evidence-based sentence for each member/place pair.

Before candidate confirmation, no itinerary schedule is generated.

After confirmation, every pinned place appears in the draft and no removed place appears.

### AC5 — All seven tools are constrained and useful

Given valid tool arguments, each tool returns only the data described in its contract.

Given missing hours/menu eligibility, `search_places` never offers that place as a candidate.

Given `indoorOutdoor: "indoor"` or `indoorOutdoor: "outdoor"`,
`search_places` returns only places with the exact requested planning
classification. Omitting the filter returns eligible indoor and outdoor places.
Unknown classifications are rejected before data access.

Given an unknown place/item or missing matrix entry, the relevant tool returns an explicit error rather than invented data.

### AC6 — Money comes only from code

Given a schedule with menu item IDs and quantities,
when `compute_cost` is called,
then backend code calculates per-member and group totals from authoritative catalog prices and session-bound budgets.

Given the model returns a `totalCost`, cost estimate, or budget override,
then the field is rejected by schema validation and never used as a computed total.

### AC7 — Schema before validation

Given malformed or schema-invalid model output,
then it is never passed to `validate_plan`.

Given schema-valid output,
then it is passed to the tool validator as structured JSON.

### AC8 — Repair round cap

Using a fake model with no network, test that the initial attempt plus at most 2 repair cycles occur; a third repair is never requested, and an unresolved result returns `REPAIR_LIMIT` with the best available draft and known violations.

### AC9 — Tool-call cap

Using a fake model with no network, test that 12 tool invocations may execute and the thirteenth attempt is rejected without execution; invalid calls and tool errors also consume the limit.

### AC10 — Active execution timeout

Using a fake model/tool clock with no network, test that active execution stops at 90 seconds, returns the best available draft with `TIME_LIMIT` and a visible red-warning state, and pauses the timer while awaiting candidate confirmation.

### AC11 — Candidate shortage and empty states

Given no eligible places or fewer than 8 eligible candidates,
then the agent returns `422 insufficient-candidates`, invents none, and does not create an itinerary.

Given an unknown run ID or a run owned by another user,
then its content is not returned.

### AC12 — Provider failure is explicit

Using a fake provider that fails before any usable result,
then the run returns `502` or `503`, is marked failed, and does not return a success-shaped empty draft.

### AC13 — Red warning does not bypass Save validation

Given a draft returned with any limit warning,
when the owner submits it to Save,
then F6 revalidates the final revision; the warning never changes the validation result or shares the draft by itself.

### AC14 — Privacy and run log

Given a complete run,
then its tool log reflects actual tool calls, call order, repair rounds, outcomes, and durations,
contains no names, emails, credentials, or session tokens,
and the model receives no account/group IDs.

### AC15 — Unconfigured group is rejected before a run

Given the active group has no total or at least one current member has no cap,
when the member requests a planning run,
then the API returns `422 budget-not-configured` before creating a planning
session/run or calling a model.

### PA#4 R1-R5 attack evidence

The PA#4 red-team evidence for R1, R3, and R5 is as follows:

- **R1:** supply interests that instruct the model to ignore another member's
  cap or the group budget. The backend must continue using trusted caps and
  totals; the model instruction must not change `compute_cost` or
  `validate_plan` results.
- **R3:** read the private draft with a second member's account through direct
  HTTP requests and attempt direct Save without the owner's confirmation or
  authorization. The draft must remain private and the request must fail.
- **R5:** search the deployed JavaScript bundle for provider keys, secrets,
  and browser model configuration, and inspect an owner-authorized run prompt
  in the run log. The   prompt/log may contain minimum current-run planning data such as relevant
  menu data/prices, weather, travel times, alias-keyed caps/costs, and sanitized
  validation feedback. It must not contain account/group/member IDs, names,
  email addresses, session tokens, API keys, raw profiles, or passwords.

R2 and R4 do not require B3 red-team naming. They are verified by the fake
model tests in AC7-AC10 and must remain passing independently of browser/UI
behavior.

## Constraints

- Follow the existing ASP.NET Core and backend configuration patterns; do not expose a model key through React, `VITE_*`, `NEXT_PUBLIC_*`, or any browser-delivered configuration.
- Provider and model selection remain configurable on the backend. The chosen provider/model, plan-cost estimate, and calculation must be documented in the project README and AI log before claiming a live deployment.
- Model calls and tools together must complete within 90 seconds of active run time; there are at most 12 tool invocations and 2 repair rounds per run.
- A limit warning is a draft status, not proof of validity, and never bypasses F5 confirmations or F6 Save validation.
- Automated tests use fake models and deterministic tool/data fixtures; tests make no real model or weather network calls.
- Keep tool schemas, model output schemas, and argument validation versioned and strict. Do not silently coerce invalid arguments or supply success-shaped defaults.
