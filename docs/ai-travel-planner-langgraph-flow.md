# AI Travel Planner – LangGraph Agent Flow

## 1. High-level design

Use **two separate LangGraph executions** with a database-backed human confirmation between them:

- **Graph 1 – Candidate Discovery:** Collect and rank places, then wait for the user to confirm.
- **Graph 2 – Itinerary Planning:** Generate the schedule, calculate costs, validate constraints, and repair violations.

The LLM handles planning and reasoning. Deterministic code handles calculations and enforcement. The backend owns authentication, group context, confirmation states, and Save authorization.

```mermaid
flowchart TD
    A([User requests a trip]) --> B[Load trusted context]
    B --> C[get_profile]
    C --> D[search_places]
    D --> E[get_menu]
    E --> F[LLM scores candidates 0–10]
    F --> G[Propose 8–12 places and day framework]
    G --> H[User pins/removes places]
    H --> I{User confirms?}
    I -- No --> H
    I -- Yes --> J[Start planning graph]
    J --> K[get_travel_time + get_weather]
    K --> L[LLM generates itinerary JSON]
    L --> M[Validate JSON schema]
    M --> N[compute_cost: plain code]
    N --> O[validate_plan: plain code]
    O --> P{Valid?}
    P -- Yes --> Q[Show draft and spending]
    P -- No --> R{Repair rounds < 2?}
    R -- Yes --> S[LLM repairs itinerary]
    S --> M
    R -- No --> T[Return best draft + warning]
    T --> Q
    Q --> U[User reviews and edits]
    U --> V[Save request]
    V --> W[Backend revalidates]
    W --> X{Valid?}
    X -- No --> U
    X -- Yes --> Y[Persist and share with group]
```

## 2. Graph 1 – Candidate Discovery

**Goal:** Find suitable places and let the user decide which ones should be considered for the itinerary.

```mermaid
flowchart TD
    A([START]) --> B[load_context]
    B --> C[get_profile]
    C --> D[search_places]
    D --> E[get_menu]
    E --> F[score_candidates]
    F --> G[generate_day_framework]
    G --> H[save_candidates]
    H --> I([END: wait for user])
```

| Step | Operation | Responsibility |
|---|---|---|
| 1 | `load_context` | Backend loads authenticated user, group members, budgets, and interests. |
| 2 | `get_profile` | Get interests and previously visited places. |
| 3 | `search_places` | Search checked places by type, district, opening hours, and price level. |
| 4 | `get_menu` | Retrieve 3–8 actual menu items or tickets with prices. |
| 5 | `score_candidates` | LLM scores each candidate against each member's interests. |
| 6 | `generate_day_framework` | LLM proposes 8–12 places and a morning/afternoon/evening framework. |
| 7 | `save_candidates` | Backend persists the proposal and supporting data. |

### Example candidate output

```json
{
  "candidates": [
    {
      "place_id": "PLACE_001",
      "name": "Historical Museum",
      "scores": [
        {
          "member_id": "MEMBER_A",
          "score": 9,
          "reason": "Matches the member's interest in history."
        },
        {
          "member_id": "MEMBER_B",
          "score": 5,
          "reason": "Offers some cultural interest but limited food options."
        },
        {
          "member_id": "MEMBER_C",
          "score": 6,
          "reason": "Provides photography opportunities."
        }
      ]
    }
  ],
  "day_framework": {
    "morning": ["PLACE_001"],
    "afternoon": ["PLACE_002", "PLACE_003"],
    "evening": ["PLACE_004"]
  }
}
```

The example values are illustrative. In the real implementation, scores and explanations must be based only on actual profile and place data. Validate every returned `place_id` against discovery results.

### First human confirmation

The frontend displays the candidate list. The user can:

- Pin a place to ensure it is included.
- Remove a place.
- Review the day framework.
- Confirm the final candidate list.

Persist the confirmed place IDs in the database. The planning graph must use only this confirmed list, not the original search results.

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

### Example itinerary JSON

```json
{
  "date": "2026-12-20",
  "stops": [
    {
      "place_id": "PLACE_001",
      "start_time": "08:00",
      "end_time": "10:00",
      "items": [
        {
          "item_id": "ITEM_001",
          "quantity": 1
        }
      ]
    },
    {
      "place_id": "PLACE_002",
      "start_time": "10:30",
      "end_time": "12:00",
      "items": []
    }
  ]
}
```

The LLM provides place IDs, time slots, menu item IDs, and quantities. It does **not** provide trusted prices or final spending totals.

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

The Save endpoint must independently:

1. Authenticate the user.
2. Check group membership and permissions.
3. Validate the submitted JSON schema.
4. Recalculate costs using `compute_cost`.
5. Re-run V1–V5 using `validate_plan`.
6. Save in a database transaction if valid.
7. Make the schedule visible to group members only after successful persistence.

This is essential because the user may change the schedule after the agent finishes.

## 8. Suggested project structure

```text
ai-agent/
├── src/
│   ├── graphs/
│   │   ├── discovery.graph.ts
│   │   └── planning.graph.ts
│   ├── nodes/
│   │   ├── load-context.node.ts
│   │   ├── score-candidates.node.ts
│   │   ├── generate-framework.node.ts
│   │   ├── generate-itinerary.node.ts
│   │   ├── schema-validation.node.ts
│   │   ├── compute-cost.node.ts
│   │   ├── validate-plan.node.ts
│   │   └── repair-itinerary.node.ts
│   ├── tools/
│   │   ├── get-profile.tool.ts
│   │   ├── search-places.tool.ts
│   │   ├── get-menu.tool.ts
│   │   ├── get-travel-time.tool.ts
│   │   ├── get-weather.tool.ts
│   │   ├── compute-cost.tool.ts
│   │   └── validate-plan.tool.ts
│   ├── state/
│   │   ├── discovery.state.ts
│   │   └── planning.state.ts
│   ├── schemas/
│   │   ├── candidate.schema.ts
│   │   └── itinerary.schema.ts
│   ├── services/
│   │   ├── execution-budget.service.ts
│   │   └── best-draft.service.ts
│   └── index.ts
└── tests/
    ├── discovery.graph.test.ts
    ├── planning.graph.test.ts
    ├── repair-loop.test.ts
    ├── agent-limits.test.ts
    ├── compute-cost.test.ts
    └── validate-plan.test.ts
```

### Suggested planning state

```typescript
interface PlanningState {
  requestId: string;

  // Loaded from trusted backend context
  confirmedPlaceIds: string[];
  members: Member[];
  groupBudget: number;

  // Tool results
  travelTimeMatrix: TravelTimeMatrix | null;
  weather: WeatherData | null;

  // Planning
  currentPlan: Itinerary | null;
  bestPlan: Itinerary | null;
  validationResult: ValidationResult | null;

  // Execution limits
  toolCallCount: number;
  repairRound: number;
  startedAt: number;

  // Result
  status: "planning" | "valid" | "warning" | "failed";
  warning: string | null;
}
```

Do not let the LLM populate trusted fields such as member budgets, group ID, authenticated user ID, or confirmed place IDs. Load these from the backend.

## 9. Final flow summary

| Phase | Controller | Main output |
|---|---|---|
| Collect profile and places | Tools | Candidate data |
| Score and propose candidates | LLM | 8–12 candidate places |
| Confirm candidates | User | Confirmed place IDs |
| Gather travel/weather data | Tools | Planning context |
| Generate itinerary | LLM | Itinerary JSON |
| Calculate spending | Code | Spending breakdown |
| Validate itinerary | Code | V1–V5 result |
| Repair violations | LLM | Revised itinerary |
| Review and edit | User | Final draft |
| Validate and Save | Backend code | Persisted schedule |

## 10. Key implementation recommendation

Use **LangGraph** for the agent's reasoning and repair loop, but use **ASP.NET Core and the database** for authentication, group membership, confirmation states, budgets, and final Save authorization.

`compute_cost` and `validate_plan` are still two of the seven tools even though they contain no model calls. They can be invoked by deterministic LangGraph nodes rather than asking the LLM to decide when to calculate or validate. Log and count both invocations.
