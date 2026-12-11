# Feature 4 MCP tool execution contract — `POST /mcp/tools`

## 1. Conventions, purpose, and access

### Purpose, access, and identity

The endpoint is for trusted server-side planning orchestration, not a browser or
direct model call. The caller must be authenticated and authorized for the
planning run. The server verifies that `runId` exists and belongs to the
authenticated owner; a run identifier is not an authorization credential.
`runId` is orchestration metadata, not a tool argument. The orchestrator adds
it, and it must never be supplied by the model as part of `arguments`.

The HTTP authentication mechanism for a separate Python-to-Core deployment
remains to be decided before implementation. This draft does not define or
authorize a service credential.

### Wire conventions

- Request and response bodies use UTF-8 JSON.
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
    "fromPlaceId": "p001",
    "toPlaceId": "p002"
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
  "openDuring": {
    "start": "2026-12-20T08:00:00+07:00",
    "end": "2026-12-20T12:00:00+07:00"
  },
  "pageSize": 10,
  "cursor": null
}
```

`category` and `district`, when present, must exactly match currently published
catalog values. `priceLevel` is an integer from 1 to 4. `openDuring` is either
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
  "fromPlaceId": "p001",
  "toPlaceId": "p002"
}
```

Both values are required stable place IDs. The server returns the precomputed
motorbike matrix duration; it does not call a live routing service or estimate
a missing pair.

Result:

```json
{
  "durationMinutes": 25
}
```

`durationMinutes` is the authoritative integer duration in minutes. A missing
matrix pair is an explicit tool error, never a guessed duration.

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
  "hours": [
    {
      "start": "2026-12-20T08:00:00+07:00",
      "rainProbabilityPercent": 40
    }
  ],
  "publicHolidays": [
    {
      "date": "2026-12-20",
      "name": "Example holiday"
    }
  ]
}
```

`hours` contains available hourly forecast intervals overlapping the requested
dates; `start` is the interval start and the interval covers the following
hour. `rainProbabilityPercent` is an integer from 0 to 100. `publicHolidays`
contains the authoritative holiday entries in the requested date range. An
empty or incomplete forecast is not evidence of dry weather: outdoor schedule
intervals without complete forecast coverage fail V5 closed. The sample holiday
name is illustrative, not a configured holiday record.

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
              "itemId": "item-001",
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
belongs to the stop's place. References and aliases must belong to this run.
Prices, budgets, totals, member/group identities, and extra fields are rejected.

Result:

```json
{
  "groupTotalVnd": 120000,
  "groupOverBudget": false,
  "members": [
    {
      "travelerAlias": "traveler-1",
      "totalVnd": 120000,
      "memberOverBudget": false,
      "lowestGroupCapExceeded": false
    }
  ]
}
```

The server calculates amounts from current trusted catalog prices and the
run-bound group's current member caps and group total. No model-supplied
monetary values are used. The result exposes computed totals and over-limit
indicators, not internal member identifiers.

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
- Authentication: valid authenticated orchestration context required; the
  caller must own the `runId`.
- Headers: `Content-Type: application/json`; `Accept: application/json`
  recommended.
- Query: none.
- Body: one request envelope from section 2; `toolName` selects exactly one
  tool and `arguments` must match that tool's closed schema in section 3.

#### Processing

Authenticate and authorize the run before reading planning data. Validate the
envelope and selected tool arguments, resolve trusted owner/group/member/budget
context from the run, then invoke exactly one allowlisted tool. Do not accept
identity or trusted reference data from the model. Record the actual validated
tool call, outcome, sequence, and duration against the run.

#### Responses

Return `200 application/json` with the selected tool's result:

```json
{
  "toolName": "get_travel_time",
  "result": {
    "durationMinutes": 25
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
| `401` | `unauthenticated` | Missing or expired authenticated orchestration context. |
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
place. `get_weather.hours` is ordered by interval start and
`get_weather.publicHolidays` by date. `compute_cost.members` follows the run's
stable member-alias order. `validate_plan.violations` is ordered by rule (`V1`
through `V5`) and then schedule order.

An empty `interests`, `visitedPlaceIds`, search `items`, or
`validate_plan.violations` array is valid. An empty weather `hours` array means
no forecast intervals are available and cannot make an outdoor stop pass V5.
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

- Confirm authentication for the Python Agent calling the Core API and how
  that request carries trusted owner/run context.
- Confirm the weather provider's exact timestamp, coverage, and holiday fields
  before mapping them to the proposed result schema.
- Review the proposed `compute_cost` result property names and over-limit flags
  against the final F4 UI/repair contract.
