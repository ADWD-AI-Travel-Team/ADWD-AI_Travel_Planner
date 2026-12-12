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

Return the complete checked menu and ticket set for one place, or for every
place in the run's confirmed selection in one call. Prices come from the catalog
and are never estimated by the model.

This is the menu step that precedes costing: `compute_cost` reads the same
catalog prices, so an item the model saw here is the item it may allocate.

**Timing:** the confirmed-selection call happens after the user confirms
candidates, at the start of schedule generation. Graph 1 itself scores
candidates from `get_profile` and `search_places` and does not need menu items.

## 2. Arguments

```json
{ "place": "p001" }
```

```json
{ "place": "confirmed-selection" }
```

| Property | JSON type | Required | Rule |
| --- | --- | --- | --- |
| `place` | string | yes | Either a stable source place ID such as `p001`, or the reserved value `"confirmed-selection"`. |

- A place ID returns that place only. The place must be planning-eligible and
  must appear in this run's confirmed selection.
- `"confirmed-selection"` returns every place in `agent_runs.confirmed_selection`
  for this run, in ascending place ID order. One call covers the whole confirmed
  set, whether that is 1 or 12 places.
- The scope is deliberately explicit. `"confirmed-selection"` is not "everything
  the search returned" and not the catalog; it is the set the user actually
  confirmed, so a menu call can never widen the run's scope beyond what the human
  approved.
- The argument object is closed. `runId`, `placeId`, `placeIds`, `scope`,
  `accountId`, `groupId`, and every other property are rejected with
  `400 invalid-tool-request`. A `scope` property is refused on purpose: the
  scope is the value of `place`, which keeps the call structurally correct.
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
| `places[].items` | array | Nonempty. The complete supplied valid set. |
| `places[].items[].itemId` | string | Stable source item ID such as `p001-m1`. This is the value `compute_cost` accepts. |
| `places[].items[].name` | string | Display name. |
| `places[].items[].kind` | string | One of `ticket`, `food`, `drink`, `service`. |
| `places[].items[].priceVnd` | integer | Nonnegative VND unit price. No fractional amount. |

The result is always wrapped in a `places` array, including for a single-place
call, so one shape serves both the single and the confirmed-selection call.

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

## 5. Confirmed-selection call behavior

For `"confirmed-selection"`:

- The source of truth is `agent_runs.confirmed_selection` for this run. The tool
  never re-reads the search result and never widens to the catalog.
- The selection is returned in ascending place ID order.
- If the user has not confirmed candidates yet, the call returns
  `409 no-confirmed-selection`. An empty selection cannot occur after a valid
  confirmation, because the confirmation requires 1–12 distinct candidate IDs.
- If any selected place is unknown, inactive, unpublished, deleted, or no longer
  planning-eligible, the whole call fails with `422 tool-data-not-found` and
  returns no partial `places` array. Silently dropping a confirmed place would
  let schedule generation continue against a different set than the user
  approved, and the caller needs to know that the approved set is no longer
  plannable.
- The error detail names the failing `placeId` in a safe, non-sensitive form so
  the caller can re-confirm, drop the place, or report it.

## 6. Errors

Shared envelope and transport failures behave as defined in
[`post-mcp-tools.md`](post-mcp-tools.md). Tool-specific conditions:

| Status | Code | Condition |
| ---: | --- | --- |
| `400` | `invalid-tool-request` | `place` is absent or not a string, the value is the empty string, or the argument object contains an unknown property including `scope`. |
| `401` | `unauthenticated` | Missing, malformed, or mismatched `X-MCP-Secret-Key`, or no trusted orchestration context. |
| `404` | `run-not-found` | The run is absent or not owned by the authenticated caller. |
| `409` | `no-confirmed-selection` | `"confirmed-selection"` was requested before the run recorded a confirmation. |
| `409` | `planning-context-changed` | The run's bound membership is no longer valid. |
| `422` | `tool-data-not-found` | A single place ID is unknown, inactive, unpublished, planning-ineligible, or outside this run's confirmed selection; or a selected place is no longer plannable. |
| `429` | `tool-call-limit-reached` | This attempt would exceed the run's 12-call limit. |
| `503` | `tool-data-unavailable` | The menu source cannot be read. |
| `500` | `internal-error` | Unexpected failure. Return only the safe generic detail. |

`409 no-confirmed-selection` is a new stable code introduced by this contract. It
is additive to the shared error table and applies only to `get_menu`.

## 7. Lists and ordering

`places` is sorted by place ID ascending; `items` preserves source order and
source ID order. There is no pagination and no cursor. Empty `items` is never
returned for a place that is present in `places`.

## 8. Accounting and logging

- Every attempted invocation consumes one call from the run's 12-call budget,
  including malformed arguments.
- A single-place log line is
  `{"requestId": "r05", "seq": 4, "tool": "get_menu", "args": {"place": "p001"}}`
  and a confirmed-selection log line is
  `{"requestId": "r05", "seq": 4, "tool": "get_menu", "args": {"place": "confirmed-selection"}}`.
- Log the arguments exactly as the model sent them, before any server-side
  correction.
- The confirmed-selection call is one call regardless of how many places it
  resolves. The server must not charge one call per place.
- `toolCalls` in the run result must equal the number of log lines for the run.

## 9. Retries

The endpoint is a `POST` and each invocation is recorded and counted. Clients
must not retry automatically: a repeated request is a new attempt and consumes
another call. Menu data is read-only, so an explicit retry after a `503` is safe
but must be a deliberate decision that spends budget.

## 10. Versions

Initial version. Additive response properties are compatible.
`"confirmed-selection"` is a reserved value of `place`; adding another reserved
value, renaming `place`, changing its requiredness, making the result non-array,
or changing the scope from the confirmed selection to the search result or
catalog requires a separately reviewed new version.

## 11. Decisions and amendments

### 2026-12-12 — `place` replaces `placeId`

The argument was renamed from `placeId` to `place` because the evaluation tool
log accepts only `place` for `get_menu` and treats any other argument name as a
wrong call. This rename is mandatory on its own: `get_menu` is the most frequent
call in a run, so a wrong argument name there alone can drag tool-call
structure to near zero.

### 2026-12-12 — One bulk call instead of one call per place

The 12-call budget is shared across the whole run. Per-place calls need 10 or
more calls for a full candidate list, which leaves nothing for `get_weather`,
`get_travel_time`, `compute_cost`, `validate_plan`, or a repair round. The
budget arithmetic with the confirmed-selection call:

- Graph 1: 1 `get_profile` + 1 `search_places` = 2 calls.
- Graph 2: 1 `get_menu` + 1 `get_weather` + 1 `get_travel_time` +
  1 `compute_cost` + 1 `validate_plan` = 5 calls, plus 2 per repair round, up to
  2 rounds, so up to 9. Two plus nine is 11 of 12.

### 2026-12-12 — The result is always a `places` array

Wrapping the result in an array was chosen so a single-place call and a
bulk call share one schema. A union of "one place object" and "many place
objects" would force every caller to branch and would make the model-output
schema double-shaped.

### 2026-12-12 — The scope is the confirmed selection, not `"all"`

An earlier draft used the reserved value `"all"` and meant "every place from the
run's most recent search". That was rejected for two reasons. It let a menu read
range over places the user never approved, which contradicts the rule that
nothing outside the confirmed candidate set may reach the schedule. And it made
the tool depend on a stored copy of a search result that the schema had no place
for.

The scope is now `agent_runs.confirmed_selection`, the set the human actually
approved. The candidate pool and the selection are both recorded on
`agent_runs`, so the tool reads durable, human-approved state instead of
reconstructing it.

The reserved value is a string rather than a new `scope` property because any
extra argument costs tool-structure score and a reserved string keeps the call
structurally correct and honest in the log.

### 2026-12-12 — A stale selected place fails the call

An earlier draft omitted pool members that had become ineligible. With a
confirmed selection that is no longer acceptable: dropping a confirmed place
would let schedule generation proceed against a set the user never approved,
and the omission would be invisible to the caller. The whole call now fails with
`422` naming the failing place, so the run can re-confirm, drop it, or report it
explicitly.

### 2026-12-12 — `409 no-confirmed-selection` was added

Requesting the confirmed selection before any confirmation is a sequencing
error, not a data shortage. A distinct `409` lets the orchestrator surface it
immediately instead of returning an empty array that looks like "no menus exist".
