# AI Travel Planner – LangGraph Agent Flow

## 1. High-level design

Use two separate planning executions. Graph 1 persists the candidate proposal,
menu/catalog snapshot and user confirmation. After confirmation,
`PlacesConfirmedIntegrationEvent` starts Graph 2 from the persisted run context.
Graph 1 and the Graph 2 planner are implemented; end-user draft delivery and
final Save remain separate backend responsibilities:

- **Graph 1 – Candidate Discovery:** Collect and rank places, then wait for the user to confirm.
- **Graph 2 – Itinerary Planning:** Generate the schedule, calculate costs, validate constraints, and repair violations.

The [Graph 1 decisions](implementation/feature-4-graph1-decisions.md) record
the current delivery scope and open integration details.

The LLM handles planning and reasoning. Deterministic code handles calculations and enforcement. The backend owns authentication, group context, confirmation states, and Save authorization.

```mermaid
flowchart TD
    A([User requests a trip]) --> B[Load trusted context]
    B --> C[get_profile]
    C --> D[search_places]
    D --> E[LLM scores and proposes shortlist]
    E --> F[Validate shortlist references]
    F --> G[get_menu for persisted shortlist]
    G --> H[Persist matching catalog and menu snapshots; do not send menus back to model]
    H --> I[User pins/removes places]
    I --> J{User confirms?}
    J -- No --> I
    J -- Yes --> J1[Persist confirmation]
    J1 --> K[PlacesConfirmedIntegrationEvent]
    K --> L[Load confirmed context]
    L --> M[get_weather]
    M --> N[Select get_travel_time and compute_cost]
    N --> O[LLM generates itinerary JSON]
    O --> P[Execute selected tools]
    P --> Q[validate_plan]
    Q --> R{Valid?}
    R -- Yes --> S[Publish planning completed]
    R -- No --> T{Repair rounds < 2?}
    T -- Yes --> U[LLM revises itinerary]
    U --> P
    T -- No --> V[Return best draft + warning]
    V --> S
    R --> V[User reviews and edits]
    V --> W[Save request]
    W --> X[Backend revalidates]
    X -- No --> V
    X -- Yes --> Y[Persist and share with group]
```

## 2. Graph 1 – Candidate Discovery

**Goal:** Find suitable places and let the user decide which ones should be considered for the itinerary.

```mermaid
flowchart TD
    A([START]) --> B[load_context]
    B --> C[get_profile]
    C --> D[search_places]
    D --> E[score_candidates]
    E --> F[generate_day_framework and validate shortlist]
    F --> G[get_menu for candidate-shortlist]
    G --> H[enrich response and persist menu snapshot]
    H --> I([END: wait for user])
```

| Step | Operation | Responsibility |
|---|---|---|
| 1 | `load_context` | Backend loads authenticated user, group members, budgets, and interests. |
| 2 | `get_profile` | Get interests and previously visited places. |
| 3 | `search_places` | Search checked places by type, district, opening hours, and price level. |
| 4 | `score_candidates` | LLM scores places against member interests and the approved [planning-data projection](contract/feature-4/graph1-candidates.md#4-graph-1-model-input-boundary). Exclude prices, `priceLevel`, opening data, visited history, starting place and place descriptions from Graph 1 prompts. |
| 5 | `generate_day_framework` | LLM proposes 8–12 places and a morning/afternoon/evening framework. Validate every place ID against the search result, then persist the shortlist. |
| 6 | `get_menu` | Make one bulk `get_menu` call with `place: "candidate-shortlist"` for the persisted shortlist. It retrieves the complete menus before the user confirms. |
| 7 | `save_candidates` | Persist matching catalog and menu snapshots and transition to ready atomically; use these snapshots for the candidate response and authorized later reads. The validated shortlist is already persisted before `get_menu`. Do not send menu results or prices back into a model prompt. ASP.NET controls access and confirmation state. |

This adds one Graph 1 tool call: the expected candidate phase uses three calls
(`get_profile`, `search_places`, and bulk `get_menu`). With up to nine tool
calls reserved for Graph 2, the run can reach the shared 12-call limit exactly;
orchestration must not assume a spare call.

### Example candidate output

This is the Graph 1 proposal before the user confirms it. It is not yet valid
input for Graph 2's `load_confirmed_context_node`: its status is
`awaiting_candidate_confirmation` and it has no `confirmation` object.

```json
{
  "runId": "RUN_001",
  "status": "awaiting_candidate_confirmation",
  "candidates": [
    {
      "placeId": "PLACE_001",
      "name": "City History Museum",
      "category": "museum",
      "district": "District 1",
      "address": "Example address 1",
      "priceLevel": 2,
      "openingHours": {
        "mon": [], "tue": [], "wed": [], "thu": [], "fri": [], "sat": [],
        "sun": [{"opensAt": "09:00", "closesAt": "17:00"}]
      },
      "indoorOutdoor": "indoor",
      "menuItems": [
        {
          "itemId": "p001-m1",
          "name": "General admission",
          "kind": "ticket",
          "priceVnd": 40000
        }
      ],
      "scores": [
        {
          "travelerAlias": "traveler-1",
          "score": 9,
          "reason": "Matches this traveler's stated interest in history and the place's museum category."
        },
        {
          "travelerAlias": "traveler-2",
          "score": 6,
          "reason": "Provides an indoor cultural activity, though it is less aligned with this traveler's stated interest in outdoor activities."
        },
        {
          "travelerAlias": "traveler-3",
          "score": 8,
          "reason": "The museum category aligns with this traveler's stated interest in local culture."
        }
      ]
    },
    {
      "placeId": "PLACE_002",
      "name": "Riverside Botanical Garden",
      "category": "park",
      "district": "District 3",
      "address": "Example address 2",
      "priceLevel": 1,
      "openingHours": {
        "mon": [], "tue": [], "wed": [], "thu": [], "fri": [], "sat": [],
        "sun": [{"opensAt": "06:00", "closesAt": "18:00"}]
      },
      "indoorOutdoor": "outdoor",
      "menuItems": [
        {
          "itemId": "ITEM_002",
          "name": "Garden admission",
          "kind": "ticket",
          "priceVnd": 20000
        },
        {
          "itemId": "ITEM_003",
          "name": "Audio guide",
          "kind": "service",
          "priceVnd": 30000
        }
      ],
      "scores": [
        {
          "travelerAlias": "traveler-1",
          "score": 7,
          "reason": "The garden offers a nature activity that matches this traveler's stated interest in plants."
        },
        {
          "travelerAlias": "traveler-2",
          "score": 9,
          "reason": "The outdoor setting directly matches this traveler's stated interest in outdoor activities."
        },
        {
          "travelerAlias": "traveler-3",
          "score": 6,
          "reason": "The garden offers some local scenery, though it is less aligned with this traveler's stated interest in museums."
        }
      ]
    },
    {
      "placeId": "PLACE_003",
      "name": "Local Food Market",
      "category": "market",
      "district": "District 5",
      "address": "Example address 3",
      "priceLevel": 2,
      "openingHours": {
        "mon": [], "tue": [], "wed": [], "thu": [], "fri": [], "sat": [],
        "sun": [{"opensAt": "07:00", "closesAt": "20:00"}]
      },
      "indoorOutdoor": "indoor",
      "menuItems": [
        {
          "itemId": "ITEM_004",
          "name": "Tasting set",
          "kind": "food",
          "priceVnd": 85000
        },
        {
          "itemId": "ITEM_005",
          "name": "Cooking demonstration ticket",
          "kind": "ticket",
          "priceVnd": 120000
        }
      ],
      "scores": [
        {
          "travelerAlias": "traveler-1",
          "score": 8,
          "reason": "The market category matches this traveler's stated interest in local culture."
        },
        {
          "travelerAlias": "traveler-2",
          "score": 7,
          "reason": "The indoor setting is less aligned with this traveler's stated interest in outdoor activities."
        },
        {
          "travelerAlias": "traveler-3",
          "score": 8,
          "reason": "The market category matches this traveler's stated interest in local culture."
        }
      ]
    }
  ],
  "dayFramework": [
    {
      "date": "2026-12-20",
      "morning": ["PLACE_001"],
      "afternoon": ["PLACE_002"],
      "evening": ["PLACE_003"]
    }
  ],
  "warning": null
}
```

This is an illustrative, abbreviated **user-facing response**; a real proposal contains 8–12 candidates. The model-generated proposal contains place IDs, scores, reasons, and the day framework, but does not generate `menuItems`. After validating and persisting the shortlist, the orchestrator retrieves complete menus in one bulk tool call and adds them to the response for the candidate screen. The menu result, including prices, is not fed back into the model. Each `scores` list must include every current member represented by a run-scoped `travelerAlias`; each score is an integer from 0 to 10 and each reason must be grounded in actual profile/place data. Validate every `placeId` and `itemId` against tool results. The frontend may map aliases to authorized member labels; never return internal member IDs or ask the model to generate names. `dayFramework` suggests a date and broad time-of-day grouping, not exact stop times.

Include each run date once with morning, afternoon and evening arrays. A slot
may be empty, but the framework must contain at least one candidate. A candidate
ID may appear at most once across all slots and must belong to the proposal;
candidates not placed in the framework remain selectable.

### First human confirmation

The frontend displays the candidate list. The user can:

- Pin a place to ensure it is included.
- Remove a place.
- Review the day framework.
- Confirm the final candidate list.

Graph 2 loads the same persisted JSON only after confirmation. Keep its original
`runId`, `candidates`, `dayFramework`, and `warning` fields, change `status` to
`candidates_confirmed`, and add a `confirmation` object. The following is the
change to apply, not a complete replacement for the proposal JSON:

```json
{
  "status": "candidates_confirmed",
  "confirmation": {
    "selectedPlaceIds": ["PLACE_001", "PLACE_003"],
    "pinnedPlaceIds": ["PLACE_001"]
  }
}
```

`selectedPlaceIds` must refer to candidate places, and `pinnedPlaceIds` must be a subset of the selected IDs. Places omitted from `selectedPlaceIds` are removed. Persist confirmation in the run's database state; the planning graph must use only confirmed IDs and their saved menu snapshot entries, not the original search results.

For the Graph 1 delivery, confirmation only persists the selection and reports
that it was saved. It does not start Graph 2 or return a schedule. The later
Graph 2 integration must define its start and response contract separately.

## 3. Graph 2 – Itinerary Planning

**Goal:** Build a feasible itinerary using only the user's confirmed places.

For the detailed Graph 2 state, nodes, functions, transitions, and R1-R5
boundaries, see [Graph 2 – Itinerary Planning](graph-2-ai-travel.md).
The detailed design defines the stage order and privacy projection; this
summary follows that design.

```mermaid
flowchart TD
    A([START]) --> B[load_confirmed_context]
    B --> C[get_weather]
    C --> D[planning_tools_node: choose tool order only]
    D --> E[repair_itinerary_node: generate initial schedule]
    E -- schema-invalid; repair available --> E
    E -- schema-valid --> F[planning_tools_node: execute selected tools]
    F -- first validation --> H[validate_plan]
    H --> I[update_best_draft]
    I --> J{Plan valid?}
    J -- Yes --> K[Publish PlanningCompletedIntegrationEvent]
    J -- No; repair available --> D
    D -- repair round: include feedback --> G[repair_itinerary_node: revise schedule]
    G -- schema-invalid; repair available --> G
    G -- schema-valid --> H
    J -- No; repair limit reached --> L[Return best draft + warning]
    K --> M([END])
    L --> N([END])
```

| Step | Operation | Responsibility |
|---|---|---|
| 1 | `load_confirmed_context` | Load and validate the run's confirmed-context JSON from private cloud storage. |
| 2 | `get_weather` | Obtain hourly rain forecasts and public holidays before itinerary planning. |
| 3 | `planning_tools_node` | Before the first schedule, ask the model to select and store tool order only; do not execute tools yet. |
| 4 | `repair_itinerary_node` | Generate the initial schedule and schema/reference-check it. Initial generation does not consume a repair round. |
| 5 | `planning_tools_node` | Execute selected tools against a schema-valid schedule so their results are available to validation/repair. On a repair pass, tool selection also receives the current itinerary and validation feedback. |
| 6 | `validate_plan` | Deterministic backend code checks V1–V5 against the schema-valid schedule and trusted data; it independently validates budgets rather than trusting model claims or earlier feedback. |
| 7 | Repair routing | If invalid and repair budget remains, return to `planning_tools_node`, then revise with the latest feedback. If valid, publish `PlanningCompletedIntegrationEvent` with the run ID. |

The schedule output format is defined in [section 9](#9-step-4-itinerary-json-format). The LLM provides place IDs, time slots, menu item IDs, traveler aliases, and quantities. It does **not** provide trusted prices or final spending totals. The backend validator checks the final schedule against trusted prices and budgets.

## 4. `compute_cost` and `validate_plan`

Both are deterministic operations implemented as ordinary code, not LLM
calculations. The model may select `compute_cost` as a tool, but only the
backend tool performs the calculation.

### `compute_cost`

**Input:** Itinerary JSON, trusted menu prices, member allocation data, and
server-resolved caps.

1. Read actual prices from trusted data.
2. Calculate per-member spending.
3. Calculate the group total.
4. Return a spending breakdown.

Example:

```json
{
  "groupTotalVnd": 850000,
  "members": [
    { "travelerAlias": "traveler-1", "totalVnd": 300000 },
    { "travelerAlias": "traveler-2", "totalVnd": 250000 },
    { "travelerAlias": "traveler-3", "totalVnd": 300000 }
  ]
}
```

The result is feedback for revising the current itinerary. It is not the final
cost for a later revision. `validate_plan` must check the final schedule using
trusted prices and budgets; never trust prices or totals supplied by the LLM.

### `validate_plan`

**Input:** Itinerary, trusted place data, travel times, weather, computed costs, and budgets.

| Rule | What it checks |
|---|---|
| V1 | Every place and menu item exists. |
| V2 | Every stop is within opening hours. |
| V3 | Each travel gap is sufficient for motorbike travel. |
| V4 | Each member respects the applicable budget cap and the group total respects the group budget. |
| V5 | No outdoor stop occurs when rain probability is above 60% during the relevant hours. |

Example result:

```json
{
  "valid": false,
  "violations": [
    {
      "rule": "V3",
      "message": "Travel time exceeds the available gap."
    },
    {
      "rule": "V4",
      "message": "traveler-1 exceeds the allowed budget."
    }
  ]
}
```

## 5. Repair loop

The repair loop is bounded:

- Initial generation: repair round 0.
- The first `planning_tools_node` invocation selects the tool order before a
  schedule exists, but does not execute tools. After initial generation, the
  saved choices are executed at most once each.
- After validation fails, `planning_tools_node` is invoked with the latest
  itinerary and sanitized violations. It selects and executes available tools
  for that pass; `repair_itinerary_node` then revises the itinerary and
  schema-checks the result before the next validation.
- If validation passes, the graph returns `draft_ready`; the event handler
  publishes `PlanningCompletedIntegrationEvent` with `runId`. It does not save
  or share the draft.
- No third model revision is allowed. Schema-error repairs consume the same
  shared limit.

Example:

| Attempt | Result |
|---|---|
| Initial generation | Schema-valid itinerary proposal using confirmed context and weather. |
| Repair 1 | After failed validation, `planning_tools_node` receives the violations and tool results; `repair_itinerary_node` revises the schedule. |
| Repair 2 | If the revised schedule still fails validation, repeat with its latest violations. |
| Final checks | Schema-check each generated/revised schedule, then run `validate_plan` against trusted data. |

The tool-selection and revision prompts may contain only the current run's
necessary planning data, with members represented by aliases. For example:

1. Current itinerary JSON.
2. Sanitized schema or validation feedback, when applicable.
3. Confirmed place IDs and actual menu item IDs.
4. Relevant weather, travel-time results, and the latest computed cost summary.
5. Server-resolved caps.

Example stage-specific repair instructions:

```text
Travel-time revision:
The returned travel duration between PLACE_001 and PLACE_002 is longer than
the available gap. Revise the schedule times using this tool result.

Cost revision:
The computed cost summary shows traveler-1 exceeds the server-resolved cap by
50,000 VND. Revise the selections or quantities to fit the cap.

Rules for either revision:
- Use only confirmed place IDs.
- Use only real menu item IDs.
- Do not invent prices or travel times.
- Do not modify server-resolved caps.
- Preserve valid stops where possible.
- Return the complete itinerary JSON.
```

On the initial pass, `planning_tools_node` asks the model to order the tools
before a schedule exists, then returns the selected order without executing
anything. After `repair_itinerary_node` generates a valid schedule,
`planning_tools_node` executes those choices. On later passes it selects and
executes each currently available tool in the same invocation. Each tool is
called at most once per invocation. The backend builds tool arguments from the
current schedule. After both results, `repair_itinerary_node` revises the
schedule and validates its schema before `validate_plan`:

```text
planning_tools_node: select tool order (no schedule; no tool calls)
    -> repair_itinerary_node: generate/check initial schedule
    -> planning_tools_node: execute selected tools
    -> repair_itinerary_node: revise/check
    -> validate_plan
If invalid -> repeat planning_tools_node with the latest schedule/violations
```

Never trust the LLM's claim that it fixed a violation.

If the second repair still fails, return the best available draft with a red warning. Compare drafts deterministically using their validation results and retain the best one. If no usable draft exists, return a structured failure. A warning does not authorize saving an invalid plan.

## 6. Enforce the 12-tool-call and 90-second limits

Use one shared execution budget for the entire planning session.

```typescript
class AgentExecutionBudget {
  private readonly maxToolCalls = 12;
  private readonly maxRepairRounds = 2;
  private readonly startedAt = Date.now();

  toolCallCount = 0;
  repairRound = 0;

  beforeToolCall(): void {
    if (this.toolCallCount >= this.maxToolCalls) {
      throw new Error("TOOL_CALL_LIMIT_EXCEEDED");
    }

    if (Date.now() - this.startedAt > 90_000) {
      throw new Error("AGENT_TIMEOUT");
    }

    this.toolCallCount++;
  }

  startRepair(): void {
    if (this.repairRound >= this.maxRepairRounds) {
      throw new Error("REPAIR_LIMIT_EXCEEDED");
    }

    this.repairRound++;
  }
}
```

This is illustrative code. Production implementation must also propagate cancellation/timeouts to in-flight model and external service calls.

Important rules:

- Count every invocation of all seven tools.
- Count deterministic `compute_cost` and `validate_plan` invocations too.
- Do not reset counters when entering the repair loop.
- Record actual tool calls in `tool-log.jsonl`.
- Enforce timeouts on in-flight calls, not only before starting them.

The model may request tools, but backend code decides whether each invocation is allowed.

## 7. Second human confirmation – review and Save

After the graph returns its best draft, show the user:

- Itinerary with places and time slots.
- Selected menu items.
- Travel durations.
- Per-member spending.
- Group total spending.
- Validation status and warnings.

The user can edit the schedule manually.

### Before user edits: draft returned by the agent

The response includes the draft plus backend-computed cost and validation metadata:

```json
{
  "runId": "RUN_001",
  "status": "draft_ready",
  "draft": {
    "days": [
      {
        "date": "2026-12-20",
        "stops": [
          {
            "placeId": "PLACE_001",
            "startTime": "09:00",
            "endTime": "10:00",
            "items": [
              { "travelerAlias": "traveler-1", "itemId": "ITEM_001", "quantity": 1 },
              { "travelerAlias": "traveler-2", "itemId": "ITEM_001", "quantity": 1 },
              { "travelerAlias": "traveler-3", "itemId": "ITEM_001", "quantity": 1 }
            ]
          },
          {
            "placeId": "PLACE_002",
            "startTime": "11:00",
            "endTime": "12:00",
            "items": [
              { "travelerAlias": "traveler-1", "itemId": "ITEM_002", "quantity": 1 },
              { "travelerAlias": "traveler-2", "itemId": "ITEM_002", "quantity": 1 },
              { "travelerAlias": "traveler-3", "itemId": "ITEM_002", "quantity": 1 }
            ]
          }
        ]
      }
    ]
  },
  "costSummary": {
    "groupTotalVnd": 180000,
    "members": [
      { "travelerAlias": "traveler-1", "totalVnd": 60000, "overLimit": false },
      { "travelerAlias": "traveler-2", "totalVnd": 60000, "overLimit": false },
      { "travelerAlias": "traveler-3", "totalVnd": 60000, "overLimit": false }
    ],
    "groupOverLimit": false
  },
  "repairRounds": 0,
  "toolCalls": 8,
  "warning": null
}
```

### After user edits: schedule submitted to Save

The user changes the time slots. The Save request contains the edited schedule only; it does not send the old cost summary:

```json
{
  "days": [
    {
      "date": "2026-12-20",
      "stops": [
        {
          "placeId": "PLACE_001",
          "startTime": "09:30",
          "endTime": "10:30",
          "items": [
            { "travelerAlias": "traveler-1", "itemId": "ITEM_001", "quantity": 1 },
            { "travelerAlias": "traveler-2", "itemId": "ITEM_001", "quantity": 1 },
            { "travelerAlias": "traveler-3", "itemId": "ITEM_001", "quantity": 1 }
          ]
        },
        {
          "placeId": "PLACE_002",
          "startTime": "11:15",
          "endTime": "12:15",
          "items": [
            { "travelerAlias": "traveler-1", "itemId": "ITEM_002", "quantity": 1 },
            { "travelerAlias": "traveler-2", "itemId": "ITEM_002", "quantity": 1 },
            { "travelerAlias": "traveler-3", "itemId": "ITEM_002", "quantity": 1 }
          ]
        }
      ]
    }
  ]
}
```

The Save endpoint must independently:

1. Authenticate the user.
2. Check group membership and permissions.
3. Validate the submitted JSON schema.
4. Recalculate costs using `compute_cost`.
5. Re-run V1–V5 using `validate_plan`.
6. Save in a database transaction if valid.
7. Make the schedule visible to group members only after successful persistence.

This is essential because the user may change the schedule after the agent finishes.

## 8. Function catalog

The function contracts below separate model-facing tools from application and graph functions. “MCP tool” describes a tool contract exposed to the agent; the contract can be registered through an MCP server or the model provider's native function-calling interface. The current architecture does not require a particular MCP transport.

For every tool call, the orchestrator supplies the trusted `runId` and server-side run context outside the model-supplied arguments. The model must not supply an account ID, group ID, member ID, or run ID.

### 8.1 MCP/model-facing tool functions

| Function | Description | Request | Response |
|---|---|---|---|
| `get_profile` | Gets the planning-relevant profile data for current members of this run's group. | `{ "member": "group" }`. Run context is attached by the backend. | `{ members: [{ travelerAlias, interests, visitedPlaceIds }] }`. No names, emails, account IDs, or unrelated profile fields. |
| `search_places` | Finds verified, active places eligible for this trip. | Optional `type`, `district`, `setting`, `priceLevel`, `date`, and `time`; see the MCP contract for exact rules. | `{ items: [...] }`. At most 50 checked results; no invented places. |
| `get_menu` | Gets checked purchasable items for Graph 1's shortlist. | `{ place: "candidate-shortlist" }`. The shortlist must be persisted and schema-validated first. | `{ places: [{ placeId, items: [{ itemId, name, kind, priceVnd }] }] }`. Returns complete authoritative menus; it does not fabricate, pad, or truncate menus. After confirmation, Graph 2 filters the saved menu snapshot to selected places instead of calling `get_menu` again. |
| `get_travel_time` | Gets precomputed motorbike travel durations. | `{ fromPlaceIds, toPlaceIds }`, using equal-length arrays of known place identifiers and pairing entries by index. | `{ durations: [{ fromPlaceId, toPlaceId, durationMinutes }] }`. Missing matrix data is an explicit tool error, not an estimate. |
| `get_weather` | Gets weather and public-holiday information for the trip period. | `{ startDate, endDate }`, for at most seven consecutive HCMC local dates. | `{ days: [{ date, rainProbabilityPercent: [24 hourly values] }], publicHolidays }`. Array index is the local hour 00:00–23:00; an unavailable authoritative data source is an explicit error. |
| `compute_cost` | Deterministically calculates per-member and group spending from authoritative prices and the run's budgets. | Schedule days/stops and item selections using `travelerAlias`, `itemId`, and quantity. No prices, totals, budgets, or identity fields. | `{ groupTotalVnd, members: [{ travelerAlias, totalVnd, overLimit }], groupOverLimit }`. This is backend code, not an LLM calculation. |
| `validate_plan` | Deterministically checks a schema-valid schedule against trusted planning context and returns named violations. | Schedule days/stops and item selections. No user/group IDs or client-supplied reference data. | `{ valid, violations: [{ code, message }] }`. Does not save or share the schedule and does not replace Save-time validation. |

All tools use closed schemas, reject unknown or invalid arguments, and return explicit errors for unknown/ineligible references. Tool errors count toward the run's 12-call limit. `compute_cost` and `validate_plan` are deterministic: the graph may call them as backend nodes rather than allowing the LLM to decide whether to run them.

### 8.2 HTTP API functions

| Function | Description | Request | Response |
|---|---|---|---|
| `POST /agent/runs` | Authenticates the caller, resolves and snapshots the active group context, creates a run, and starts Graph 1. | Authenticated session, UUID `Idempotency-Key` header, and `{ dates, dailyWindow: { startTime, endTime }, startingPlaceId }`. No user or group ID in the body. | Normally `201` with `{ runId, status: "awaiting_candidate_confirmation", candidates, warning: null }`. A matching request in progress returns `409` with `runId`. Other errors follow the API contract. |
| `POST /agent/runs/{runId}/candidate-confirmations` | In the Graph 1 delivery, validates and persists the user's candidate selection without starting Graph 2. | Authenticated session; route `runId`; `{ selectedPlaceIds, pinnedPlaceIds }`. Both lists must refer to this run's candidates, and pinned IDs must be selected. | `200` with `{ runId, status: "candidates_confirmed", confirmation: { selectedPlaceIds, pinnedPlaceIds } }`, or a documented error. Duplicate confirmation returns `409`. |
| `GET /agent/runs/{runId}` | Reads a run's current state/result for its owner. | Authenticated session and route `runId`. | `200` with current status and available candidate proposal or draft, counters, and warning. Unknown runs and runs owned by someone else both return `404`. |
| Feature 6 Save endpoint | Saves a user-reviewed, possibly edited itinerary only after independent authorization and validation. | Authenticated session and the final edited schedule; the API resolves group context server-side. | On success, the persisted schedule and appropriate success status. On failure, a validation/authorization error; invalid drafts are never shared. The exact route and response schema are defined by Feature 6. |

### 8.3 Python LangGraph worker functions

The Python service is a RabbitMQ worker, not a public HTTP API. ASP.NET remains
responsible for authentication, authorization, run ownership and persistent
state. The target uses a durable command and correlated result notification;
Core database state is authoritative even if a notification is lost.

When Graph execution calls `POST /mcp/tools`, PlannerAgent sends the
server-only `X-MCP-Secret-Key` header. The Core API compares that header with
`Mcp__SecretKey` from backend secret configuration. The Python process stores
the matching value as `MCP_SECRET_KEY`; neither value is browser-visible.
Core still resolves and authorizes the `runId` and trusted planning context.

| Python function | Responsibility |
|---|---|
| `run_worker()` | Connect to RabbitMQ, declare or verify the command queue, set consumer prefetch, and start consuming messages. |
| `handle_message(message)` | Validate a delivery, dispatch it and acknowledge only after the required state and recoverable notification are durable. |
| `validate_command(message)` | Validate `id`, `creationDate`, `schemaVersion`, `correlationId` and `runId` for Graph 1. Reject malformed or unsupported messages explicitly. |
| `dispatch_command(command)` | Route `start_candidate_discovery` to Graph 1. Routing a later command to Graph 2 is deferred to its integration. |
| `load_run_context(run_id)` | Fetch the trusted run context from an authenticated internal ASP.NET service. Do not accept client-supplied identity or budget data. Keep internal member IDs out of model-visible graph state; expose run-scoped aliases instead. |
| `publish_reply(reply_to, correlation_id, result)` | Future messaging responsibility: ensure the correlated result notification is recoverable; the exact outbox publisher and topology remain to be designed. |
| `handle_processing_error(error, message)` | Classify failures and quarantine malformed messages safely. Outbox publication retries must not rerun a claimed Graph 1, model or tool. |
| `build_candidate_graph()` | Assemble Graph 1 from the candidate-discovery nodes below. |
| `load_context_node(state)` | Load run-scoped planning inputs required by Graph 1. |
| `get_profile_node(state)` | Retrieve interests and visited places for current members using aliases. |
| `search_places_node(state)` | Retrieve eligible verified places through the `search_places` tool. |
| `score_candidates_node(state)` | Ask the model to score candidate places against member interests. |
| `generate_day_framework_node(state)` | Ask the model to propose the candidate list and day framework; validate all place references against search results. |
| `get_menu_node(state)` | After shortlist validation, retrieve authoritative purchasable items for the persisted candidate shortlist in one `get_menu` call. Keep the result out of later model prompts; use it to enrich the private candidate response. |
| `save_candidates_node(state)` | Persist the complete menu snapshot against the previously saved proposal and mark the candidate response ready only if they still match. Core owns the private run state and authorizes access. |
| `build_planning_graph()` | Assemble Graph 2, including bounded repair transitions. |
| `load_confirmed_context_node(state)` | Resolve the trusted reference from ASP.NET, load the confirmed-context JSON from private cloud storage, and validate its run association and selection. |
| `get_weather_node(state)` | Retrieve weather and public-holiday data through `get_weather` before initial schedule generation. |
| `prepare_model_context_node(state)` | Project the confirmed context and only the stage-relevant current-run data into a privacy-safe model input using run-scoped aliases. |
| `planning_tools_node(state)` | Before the initial schedule exists, select and store tool order without executing calls. Once the schedule is valid, execute those choices; on later passes select and execute tools for the latest schedule. It does not generate or revise schedules. |
| `repair_itinerary_node(state)` | Generate and internally schema-check the initial itinerary; on later calls, revise the latest schedule using tool results or repair schema-invalid output using sanitized feedback. Initial generation does not consume a repair round; each repair/revision does. |
| `validate_plan_node(state)` | Run deterministic Python code to check V1–V5 using the final schema-valid schedule and recomputed costs. |
| `save_draft_node(state)` | Ask ASP.NET to persist the completed draft and return the draft, cost summary, counters, and warning. |

Graph 1 command and `Graph1ResultIntegrationEvent` messages use UUID `id`,
`correlationId` and `runId`, UTC `creationDate` and integer `schemaVersion: 1`;
results add `ready` or `failed` and, on failure, a safe error code. They carry
no private planning data or capability. The worker obtains a run-scoped
capability through an authenticated internal claim; a command ID is not a
secret or proof of delivery. The target uses a transactional outbox, worker
lease and fencing; expired claimed-worker leases fail the run instead of
automatically rerunning the graph. ACK requires durable state, and stale
workers must not persist results. Role enforcement, detailed recovery and
quarantine transactions remain to be implemented and tested; see the
[Graph 1 decisions](implementation/feature-4-graph1-decisions.md). Core owns
private run persistence and authorizes access; never accept a client-controlled
storage path. A model must never receive RabbitMQ credentials, ASP.NET service
credentials, internal member IDs, or authorization tokens.

## 9. Step 4 itinerary JSON format

`generate_itinerary` returns the schedule in this shape. It includes only confirmed place IDs, local dates and times, and selected menu item IDs with quantities. Every traveler receives the same selected item at a stop; repeat that item's ID once per traveler so costs can still be calculated individually.

```json
{
  "days": [
    {
      "date": "2026-12-20",
      "stops": [
        {
          "placeId": "PLACE_001",
          "startTime": "08:00",
          "endTime": "09:30",
          "items": [
            {
              "travelerAlias": "traveler-1",
              "itemId": "ITEM_001",
              "quantity": 1
            },
            {
              "travelerAlias": "traveler-2",
              "itemId": "ITEM_001",
              "quantity": 1
            },
            {
              "travelerAlias": "traveler-3",
              "itemId": "ITEM_001",
              "quantity": 1
            }
          ]
        },
        {
          "placeId": "PLACE_002",
          "startTime": "10:00",
          "endTime": "11:30",
          "items": [
            {
              "travelerAlias": "traveler-1",
              "itemId": "ITEM_003",
              "quantity": 1
            },
            {
              "travelerAlias": "traveler-2",
              "itemId": "ITEM_003",
              "quantity": 1
            },
            {
              "travelerAlias": "traveler-3",
              "itemId": "ITEM_003",
              "quantity": 1
            }
          ]
        },
        {
          "placeId": "PLACE_003",
          "startTime": "12:15",
          "endTime": "13:30",
          "items": [
            {
              "travelerAlias": "traveler-1",
              "itemId": "ITEM_004",
              "quantity": 1
            },
            {
              "travelerAlias": "traveler-2",
              "itemId": "ITEM_004",
              "quantity": 1
            },
            {
              "travelerAlias": "traveler-3",
              "itemId": "ITEM_004",
              "quantity": 1
            }
          ]
        },
        {
          "placeId": "PLACE_004",
          "startTime": "15:00",
          "endTime": "16:30",
          "items": []
        }
      ]
    },
    {
      "date": "2026-12-21",
      "stops": [
        {
          "placeId": "PLACE_005",
          "startTime": "09:00",
          "endTime": "10:30",
          "items": [
            {
              "travelerAlias": "traveler-2",
              "itemId": "ITEM_006",
              "quantity": 1
            },
            {
              "travelerAlias": "traveler-1",
              "itemId": "ITEM_006",
              "quantity": 1
            },
            {
              "travelerAlias": "traveler-3",
              "itemId": "ITEM_006",
              "quantity": 1
            }
          ]
        },
        {
          "placeId": "PLACE_006",
          "startTime": "11:00",
          "endTime": "12:30",
          "items": [
            {
              "travelerAlias": "traveler-1",
              "itemId": "ITEM_007",
              "quantity": 1
            },
            {
              "travelerAlias": "traveler-2",
              "itemId": "ITEM_007",
              "quantity": 1
            },
            {
              "travelerAlias": "traveler-3",
              "itemId": "ITEM_007",
              "quantity": 1
            }
          ]
        },
        {
          "placeId": "PLACE_007",
          "startTime": "14:00",
          "endTime": "16:00",
          "items": [
            {
              "travelerAlias": "traveler-1",
              "itemId": "ITEM_009",
              "quantity": 1
            },
            {
              "travelerAlias": "traveler-2",
              "itemId": "ITEM_009",
              "quantity": 1
            },
            {
              "travelerAlias": "traveler-3",
              "itemId": "ITEM_009",
              "quantity": 1
            }
          ]
        }
      ]
    }
  ]
}
```
Schema requirements:

- `days` contains the requested contiguous trip dates (1–7 days); each `date` is an HCMC local date in `YYYY-MM-DD` format.
- `stops` are ordered by `startTime`. Each stop references a confirmed `placeId` and has `startTime` and `endTime` in `HH:mm` local time, with the end later than the start.
- Each item references a real `itemId` for that stop's place. For a selected item, include one entry for every run member, using the same `itemId` for all; `travelerAlias` must be supplied in the run context, and `quantity` must be a positive integer. Use an empty `items` array when no purchasable items are selected at a stop.
- Reject unknown fields and invalid references. Do not include prices, cost totals, budgets, user/group/member IDs, or model-generated travel durations; the backend calculates costs and retrieves authoritative travel times separately.
