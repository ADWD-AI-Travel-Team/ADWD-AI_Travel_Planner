# AI Travel Planner – LangGraph Agent Flow

## 1. High-level design

Use **two separate LangGraph executions** with the candidate proposal, menu
snapshot, catalog snapshot and human confirmation persisted for the run.
This is the target design; writing the proposal and snapshots is not yet
implemented, and catalog snapshot storage remains to be designed:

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
    J -- Yes --> J1[Persist confirmation and report saved]
    J1 -. Future Graph 2 integration .-> K[Start planning graph]
    K --> L[get_travel_time + get_weather]
    L --> M[LLM generates itinerary JSON]
    M --> N[Validate JSON schema]
    N --> O[compute_cost: plain code]
    O --> P[validate_plan: plain code]
    P --> Q{Valid?}
    Q -- Yes --> R[Show draft and spending]
    Q -- No --> S{Repair rounds < 2?}
    S -- Yes --> T[LLM repairs itinerary]
    T --> N
    S -- No --> U[Return best draft + warning]
    U --> R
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

Keep the original `runId`, `candidates`, `dayFramework`, and `warning` fields in the proposal JSON. After confirmation, update `status` and add a `confirmation` object; this snippet shows the changed/added fields:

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

```mermaid
flowchart TD
    A([START]) --> B[load_confirmed_context]
    B --> C[get_travel_time]
    C --> D[get_weather]
    D --> E[generate_itinerary]
    E --> F[schema_validation]
    F --> G{Schema valid?}
    G -- No --> H[Return structured failure]
    G -- Yes --> I[compute_cost]
    I --> J[validate_plan]
    J --> K{All rules pass?}
    K -- Yes --> L[Save best draft]
    K -- No --> M[Update best draft]
    M --> N{Repair rounds < 2?}
    N -- Yes --> O[repair_itinerary]
    O --> E
    N -- No --> P[Return best draft + warning]
    L --> Q([END])
    P --> Q
```

| Step | Operation | Responsibility |
|---|---|---|
| 1 | `load_confirmed_context` | Load confirmed places, menus, members, and budgets. |
| 2 | `get_travel_time` | Obtain the precomputed motorbike travel-time matrix. |
| 3 | `get_weather` | Obtain hourly rain forecasts and public holidays. |
| 4 | `generate_itinerary` | LLM generates itinerary JSON. |
| 5 | `schema_validation` | Validate JSON structure and data types. |
| 6 | `compute_cost` | Deterministic code calculates spending. |
| 7 | `validate_plan` | Deterministic code checks V1–V5. |
| 8 | `repair_itinerary` | LLM repairs violations, if necessary. |

The Step 4 output format is defined in [section 9](#9-step-4-itinerary-json-format). The LLM provides place IDs, time slots, menu item IDs, traveler aliases, and quantities. It does **not** provide trusted prices or final spending totals.

## 4. `compute_cost` and `validate_plan`

Both are deterministic operations implemented as ordinary code, not LLM calls.

### `compute_cost`

**Input:** Itinerary JSON, trusted menu prices, and member allocation data.

1. Read actual prices from trusted data.
2. Calculate per-member spending.
3. Calculate the group total.
4. Return a spending breakdown.

Example:

```json
{
  "group_total": 850000,
  "members": [
    { "member_id": "A", "total": 300000 },
    { "member_id": "B", "total": 250000 },
    { "member_id": "C", "total": 300000 }
  ]
}
```

Never trust prices or totals supplied by the LLM.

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
      "message": "Member A exceeds the allowed budget."
    }
  ]
}
```

## 5. Repair loop

The repair loop is bounded:

- Initial generation: repair round 0.
- First repair: repair round 1.
- Second repair: repair round 2.
- No third repair is allowed.

Example:

| Attempt | Result |
|---|---|
| Initial generation | V3 and V4 fail. |
| Repair 1 | V3 fixed; V4 still fails. |
| Repair 2 | V3 and V4 fixed. |

The repair prompt should contain:

1. Current itinerary JSON.
2. Validation violations.
3. Confirmed place IDs and actual menu item IDs.
4. Trusted travel-time and weather information.
5. Budget constraints.

Example repair instruction:

```text
Your itinerary has failed validation.

Violations:
- V3: The travel gap between PLACE_001 and PLACE_002 is insufficient.
- V4: Member A exceeds their spending cap by 50,000 VND.

Repair the itinerary.

Rules:
- Use only confirmed place IDs.
- Use only real menu item IDs.
- Do not invent prices or travel times.
- Do not modify member budgets.
- Preserve valid stops where possible.
- Return the complete itinerary JSON.
```

After every repair, run the complete pipeline again:

```text
LLM repair
    ↓
Schema validation
    ↓
compute_cost
    ↓
validate_plan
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

The Python service is a RabbitMQ worker, not a public HTTP API. ASP.NET remains responsible for authentication, authorization, run ownership, and persistence of run metadata and confirmation state. ASP.NET publishes commands to the worker; the worker returns a correlated reply so the 8.2 endpoints can return their documented response shapes.

When Graph execution calls `POST /mcp/tools`, PlannerAgent sends the
server-only `X-MCP-Secret-Key` header. The Core API compares that header with
`Mcp__SecretKey` from backend secret configuration. The Python process stores
the matching value as `MCP_SECRET_KEY`; neither value is browser-visible.
Core still resolves and authorizes the `runId` and trusted planning context.

| Python function | Responsibility |
|---|---|
| `run_worker()` | Connect to RabbitMQ, declare or verify the command queue, set consumer prefetch, and start consuming messages. |
| `handle_message(message)` | Decode a delivery, validate its envelope, dispatch it, publish a reply, and acknowledge only after processing has completed. |
| `validate_command(message)` | Validate the message version, `messageId`, `correlationId`, `runId`, command type, and command-specific payload. Reject malformed or unsupported messages explicitly. |
| `dispatch_command(command)` | Route `start_candidate_discovery` to Graph 1. Routing a later command to Graph 2 is deferred to its integration. |
| `load_run_context(run_id)` | Fetch the trusted run context from an authenticated internal ASP.NET service. Do not accept client-supplied identity or budget data. Keep internal member IDs out of model-visible graph state; expose run-scoped aliases instead. |
| `publish_reply(reply_to, correlation_id, result)` | Return the result or structured error to ASP.NET using the delivery's reply destination and correlation ID. |
| `handle_processing_error(error, message)` | Classify failures, apply bounded retries for transient errors, and send exhausted or non-retryable deliveries to a dead-letter queue. |
| `build_candidate_graph()` | Assemble Graph 1 from the candidate-discovery nodes below. |
| `load_context_node(state)` | Load run-scoped planning inputs required by Graph 1. |
| `get_profile_node(state)` | Retrieve interests and visited places for current members using aliases. |
| `search_places_node(state)` | Retrieve eligible verified places through the `search_places` tool. |
| `score_candidates_node(state)` | Ask the model to score candidate places against member interests. |
| `generate_day_framework_node(state)` | Ask the model to propose the candidate list and day framework; validate all place references against search results. |
| `get_menu_node(state)` | After shortlist validation, retrieve authoritative purchasable items for the persisted candidate shortlist in one `get_menu` call. Keep the result out of later model prompts; use it to enrich the private candidate response. |
| `save_candidates_node(state)` | Persist the complete menu snapshot against the previously saved proposal and mark the candidate response ready only if they still match. Core owns the private run state and authorizes access. |
| `build_planning_graph()` | Assemble Graph 2, including bounded repair transitions. |
| `load_confirmed_context_node(state)` | Load the user's persisted candidate confirmation and trusted planning context from ASP.NET. |
| `get_travel_time_node(state)` | Retrieve authoritative travel durations through `get_travel_time`; missing matrix data is an explicit error. |
| `get_weather_node(state)` | Retrieve weather and public-holiday data through `get_weather`; unavailable authoritative data is an explicit error. |
| `generate_itinerary_node(state)` | Ask the model to produce itinerary JSON using only confirmed places and returned reference data. |
| `validate_schema_node(state)` | Validate the model output against the closed itinerary schema and reject unknown fields or invalid types. |
| `compute_cost_node(state)` | Run deterministic Python code to calculate member and group totals from authoritative prices and trusted budgets. |
| `validate_plan_node(state)` | Run deterministic Python code to check V1–V5 using trusted planning data and computed costs. |
| `repair_itinerary_node(state)` | Ask the model to repair a schema-valid itinerary using the current violations; enforce the shared two-repair limit. |
| `save_draft_node(state)` | Ask ASP.NET to persist the completed draft and return the draft, cost summary, counters, and warning. |

Graph 1 command and result messages use `id`, `creationDate`, `schemaVersion`, `correlationId` and `runId`; result messages add an outcome and, on failure, a safe error code. They carry no private planning data or capability. An authenticated worker obtains a run-scoped capability through an internal claim against a pending command; a command ID is not a secret or proof of delivery. The selected design uses a transactional outbox, worker lease and fencing; expired claimed-worker leases fail the run instead of automatically rerunning the graph. ACK requires durable state, and stale workers must not persist results. Exact message validation, role authentication and recovery transactions remain open; see the [Graph 1 decisions](implementation/feature-4-graph1-decisions.md). Core owns run-scoped proposal and menu JSONB persistence and authorizes access; never accept a client-controlled storage path. A model must never receive RabbitMQ credentials, ASP.NET service credentials, internal member IDs, or authorization tokens.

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
