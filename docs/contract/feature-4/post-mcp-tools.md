# Feature 4 MCP tool execution contract — `POST /mcp/tools`

Status: normative for implementation · Owner: team · Feature of: AI Travel Planner

## 1. Conventions, purpose, and access

### Fixed Feature 4 rules

The MCP adapter implements R1-R5 from
[`feature-4-agent-through-seven-tools.md`](../../Specs/feature-4-agent-through-seven-tools.md):

- **R1:** this endpoint is the only model-facing data/compute boundary. It
  exposes only the seven allowlisted tools and must not expose database,
  filesystem, network, identity, or arbitrary-code operations.
  `compute_cost` is the sole source of computed money.
- **R2:** schedule output is schema-validated and reference-checked in the
  orchestrator before `validate_plan` is called.
- **R3:** tool calls and previews do not save or publish schedules. F5
  confirmations are required, and F6 performs the independent final Save gate.
- **R4:** orchestration has a shared 12-call limit, 2-repair limit, and 90-second
  active-time limit. This endpoint records every attempt and rejects call 13.
- **R5:** model/provider credentials and trusted identity/budget context remain
  on the backend. Tool arguments contain no account/group/member/price/budget
  identity; model-visible context contains only the trip request and permitted
  place/interest context.

### Purpose, access, and identity

The endpoint is for trusted server-side planning orchestration, not a browser or
direct model call. The caller must be authenticated and authorized for the
planning run. The server verifies that `runId` exists and belongs to the
authenticated owner; a run identifier is not an authorization credential.
`runId` is orchestration metadata, not a tool argument. The orchestrator adds
it, and it must never be supplied by the model as part of `arguments`.

Calls from a browser, an end user, or any other client are forbidden. The
Python PlannerAgent is the only intended caller. Python authenticates to Core
by sending a server-only `X-MCP-Secret-Key` header. The header value is the
shared MCP service secret from backend environment/secret configuration.

The MCP secret is transport authentication for the trusted Python service. It
does not itself select a user or group and does not replace run authorization.
Core must still verify that `runId` belongs to the authorized planning run and
its server-resolved owner/context before every tool call.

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
  "runId": "opaque-run-id",
  "toolName": "get_travel_time",
  "arguments": {
    "fromPlaceIds": ["p001", "p002"],
    "toPlaceIds": ["p002", "p003"]
  }
}
```

| Property | Type | Requirement |
| --- | --- | --- |
| `runId` | string | Required opaque run identifier added by trusted orchestration. |
| `toolName` | string | Required; exactly one supported function name. |
| `arguments` | object | Required; closed schema determined by `toolName`. |

Tool arguments must not contain `runId`, account or group IDs, member IDs,
budgets, prices, calculated costs, credentials, or client-supplied reference
data. Member allocations use only run-scoped aliases such as `traveler-1`.
Group, membership, budget, catalog, matrix, weather, and owner context are
resolved by the server from the authorized run.

## 3. Resources: tool arguments and results

**Three tools have their own contract files.** `get_profile`, `search_places`,
and `get_menu` are specified in
[`post-mcp-tools-get-profile.md`](post-mcp-tools-get-profile.md),
[`post-mcp-tools-search-places.md`](post-mcp-tools-search-places.md), and
[`post-mcp-tools-get-menu.md`](post-mcp-tools-get-menu.md). Those files are
normative for those three tools and replace the three subsections below, which
are retained only as history. `get_travel_time`, `get_weather`, `compute_cost`,
and `validate_plan` remain governed by this document.

### `get_profile`

Arguments:

```json
{}
```

The server reads current member profiles from the authorized run's
server-resolved group context. Model arguments cannot select members, users, or
a group.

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

Each member has a run-scoped `travelerAlias`, their saved ordered interests,
and visited public place identifiers. Do not return names, display names,
emails, account/member IDs, or unrelated profile properties. Empty interests
and visited-place arrays are valid.

### `search_places`

Arguments contain optional exact catalog filters and bounded cursor pagination:

```json
{
  "category": "museum",
  "district": "Quận 3",
  "priceLevel": 2,
  "indoorOutdoor": "indoor",
  "openDuring": {
    "start": "2026-12-20T08:00:00+07:00",
    "end": "2026-12-20T12:00:00+07:00"
  },
  "pageSize": 10,
  "cursor": null
}
```

`category` and `district`, when present, must exactly match currently published
catalog values. `priceLevel` is an integer from 1 to 4.
`indoorOutdoor`, when present, must be exactly `"indoor"` or `"outdoor"` and
filters results to places with that exact planning classification. Omitting it
does not restrict the result to indoor or outdoor places. `openDuring` is either
absent or has both local `start` and `end` timestamps with the
`Asia/Ho_Chi_Minh` offset; `end` must be later than `start`. Its half-open
window matches any positive overlap with valid opening hours; it does not
assert that a future scheduled stop is continuously open. All supplied filters
combine with AND. Only currently active, published, planning-eligible HCMC
places are returned. Eligibility is checked against usable hours, required
admission/menu data, and known indoor/outdoor classification.

`pageSize` is an integer from 1 to 50 and defaults to 10. `cursor` is an opaque
server-issued continuation token; omit it or send `null` for the first page.
The response's `nextCursor` is `null` when no further page exists. At most 50
places are returned per call.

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
        "tue": [{"opensAt": "07:30", "closesAt": "17:30"}],
        "wed": [{"opensAt": "07:30", "closesAt": "17:30"}],
        "thu": [{"opensAt": "07:30", "closesAt": "17:30"}],
        "fri": [{"opensAt": "07:30", "closesAt": "17:30"}],
        "sat": [{"opensAt": "07:30", "closesAt": "17:30"}],
        "sun": [{"opensAt": "07:30", "closesAt": "17:30"}]
      },
      "planningEligibility": {
        "eligible": true,
        "reasons": []
      }
    }
  ],
  "nextCursor": null
}
```

`items` is always present and may be empty. `openingHours` contains verified
weekly opening intervals. `priceLevel` and `typicalDurationMin` may be `null`;
ticket/admission price and the complete valid linked menu/ticket set are
checked for eligibility. The returned place summary does not contain menu
items; call `get_menu` to retrieve selectable items. A cursor traverses a stable
source-place-ID ascending order. Search results are candidates, not
authorization to schedule or Save a place.

### `get_menu`

Arguments:

```json
{
  "placeId": "p001"
}
```

`placeId` is a stable public place identifier present in this run's eligible
search results. The server rechecks that the place is currently active,
published, and planning-eligible before returning its complete source-linked
menu/ticket set.

Result:

```json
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
```

Each item has a stable source item ID, display name, kind (`ticket`, `food`,
`drink`, or `service`), and a nonnegative integer VND unit price. Return the
complete supplied valid set without inventing, padding, truncating, or silently
dropping invalid entries. Planning eligibility requires at least one valid
linked item. For restaurants, cafes, bars, and malls, return the PO-supplied
3–8 items; attractions may have one valid item, including a zero-priced entry.
Do not pad or truncate a supplied set to meet a count. Unknown, inactive,
unpublished, or ineligible places return an explicit tool error.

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

- increment the per-run tool-call count before or atomically with each attempt;
- reject malformed and unsupported calls at call 13 or later without executing
  the tool;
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
| `401` | `unauthenticated` | Missing, malformed, expired, unknown, or mismatched `X-MCP-Secret-Key`, or no valid trusted orchestration context. |
| `404` | `run-not-found` | Run is absent or not owned by the authenticated caller; do not disclose which case occurred. |
| `409` | `planning-context-changed` | The run's bound membership context is no longer valid. |
| `422` | `tool-data-not-found` | A required referenced record, eligible menu, or exact matrix pair is missing; return no fabricated result. |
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
`visitedPlaceIds` has no semantic meaning. `search_places.items` is sorted by
stable source place ID in ascending order and uses `nextCursor` for pagination;
an available search with no matches returns `200` and an empty `items` array.
`get_menu.items` follows source order/ID and is complete for the eligible
place. `get_weather.days` is ordered by requested local date, and each
`rainProbabilityPercent` array is ordered from local hour 00:00 to 23:00;
`get_weather.publicHolidays` by date. `compute_cost.members` follows the run's
stable member-alias order. `validate_plan.violations` is ordered by rule (`V1`
through `V5`) and then schedule order.

An empty `interests`, `visitedPlaceIds`, search `items`, or
`validate_plan.violations` array is valid. An empty weather `days` array or an incomplete 24-value day means forecast
intervals are unavailable and cannot make an outdoor stop pass V5.
For a valid run, `get_profile.members` is nonempty; `get_menu.items` is
nonempty for an eligible place.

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

## 7. Open decisions before implementation

- Confirm the weather provider's exact timestamp, coverage, and holiday fields
  before mapping them to the proposed result schema.
- Review the proposed `compute_cost` result property names and over-limit flags
  against the final F4 UI/repair contract.
- Configure Core with `Mcp__SecretKey` and PlannerAgent with `MCP_SECRET_KEY`,
  using separately managed but identical secret values. Store both in backend
  secret configuration, not in source control or `.env` files committed to the
  repository. Confirm TLS and network isolation so only the PlannerAgent service
  can reach `/mcp/tools`; document the secret rotation procedure.
