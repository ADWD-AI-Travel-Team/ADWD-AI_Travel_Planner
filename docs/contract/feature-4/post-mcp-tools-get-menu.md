# Feature 4 MCP tool contract — `get_menu`

Status: normative for implementation · Owner: team · Feature of: AI Travel Planner

This file defines exactly one tool, invoked as the `toolName` of
`POST /mcp/tools`. The request envelope, transport authentication, run
authorization, call accounting, and shared problem-details rules live in
[`post-mcp-tools.md`](post-mcp-tools.md) and are not repeated here.

**Scope:** this file is normative for `get_menu` and supersedes the `get_menu`
subsection of section 3 in `post-mcp-tools.md`. The remaining six tools keep
that document as their contract.

Related: `get_profile`
([`post-mcp-tools-get-profile.md`](post-mcp-tools-get-profile.md)) and
`search_places`
([`post-mcp-tools-search-places.md`](post-mcp-tools-search-places.md)) are the
other two Graph 1 data tools.

## 1. Purpose

Return the complete checked menu and ticket set for one place, or for the whole
current candidate pool in a single call. Prices come from the catalog and are
never estimated by the model.

Menu items are what later stages price. `compute_cost` reads the same catalog
prices, so an item the model saw here is the item it may allocate later.

## 2. Arguments

```json
{ "place": "p001" }
```

```json
{ "place": "all" }
```

| Property | JSON type | Required | Rule |
| --- | --- | --- | --- |
| `place` | string | yes | Either a stable source place ID such as `p001`, or the exact literal `"all"`. |

- A place ID returns that place only. The place must be present in this run's
  current candidate pool, that is, in the most recent successful
  `search_places` result for the run.
- `"all"` returns every place in the run's current candidate pool, in ascending
  place ID order. This is the normal Graph 1 call: one call covers 8–12
  candidates instead of 8–12 calls.
- The argument object is closed. `runId`, `placeId`, `placeIds`, `accountId`,
  `groupId`, and every other property are rejected with
  `400 invalid-tool-request`.
- `place` is always sent. The tool-call log structure requires this argument on
  every `get_menu` line.

## 3. Result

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

| Property | JSON type | Rule |
| --- | --- | --- |
| `places` | array | Nonempty. One entry per returned place. |
| `places[].placeId` | string | Stable source place ID. |
| `places[].items` | array | Nonempty for an eligible place. The complete supplied valid set. |
| `places[].items[].itemId` | string | Stable source item ID such as `p001-m1`. This is the value `compute_cost` accepts. |
| `places[].items[].name` | string | Display name. |
| `places[].items[].kind` | string | One of `ticket`, `food`, `drink`, `service`. |
| `places[].items[].priceVnd` | integer | Nonnegative VND unit price. No fractional amount. |

The result is always wrapped in a `places` array, including for a single-place
call, so one shape serves both the single and the pooled call.

`itemId` is the MCP-side name for the same identity the F1 place-detail contract
calls `id`; `compute_cost` allocates by `itemId`.

## 4. Completeness rules

- Return the complete supplied valid set. Never invent, pad, truncate, or
  silently drop entries to reach a count.
- The product owner supplies 3–8 items for restaurants, cafes, bars, and malls.
  An attraction may legally have a single item, including a free entry at
  `0` VND.
- Planning requires at least one valid linked item, not a universal minimum of
  three.
- The entry ticket is one of the menu items, of kind `ticket`. `ticketPriceVnd`
  on the place summary is never added on top of a `ticket` item.

## 5. Pooled call behavior

For `"all"`:

- The pool is exactly the `items` of the run's most recent successful
  `search_places` result, ordered by place ID ascending.
- A place in the pool that has since become inactive, unpublished, deleted, or
  planning-ineligible is omitted from `places`. It is not an error, and it does
  not remove the other places.
- An unknown, inactive, unpublished, or ineligible single place ID is an
  explicit `422` tool error and returns no partial `places` array.
- If the run has no successful `search_places` result yet, `"all"` returns
  `409 no-candidate-pool`. An empty pool after a successful search returns `200`
  with an empty `places` array only when that search returned no items; a normal
  Graph 1 run therefore never sees an empty pool.

## 6. Errors

Shared envelope and transport failures behave as defined in
[`post-mcp-tools.md`](post-mcp-tools.md). Tool-specific conditions:

| Status | Code | Condition |
| ---: | --- | --- |
| `400` | `invalid-tool-request` | `place` is absent or not a string, the value is the empty string, or the argument object contains an unknown property. |
| `401` | `unauthenticated` | Missing, malformed, or mismatched `X-MCP-Secret-Key`, or no trusted orchestration context. |
| `404` | `run-not-found` | The run is absent or not owned by the authenticated caller. |
| `409` | `no-candidate-pool` | `"all"` was requested before any successful `search_places` in this run. |
| `409` | `planning-context-changed` | The run's bound membership is no longer valid. |
| `422` | `tool-data-not-found` | A single place ID is unknown, inactive, unpublished, planning-ineligible, or outside this run's candidate pool. |
| `429` | `tool-call-limit-reached` | This attempt would exceed the run's 12-call limit. |
| `503` | `tool-data-unavailable` | The menu source cannot be read. |
| `500` | `internal-error` | Unexpected failure. Return only the safe generic detail. |

`409 no-candidate-pool` is a new stable code introduced by this contract. It is
additive to the shared error table and applies only to `get_menu`.

## 7. Lists and ordering

`places` is sorted by place ID ascending; `items` preserves source order and
source ID order. There is no pagination and no cursor. Empty `items` is never
returned for a place that is present in `places`.

## 8. Accounting and logging

- Every attempted invocation consumes one call from the run's 12-call budget,
  including malformed arguments.
- A normal Graph 1 log line is
  `{"requestId": "r05", "seq": 3, "tool": "get_menu", "args": {"place": "all"}}`.
- Log the arguments exactly as the model sent them, before any server-side
  correction.
- `"all"` is one call. The server must not charge one call per resolved place.
- `toolCalls` in the run result must equal the number of log lines for the run.

## 9. Retries

The endpoint is a `POST` and each invocation is recorded and counted. Clients
must not retry automatically: a repeated request is a new attempt and consumes
another call. Menu data is read-only, so an explicit retry after a `503` is safe
but must be a deliberate decision that spends budget.

## 10. Versions

Initial version. Additive response properties are compatible. `"all"` is a
reserved value of `place`; adding another reserved value, renaming `place`,
changing its requiredness, or making the result non-array requires a separately
reviewed new version.

## 11. Decisions and amendments

### 2026-12-12 — `place` replaces `placeId`

The argument was renamed from `placeId` to `place` because the evaluation tool
log accepts only `place` for `get_menu` and treats any other argument name as a
wrong call. This rename is mandatory on its own: `get_menu` is the most frequent
call in the run, so a wrong argument name there alone can drag tool-call
structure to near zero.

### 2026-12-12 — One pooled call instead of one call per place

The 12-call budget is shared across both graphs. Per-place calls need 10 or more
calls for 8–12 candidates, which leaves nothing for `get_weather`,
`get_travel_time`, `compute_cost`, `validate_plan`, or a repair round. The
budget arithmetic is:

- Pooled: 1 `get_profile` + 1 `search_places` + 1 `get_menu` = 3 calls in
  Graph 1, leaving 9 for Graph 2.
- Graph 2 needs at least 4 calls, plus 2 per repair round, up to 2 rounds, so
  up to 8. Three plus eight is 11 of 12.

`"all"` is a reserved string value rather than a new argument because a new
argument would cost tool-structure score, while a reserved string keeps the
call structurally correct and honest in the log.

### 2026-12-12 — The result is always a `places` array

Wrapping the result in an array was chosen so a single-place call and a pooled
call share one schema. A union of "one place object" and "many place objects"
would force every caller to branch and would make the model-output schema
double-shaped.

### 2026-12-12 — Ineligible pool members are omitted, not fatal

During a pooled call, a place that became ineligible is dropped from the result.
Failing the whole call would waste the run's most valuable call because one
place went stale, and the agent already has a smaller usable pool to work from.

### 2026-12-12 — `409 no-candidate-pool` was added

Requesting `"all"` before searching is a programming or prompt error, not a data
shortage. A distinct `409` lets the orchestrator surface it immediately instead
of silently returning an empty array that looks like "no menus exist".
