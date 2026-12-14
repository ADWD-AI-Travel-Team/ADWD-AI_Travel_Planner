# Feature 4 MCP tool execution contract — `POST /mcp/tools`

Status: normative for implementation · Owner: team · Feature of: AI Travel Planner

## 1. Conventions, purpose, and access

### Fixed Feature 4 rules

The MCP adapter implements R1-R5 from
[`feature-4-agent-through-seven-tools.md`](../../Specs/feature-4-agent-through-seven-tools.md):

- **R1:** this endpoint is the only model-callable interface for the seven
  allowlisted data/compute tools. Orchestration may also project validated
  current-run tool results and the persisted confirmed-context artifact into
  model context. The endpoint must not expose database, filesystem, network,
  identity, or arbitrary-code operations. `compute_cost` is the sole source of
  computed money.
- **R2:** schedule output is schema-validated and reference-checked in the
  orchestrator before `validate_plan` is called.
- **R3:** tool calls and previews do not save or publish schedules. F5
  confirmations are required, and F6 performs the independent final Save gate.
- **R4:** orchestration has a shared 12-call limit, 2-repair limit, and 90-second
  active-time limit. This endpoint records every attempt and rejects call 13.
- **R5:** model/provider credentials and direct identity/authorization context
  remain on the backend. Graph 1 model context is limited to the trip request
  and permitted place/interest context. Graph 2 may receive minimum, validated
  current-run planning data through run-scoped aliases, including relevant
  menu details, budget caps, weather, travel times, computed cost summaries,
  and sanitized validation feedback. Tool arguments contain no
  account/group/member identity, monetary values, or budget values;
  `priceLevel` is the one categorical price filter.

**Model-context rule:** this contract includes catalog/menu price fields for
trusted orchestration and the user-facing candidate response. Under F4 R5, the
orchestrator must not place these prices in model prompts. In Graph 1, generate,
schema-check, and persist the candidate shortlist first; then invoke
`get_menu` as a deterministic orchestration step and attach the complete menu
results to the response shown to the user. Do not feed that result back to the
model. `search_places` also returns `ticketPriceVnd` on this server-side wire
contract, so the orchestrator must project its result onto an explicit
model-safe allowlist before adding place context to a prompt. For Graph 1, the
projection must exclude `priceLevel`, opening hours and information derived
from opening hours, in addition to `ticketPriceVnd` and all menu data and
prices. These fields remain available to trusted code where applicable; this
restriction does not change the `search_places` wire response or filters.
Graph 1 also excludes `visitedPlaceIds`, `startingPlaceId` and place descriptions
from prompts; previously visited places remain eligible. The approved
planning-data fields and remaining open bounds are in the
[candidate contract](graph1-candidates.md). Any later model prompt must
continue to receive only explicitly permitted fields. Tests must inspect
prompts as well as projections; a tool returning a field does not authorize
exposing it to a model.

For Graph 2, validated menu and budget context is planning guidance only:
model-generated prices and totals are never authoritative, and backend code
recalculates costs and enforces all budget constraints.

### Purpose, access, and identity

The endpoint is for trusted server-side planning orchestration, not a browser or
direct model call. The caller must be authenticated and authorized for the
planning run. The server verifies that `runId` exists and belongs to the
authenticated owner; a run identifier is not an authorization credential.
`runId` is orchestration metadata, not a tool argument. The orchestrator adds
it, and it must never be supplied by the model as part of `arguments`.

Calls from a browser, an end user, or any other client are forbidden. The
Python PlannerAgent is the only intended caller. Python authenticates to Core
by sending a server-only `X-MCP-Secret-Key` header. The handler requires the
dedicated Graph 1 worker credential, distinct from the legacy MCP secret.

The MCP secret is transport authentication for the trusted Python service. It
does not itself select a user or group and does not replace run authorization.
Core must still verify that `runId` belongs to the authorized planning run and
its server-resolved owner/context before every tool call.
The selected Graph 1 boundary additionally uses a worker-role credential in
`X-MCP-Secret-Key` and `X-Run-Capability`. Core validates the current lease and
fence for writes, including the tool-slot reservation performed by each
authorized tool call. Use `X-Lease-Id` and `X-Fencing-Token` for these calls.
Capability issuance and renewal are specified in the
[internal contract](graph1-internal-operations.md). The handler now enforces
this boundary, but worker integration, renewal and recovery remain incomplete.
Existing shared-secret-only clients must be updated before deployment.

### Wire conventions

- Request and response bodies use UTF-8 JSON.
- Server-to-server requests must include `X-MCP-Secret-Key`.
- The secret header must not be sent by the browser, written into JavaScript,
  placed in prompt text/log output, or included in query parameters or bodies.
- The deployment must serve `/mcp/tools` only through TLS and must not expose
  it as a public anonymous endpoint.
- Property names and tool names are case-sensitive.
- Success uses `application/json`; errors use `application/problem+json`.
- Responses use `Cache-Control: no-store`.
- Clients ignore additive response properties. Request and tool argument
  objects are closed; unknown properties are rejected.
- `Accept: application/json` is recommended. Query parameters are not used.
- Exactly one tool is invoked per request.
- The endpoint accepts only the seven `toolName` values listed below.
- The maximum schedule size is 7 consecutive trip dates and 12 stops per day.
- Every attempted tool invocation, including malformed arguments and tool
  errors, consumes one call from the Feature 4 per-run limit of 12.

## 2. Resource: tool request envelope

```json
{
  "runId": "11111111-1111-1111-1111-111111111111",
  "toolName": "get_profile",
  "arguments": {
    "member": "group"
  }
}
```

| Property | Type | Requirement |
| --- | --- | --- |
| `runId` | string | Required server-issued run ID in canonical GUID `D` format, added by trusted orchestration. |
| `toolName` | string | Required; exactly one supported function name. |
| `arguments` | object | Required; closed schema determined by `toolName`. |

Tool arguments must not contain `runId`, account/group/member IDs, monetary
values, budget amounts, calculated costs, credentials, or client-supplied
reference data. `search_places.priceLevel` is a categorical filter, not a
monetary value. Member allocations use only run-scoped aliases such as
`traveler-1`. Validated tool results may be projected into a model prompt under
R5, but tool output never grants the model authority to change trusted data.
Group, membership, budget, catalog, matrix, weather, and owner context are
resolved by the server from the authorized run.

## 3. Resources: tool arguments and results

This document is the single normative contract for all seven tools and the
shared `/mcp/tools` endpoint. The tool-specific argument/result rules are
defined here alongside the endpoint-wide envelope, authentication, call
accounting, and error mapping.

### `get_profile`

Return the planning run's frozen member hints for candidate scoring. The
member set and profile values come from the planning-session snapshot; a live
profile edit does not change an in-flight run.

Arguments (closed object):

```json
{ "member": "group" }
```

| Property | Type | Requirement |
| --- | --- | --- |
| `member` | string | Required. Exactly `"group"` or an exact run-scoped traveler alias such as `"traveler-1"`. |

`"group"` returns the full run member set in stable alias order with one tool
call. An exact alias returns only that member. Unknown properties, including
identity fields such as `accountId`, `groupId`, `memberId`, `name`, and `email`,
are rejected.

Result:

```json
{
  "members": [
    {
      "travelerAlias": "traveler-1",
      "interests": ["coffee", "history"],
      "visitedPlaceIds": ["p001"]
    }
  ]
}
```

| Property | Type | Rule |
| --- | --- | --- |
| `members` | array | Nonempty for a valid run; one entry per selected member. |
| `members[].travelerAlias` | string | Run-scoped alias, stable for the run. |
| `members[].interests` | string array | Saved order; empty is valid. |
| `members[].visitedPlaceIds` | string array | Public place IDs; duplicates removed and order has no meaning. Empty is valid. |

The server reads `planning_members.profile_snapshot`, not live profile tables.
The snapshot must contain string arrays `interests` and `visitedPlaceIds`.
Never return real names, display names, email addresses, account IDs, member
IDs, group IDs, avatars, or unrelated profile properties. `visitedPlaceIds` is
a scoring/variety hint; it does not remove a place from eligibility.

An unknown alias returns `422 tool-data-not-found`, never a fallback to the
whole group. An unavailable or malformed frozen snapshot returns
`503 tool-data-unavailable`.

### `search_places`

Return eligible HCMC place summaries matching optional exact catalog filters.
Results are candidates, not authorization to schedule or Save a place. The
argument object is closed and all supplied filters combine with AND.

```json
{
  "type": "museum",
  "district": "Quận 3",
  "setting": "indoor",
  "priceLevel": 2,
  "date": "2026-12-20",
  "time": "08:00"
}
```

| Property | Type | Requirement |
| --- | --- | --- |
| `type` | string | Optional exact currently published catalog category code, e.g. `museum` or `cafe`. |
| `district` | string | Optional exact currently published district label. |
| `setting` | string | Optional; exactly `"indoor"` or `"outdoor"`. |
| `priceLevel` | integer | Optional; from 1 through 4. |
| `date` | string | Optional local date in exact `yyyy-MM-dd` format. |
| `time` | string | Optional local `HH:mm`, or `"24:00"`; requires `date`. |

An unpublished `type` or `district` returns `400 invalid-tool-request`, not an
empty result. `setting` filters by the exact classification; omitting it does
not add a setting restriction. `time` without `date` is invalid. `date` without
`time` uses the run's configured `dailyStart`. Date/time filtering asks whether
the place is open at one local instant; it does not guarantee a later scheduled
stop is continuously open. The server resolves this in `Asia/Ho_Chi_Minh`
(UTC+07:00). The pair filters results; it does not alter eligibility.

Only active, published, non-deleted HCMC places passing the shared Feature 1
planning-eligibility policy are returned: usable opening hours, known
nonnegative ticket price, at least one valid linked menu/ticket item, known
indoor/outdoor classification, and no planning restriction.

Result:

```json
{
  "items": [
    {
      "placeId": "p001",
      "name": "Bảo tàng Chứng tích Chiến tranh",
      "nameEn": "War Remnants Museum",
      "category": "museum",
      "categoryLabel": "Bảo tàng",
      "district": "Quận 3",
      "address": "28 Võ Văn Tần, TP.HCM",
      "description": "Public place description.",
      "interests": ["history", "culture"],
      "priceLevel": 2,
      "ticketPriceVnd": 60000,
      "indoorOutdoor": "indoor",
      "typicalDurationMin": 120,
      "openingHours": {
        "mon": [{"opensAt": "07:30", "closesAt": "17:30"}],
        "tue": [],
        "wed": [],
        "thu": [],
        "fri": [],
        "sat": [],
        "sun": []
      },
      "planningEligibility": {
        "eligible": true,
        "reasons": []
      }
    }
  ]
}
```

| Property | Type | Rule |
| --- | --- | --- |
| `items` | array | Always present; may be empty when no eligible places match. |
| `items[].placeId` | string | Stable source place ID, not a database UUID. |
| `items[].name`, `category`, `categoryLabel`, `district`, `address`, `description` | string | Public catalog summary fields. |
| `items[].nameEn` | string or null | English name if supplied. |
| `items[].interests` | string array | Catalog tags, not member profile interests. |
| `items[].priceLevel` | integer or null | Catalog level from 1 to 4 when known. |
| `items[].ticketPriceVnd` | integer | Ticket/admission price from catalog; known and nonnegative for every returned eligible place. |
| `items[].indoorOutdoor` | string | Exactly `"indoor"` or `"outdoor"` for every returned eligible place. |
| `items[].typicalDurationMin` | integer or null | Usual visit duration when known. |
| `items[].openingHours` | object | Weekly `mon`–`sun` arrays of `{opensAt, closesAt}`. Returned eligible places have usable hours; overnight closing may reach `26:00`. |
| `items[].planningEligibility` | object | `{ "eligible": true, "reasons": [] }` for every returned place. |

`items` is sorted by stable place ID ascending and contains at most 50 places.
There is no pagination, `pageSize`, `cursor`, or `nextCursor`. Menu items are
not included; use `get_menu` for those.

### `get_menu`

Return the complete checked menu/ticket set for the persisted Graph 1 candidate
shortlist in one call. The argument object is closed. This call runs after the
model proposal has passed schema/reference checks and before the user confirms
it; it does not resume or modify model generation.

```json
{ "place": "candidate-shortlist" }
```

| Property | Type | Requirement |
| --- | --- | --- |
| `place` | string | Required. Exactly the reserved value `"candidate-shortlist"`. |

`"candidate-shortlist"` reads the server-persisted, schema-validated candidate
proposal, not the full search candidate pool or catalog. It returns all proposed
places in one tool call. The candidate proposal must be persisted before the
call; the tool must not trust a list of IDs supplied in `arguments`. After user
confirmation, Graph 2 filters the persisted menu snapshot by the confirmed
selection and does not call `get_menu` again.

For the selected Graph 1 design, Core reads the shortlist menus and approved
catalog fields from a consistent database view and durably stages them against
the run, proposal and current lease during this single tool call. A staging
failure makes the tool call fail; it must not return success. The tool response
shape below is unchanged and the staged data is not a ready candidate result.
This staging behavior is not yet implemented.

The target storage is private PostgreSQL JSONB on the run: `candidates` for the
validated proposal and `candidate_menu_snapshot` for the complete matching menu
result. These fields are mapped in `AgentRun`; the corresponding migration must
be reviewed and applied separately before use against a database.
The candidate response must not be marked ready for confirmation until the
menu snapshot and the approved catalog display snapshot are persisted against
the same proposal. The catalog snapshot's storage and concurrency mechanism
remain to be designed; it is not part of the existing menu snapshot mapping.
Failures must not produce a partial or success-shaped result.

Result:

```json
{
  "places": [
    {
      "placeId": "p001",
      "items": [
        {
          "itemId": "p001-m1",
          "name": "Vé thông thường (người lớn)",
          "kind": "ticket",
          "priceVnd": 60000
        }
      ]
    }
  ]
}
```

`places` is always an array, even for one place. Every item has a stable source
`itemId`, display `name`, `kind` (`ticket`, `food`, `drink`, or `service`), and
nonnegative integer VND unit `priceVnd`. Return the complete supplied valid
set; never invent, pad, truncate, or silently drop entries. Attractions may
have one valid item, including a zero-priced entry. The supplied 3–8 item
expectation for restaurants/cafes/bars/malls is a catalog-content expectation,
not a reason to synthesize missing items. A ticket is one of the menu items;
do not add `ticketPriceVnd` on top of a ticket item.

Before returning, the server rechecks every requested proposal place
against the current public catalog and shared eligibility policy. If any place
is missing or ineligible, the whole request fails with `422
tool-data-not-found`; never return a partial `places` array. The list is
ordered by place ID ascending and items are ordered by source item ID
ascending.

`candidate-shortlist` requires a persisted proposal with 8–12 distinct place
IDs, all drawn from that run's `candidate_pool`. If no valid proposal is ready,
return `409 candidate-proposal-not-ready`. Candidate confirmation separately
validates that `selectedPlaceIds` is a distinct 1–12-place subset of the
proposal and that `pinnedPlaceIds` is a distinct subset of the selection.

The persisted `candidates` JSONB value is an object containing a `candidates`
array of proposal objects with string `placeId` fields; other proposal fields
hold the schema-validated scores and framework. The menu handler validates the
array bounds, unique place IDs and membership in the stored search pool; the
proposal-writing orchestration must validate the full proposal schema and
references before persistence.

### `get_travel_time`

Arguments:

```json
{
  "fromPlaceIds": ["p001", "p002"],
  "toPlaceIds": ["p002", "p003"]
}
```

Both arrays are required and contain 1–50 stable place IDs. The arrays must
have the same length. Entries are paired by index: index `i` queries the
precomputed motorbike matrix from `fromPlaceIds[i]` to `toPlaceIds[i]`. The
server does not call a live routing service or estimate a missing pair.

Result:

```json
{
  "durations": [
    {
      "fromPlaceId": "p001",
      "toPlaceId": "p002",
      "durationMinutes": 25
    },
    {
      "fromPlaceId": "p002",
      "toPlaceId": "p003",
      "durationMinutes": 18
    }
  ]
}
```

The `durations` array preserves input order and has exactly the same length as
the input arrays. Each `durationMinutes` is the authoritative integer duration
in minutes for that index-paired route. A missing matrix pair is an explicit
tool error, never a guessed duration. If any pair is missing or any place ID
is unknown, return no partial `durations` array.

### `get_weather`

Arguments:

```json
{
  "startDate": "2026-12-20",
  "endDate": "2026-12-22"
}
```

Dates are local `YYYY-MM-DD` dates in `Asia/Ho_Chi_Minh`. The inclusive range
must contain 1–7 consecutive dates.

Result:

```json
{
  "days": [
    {
      "date": "2026-12-20",
      "rainProbabilityPercent": [6, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1, 2, 4, 8, 15, 24, 32, 40, 46, 49, 45, 37, 29, 20]
    },
    {
      "date": "2026-12-21",
      "rainProbabilityPercent": [11, 4, 1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 6, 14, 21, 28, 34, 37, 34, 29, 22, 15]
    },
    {
      "date": "2026-12-22",
      "rainProbabilityPercent": [8, 2, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1, 2, 5, 9, 12, 15, 19, 20, 19, 16, 13, 10]
    }
  ],
  "publicHolidays": []
}
```

`days` contains one entry for every requested local date, ordered from
`startDate` through `endDate`. `rainProbabilityPercent` is an array of exactly
24 integers from 0 through 100. Array index `h` is the hourly rain probability
for local hour `h` on that date, from `00:00` through `23:00`. For example,
index 17 represents `17:00–18:00`.

An incomplete array or a day with fewer/more than 24 values means the forecast
is unavailable and outdoor schedule intervals fail V5 closed. An empty `days`
array is invalid: the requested range must be represented completely or produce
a tool-data-unavailable error. `publicHolidays` contains authoritative holiday
entries in the requested date range. An empty array means no configured public
holiday falls in the range. The existing public-holiday object shape remains:
`{ "date": "YYYY-MM-DD", "name": "Holiday name" }`.

### `compute_cost`

Arguments contain the schedule only:

```json
{
  "days": [
    {
      "date": "2026-12-20",
      "stops": [
        {
          "placeId": "p001",
          "startTime": "08:00",
          "endTime": "09:30",
          "items": [
            {
              "travelerAlias": "traveler-1",
              "itemId": "p001-m1",
              "quantity": 1
            },
            {
              "travelerAlias": "traveler-2",
              "itemId": "p001-m2",
              "quantity": 1
            }
          ]
        }
      ]
    }
  ]
}
```

Dates and times use the Feature 4 itinerary shape: `YYYY-MM-DD` and local
`HH:mm`; stops are ordered; quantities are positive integers; and each item
belongs to the stop's place. Every item allocation has a run-scoped
`travelerAlias`, a valid `itemId`, and a positive `quantity`; each member may
choose a different item at the same place. For example, traveler-1 may choose
`p001-m1` (Phở) while traveler-2 chooses `p001-m2` (Bún bò), or both may choose
the same item. A member's item and quantity must not be represented as a
group-level or shared choice. Two allocations for the same stop, item, and
traveler alias are prohibited; split them by quantity instead. References and
aliases must belong to this run. Prices, budgets, totals, member/group
identities, and extra fields are rejected.

Result:

```json
{
  "groupTotalVnd": 120000,
  "members": [
    {
      "travelerAlias": "traveler-1",
      "totalVnd": 120000
    }
  ]
}
```

The server calculates amounts from trusted catalog prices. No model-supplied
monetary values are used. The result exposes only computed totals, not internal
member identifiers or budget-limit flags. `validate_plan` reports budget-limit
violations through V4.

### `validate_plan`

Arguments use the same closed schedule shape as `compute_cost`, with no
additional reference data or calculated monetary fields.

Result:

```json
{
  "valid": false,
  "violations": [
    {
      "rule": "V3",
      "code": "travel-gap-too-short",
      "message": "Travel time exceeds the available gap."
    }
  ]
}
```

Validation is deterministic backend code over the schedule and trusted,
run-bound context. `rule` is one of `V1`–`V5`; `code` is a stable violation
code; `message` is safe for the model to use as repair feedback. Return all
detected violations in V1-to-V5 order and then schedule order. The F6 Save-time
validator independently revalidates the final edited schedule; this tool does
not save or share a draft.

## 4. Endpoint

### `POST /mcp/tools`

#### Request

- Method: `POST`
- Path: `/mcp/tools`
- Authentication:
  - `X-MCP-Secret-Key: <server-only shared secret>` is required.
  - The request must also carry the trusted orchestration context for the run.
  - The caller must own the run, or Core must verify the run through the
    authenticated internal orchestration context.
- Headers: `Content-Type: application/json`; `Accept: application/json`
  recommended. Do not add cookies or browser session headers.
- Query: none.
- Body: one request envelope from section 2; `toolName` selects exactly one
  tool and `arguments` must match that tool's closed schema in section 3.
- `runId` is a server-issued canonical GUID in `D` format; it is orchestration
  metadata, not a tool argument.

#### Processing

Authenticate and authorize the run before reading planning data. Validate the
envelope and selected tool arguments, resolve trusted owner/group/member/budget
context from the run, then invoke exactly one allowlisted tool. Do not accept
identity or trusted reference data from the model. Record the actual validated
tool call, outcome, sequence, and duration against the run.

Authentication precedence:

1. Reject requests with a missing, malformed, unknown, or mismatched
   `X-MCP-Secret-Key` as `401 unauthenticated`.
2. Reject any request that supplies browser/session/user/group identity fields
   instead of using the trusted run context as `400 invalid-tool-request`.
3. Validate `runId` ownership/context before inspecting tool arguments or reading
   planning data.
4. Verify the tool arguments and execute exactly one allowlisted tool.

The MCP secret should be compared in constant time. It must not be treated as
valid by string logging, URL matching, query parameters, or prompt content.
Secret rotation must deploy the new value to both Core and PlannerAgent without
publishing it to a client or retaining it in run logs.

Core reads `MCP__SecretKey` from secret configuration. Matrix and frozen weather
file paths can be overridden with `MCP__TravelTimeMatrixPath` and
`MCP__WeatherDataPath`; when unset, the Web API uses the bundled files under
`atp-data-export`. The bundled weather fixture is explicitly frozen and is not
a live forecast.

The orchestration layer must also enforce R4 across this endpoint and model
calls:

- after service/run authorization, atomically reserve a tool-call slot before
  validating arguments or executing the tool; malformed and unsupported
  attempts consume a slot;
- reserve at most 12 slots per run. At the limit, reject and audit further
  requests without executing a tool or incrementing the reserved-slot counter
  beyond 12. Unauthorized requests must not change the run counter;
- share the 90-second active-time budget with model calls and repairs;
- apply no more than 2 repair rounds to candidate or schedule model output;
- return `TOOL_CALL_LIMIT`, `TIME_LIMIT`, or `REPAIR_LIMIT` only for private
  limit drafts and never as validation or Save success.

#### Responses

Return `200 application/json` with the selected tool's result:

```json
{
  "toolName": "get_travel_time",
  "result": {
    "durations": [
      {
        "fromPlaceId": "p001",
        "toPlaceId": "p002",
        "durationMinutes": 25
      }
    ]
  }
}
```

The response requires `toolName` and `result` at the envelope level. `result`
matches the selected tool's result resource in section 3. Clients ignore
additive response properties.

#### Error statuses

Every 4xx/5xx response uses RFC 9457 Problem Details with `type`, `title`,
`status`, `detail`, and `instance`; a stable `code` identifies the condition.
Do not return exception text, SQL, internal paths, secrets, or account/group
identifiers. The `status` property matches the HTTP status.

| Status | Code | Condition |
| ---: | --- | --- |
| `400` | `invalid-tool-request` | Malformed envelope, unsupported `toolName`, unknown field, or invalid argument shape/value. |
| `401` | `unauthenticated` | Missing, malformed, or mismatched `X-MCP-Secret-Key`, or no valid trusted orchestration context. |
| `404` | `run-not-found` | Run is absent or not owned by the authenticated caller; do not disclose which case occurred. |
| `409` | `planning-context-changed` or `candidate-proposal-not-ready` | The run context changed or the candidate proposal is not ready for `get_menu`. |
| `422` | `tool-data-not-found` | A requested alias, candidate place, eligible menu, or exact matrix pair is missing or invalid; return no fabricated or partial result. |
| `429` | `tool-call-limit-reached` | This attempt would exceed the 12-call per-run limit. |
| `503` | `tool-data-unavailable` | An authoritative profile, catalog/menu, matrix, weather, or holiday source is unavailable. |
| `500` | `internal-error` | Unexpected server failure; return only a safe generic detail. |

Malformed attempts count against the per-run call limit. A missing matrix pair
is a `422` tool error when the matrix is available; an unavailable matrix
source is `503`. Missing hourly forecast coverage is returned as incomplete
available data so `validate_plan` can fail outdoor stops closed; an unavailable
weather source is `503`.

#### Lists

`get_profile.members` follows the run's stable alias order;
`get_profile.interests` preserves each member's saved order. The order of
`visitedPlaceIds` has no semantic meaning and duplicates are removed.
`search_places.items` is sorted by stable source place ID in ascending order,
has no pagination, and an available search with no matches returns `200` and an
empty `items` array. `get_menu.places` is sorted by place ID and each complete
`items` array is sorted by source item ID. `get_weather.days` is ordered by
requested local date, and each
`rainProbabilityPercent` array is ordered from local hour 00:00 to 23:00;
`get_weather.publicHolidays` by date. `compute_cost.members` follows the run's
stable member-alias order. `validate_plan.violations` is ordered by rule (`V1`
through `V5`) and then schedule order.

An empty `interests`, `visitedPlaceIds`, search `items`, or
`validate_plan.violations` array is valid. An empty weather `days` array or an incomplete 24-value day means forecast
intervals are unavailable and cannot make an outdoor stop pass V5.
For a valid run, `get_profile.members` is nonempty. A valid candidate proposal
contains 8–12 distinct places; a valid confirmed selection contains 1–12
distinct places. Each returned `get_menu.places[].items` array is nonempty for
an eligible place. Confirmation reuses the saved menu snapshot filtered to the
selected places.

#### Retries

The endpoint is a `POST` and each invocation is counted and recorded, even
though the tools do not save or publish schedules. Clients must not
automatically retry a timed-out or failed request: a repeated request is a new
attempt and can consume another call from the run's 12-call limit. This draft
defines no idempotency key or replay behavior. Retry/idempotency behavior must
be agreed before implementation if callers need safe automatic retries.

## 5. Security and behavior constraints

- R1: expose only the seven allowlisted tools; reject direct data access,
  arbitrary code, and unsupported tool names.
- R2: enforce closed model/schedule schemas before `validate_plan`.
- R3: `validate_plan` is advisory and must never save or publish; F6 always
  revalidates a user-edited final revision at Save.
- R4: 12 calls, 2 repairs, and 90 seconds are backend-owned limits.
- R5: no key, secret, session, account, group, name, or email is model-visible
  or written into sanitized tool logs.
- `/mcp/tools` requires `X-MCP-Secret-Key`; only the backend Python
  PlannerAgent and approved backend operations tooling may hold it. Browser
  JavaScript, public configuration, prompts, traces, and tool logs must never
  contain or reveal it.
- Item allocations are member-specific. Backend cost and V4 validation must
  sum each member's selected item quantities at their authoritative unit
  prices; the model must not assume that all members share one item choice.
- Authenticate and authorize before resolving any private run data.
- Resolve owner, group, membership, budgets, and run-scoped aliases from trusted
  server state. Never trust `runId` alone or accept identities in `arguments`.
- Validate every argument before data access; reject unknown properties.
- Use only the configured authoritative sources. Never invent matrix values,
  forecasts, prices, budgets, or successful validation results.
- `compute_cost` is the sole source of computed monetary values.
- `validate_plan` is advisory for the private preview, not the F6 Save gate.
- Log the actual tool name, validated arguments, result/outcome, sequence, and
  duration against the run; redact credentials and direct personal identifiers.
- This endpoint is read/compute-only. It does not start runs, persist drafts,
  save schedules, or publish schedules.

## 6. Versions

This draft defines the initial contract; no wire-level API-version field is
included. Once approved, treat it as version 1. Additive response fields are
compatible because clients ignore unknown response properties. Adding optional
request properties is compatible only when existing requests remain valid;
unknown request properties continue to be rejected. Renaming or removing a
tool/property, changing a property's type or meaning, changing requiredness,
or changing ordering semantics requires a separately reviewed new version.

## 7. Open decisions before PlannerAgent integration

- Confirm the weather provider's exact timestamp, coverage, and holiday fields
  before mapping them to the proposed result schema.
- Review the proposed `compute_cost` result property names and over-limit flags
  against the final F4 UI/repair contract.
- Configure Core with `Mcp__SecretKey` and PlannerAgent with `MCP_SECRET_KEY`,
  using separately managed but identical secret values. Store both in backend
  secret configuration, not in source control or `.env` files committed to the
  repository. Confirm TLS and network isolation so only the PlannerAgent service
  can reach `/mcp/tools`; document the secret rotation procedure.
- At PlannerAgent integration, project only task-relevant current-run
  tool results into model context under R5. Menu prices may be included when
  needed for planning; direct identities and credentials must remain backend
  only, and final cost must always be recomputed by `compute_cost`.
