# Feature 4 MCP tool contract — `search_places`

Status: normative for implementation · Owner: team · Feature of: AI Travel Planner

This file defines exactly one tool, invoked as the `toolName` of
`POST /mcp/tools`. The request envelope, transport authentication, run
authorization, call accounting, and shared problem-details rules live in
[`post-mcp-tools.md`](post-mcp-tools.md) and are not repeated here.

**Scope:** this file is normative for `search_places` and supersedes the
`search_places` subsection of section 3 in `post-mcp-tools.md`. The remaining
six tools keep that document as their contract.

Related: `get_profile`
([`post-mcp-tools-get-profile.md`](post-mcp-tools-get-profile.md)) and
`get_menu` ([`post-mcp-tools-get-menu.md`](post-mcp-tools-get-menu.md)) are the
other two Graph 1 data tools.

## 1. Purpose

Return the planning-eligible Ho Chi Minh City places that match the model's
filters, so Graph 1 can shortlist 8–12 candidates. This is the only way the
agent sees the catalog: there is no whole-catalog read and no direct database
access.

Results are search candidates, not authorization to schedule or Save a place.

## 2. Arguments

Every property is optional. All supplied filters combine with AND. The argument
object is closed; any other property is rejected.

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

| Property | JSON type | Rule |
| --- | --- | --- |
| `type` | string | Exact catalog category code, for example `museum`, `cafe`, `restaurant`, `park_nature`. Must be a currently published category value; otherwise `400`. |
| `district` | string | Exact catalog district label, for example `Quận 3`. Must be a currently published district value; otherwise `400`. |
| `setting` | string | Exactly `"indoor"` or `"outdoor"`. Filters to places with that exact planning classification. Omitting it does not restrict the result to either. Any other value is `400`. |
| `priceLevel` | integer | `1` through `4`. Filters on the catalog price level. Places with an unknown price level are not returned when this filter is present. |
| `date` | string | Local `YYYY-MM-DD` date in `Asia/Ho_Chi_Minh`. A non-existent date such as `2026-02-31` is `400`. |
| `time` | string | Local `HH:mm` in `Asia/Ho_Chi_Minh`, from `00:00` through `23:59`. `24:00` is accepted and means the end of the day. |

`date` and `time` rules:

- `time` without `date` is `400`. A bare time has no weekday and cannot be
  matched against weekly opening hours.
- `date` without `time` uses the run's configured daily start time as `time`.
- `date` plus `time` means "the place is open at that local instant". It is an
  instant match, not a requested interval, and it does not promise that a later
  scheduled stop will stay continuously open. The final stop is revalidated by
  F6 at Save.
- The pair never changes eligibility; it only filters the result.

## 3. Result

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
        "mon": [{ "opensAt": "07:30", "closesAt": "17:30" }],
        "tue": [{ "opensAt": "07:30", "closesAt": "17:30" }],
        "wed": [{ "opensAt": "07:30", "closesAt": "17:30" }],
        "thu": [{ "opensAt": "07:30", "closesAt": "17:30" }],
        "fri": [{ "opensAt": "07:30", "closesAt": "17:30" }],
        "sat": [{ "opensAt": "07:30", "closesAt": "17:30" }],
        "sun": [{ "opensAt": "07:30", "closesAt": "17:30" }]
      },
      "planningEligibility": {
        "eligible": true,
        "reasons": []
      }
    }
  ]
}
```

| Property | JSON type | Rule |
| --- | --- | --- |
| `items` | array | Always present. May be empty. |
| `items[].placeId` | string | Stable source place ID such as `p001`. Never a database UUID. |
| `items[].name` | string | Vietnamese display name. |
| `items[].nameEn` | string or null | English name when the source supplies one. |
| `items[].category` | string | Catalog category code. |
| `items[].categoryLabel` | string | Display label for the category. |
| `items[].district` | string | Catalog district label. |
| `items[].address` | string | Public address. |
| `items[].description` | string | Public description. |
| `items[].interests` | string array | Catalog tags, not member profile interests. |
| `items[].priceLevel` | integer or null | Catalog price level `1`–`4`. |
| `items[].ticketPriceVnd` | integer or null | Display and filtering estimate only. A ticket already present as a menu item is never added on top of it. |
| `items[].indoorOutdoor` | string or null | `"indoor"` or `"outdoor"` when the classification is known. |
| `items[].typicalDurationMin` | integer or null | Usual visit length in minutes. |
| `items[].openingHours` | object or null | The seven lowercase day keys `mon`–`sun`. Each value is an array of `{ "opensAt", "closesAt" }` in `HH:mm`. An empty day array means closed. `closesAt` may exceed `24:00` up to `26:00` for an overnight close, for example `19:00`–`26:00`. |
| `items[].planningEligibility` | object | `{ "eligible": true, "reasons": [] }` for every returned place. |

The result carries place summaries only. It never carries menu items; call
`get_menu` for those.

Result property names keep the F1 catalog vocabulary (`category`,
`indoorOutdoor`) while arguments use `type` and `setting`. The arguments are
scored by the evaluation tool log; the result is internal to this system and is
already fixed by the F1 place contracts.

## 4. Eligibility

A place is returned only when all of these hold:

- It is currently active, published, in Ho Chi Minh City, not deleted, and not
  planning-restricted.
- Its weekly opening hours are known and usable.
- Its ticket price is known and nonnegative.
- It has at least one valid linked menu or ticket item.
- Its indoor/outdoor planning classification is known.

This is exactly the Feature 1 planning-eligibility policy. There is one
definition in the codebase and this tool reuses it; the tool must never carry a
second, slightly different eligibility rule. The evaluation's candidate rule
agrees on hours, ticket price, and menu, and the published dataset classifies all
150 places, so the classification condition excludes nothing today.

Because `indoorOutdoor` is required for eligibility, the `setting` filter narrows
an already-classified set rather than removing unclassified places.

`planningEligibility.eligible` is descriptive. A client must never treat an
earlier `true` as authorization for a later schedule or Save.

## 5. Errors

Shared envelope and transport failures behave as defined in
[`post-mcp-tools.md`](post-mcp-tools.md). Tool-specific conditions:

| Status | Code | Condition |
| ---: | --- | --- |
| `400` | `invalid-tool-request` | Unknown property; wrong type; `priceLevel` outside `1`–`4`; `setting` not `indoor`/`outdoor`; malformed or impossible `date`; malformed `time`; `time` without `date`; `type` or `district` not in the currently published values. |
| `401` | `unauthenticated` | Missing, malformed, or mismatched `X-MCP-Secret-Key`, or no trusted orchestration context. |
| `404` | `run-not-found` | The run is absent or not owned by the authenticated caller. |
| `409` | `planning-context-changed` | The run's bound membership is no longer valid. |
| `429` | `tool-call-limit-reached` | This attempt would exceed the run's 12-call limit. |
| `503` | `tool-data-unavailable` | The catalog cannot be read. |
| `500` | `internal-error` | Unexpected failure. Return only the safe generic detail. |

An available search with no matches is `200` with an empty `items` array, not
`404`. A `type` or `district` value that is not published is `400` so the model
receives repairable feedback instead of a silent empty result.

## 6. Lists and ordering

- `items` is sorted by place ID ascending. The order is stable for the same
  filters.
- At most 50 places are returned per call.
- There is no cursor, no page size, and no `nextCursor`. Pagination was removed
  deliberately; see section 10.
- Empty `items` is valid and means no eligible place matched.

## 7. Accounting and logging

- Every attempted invocation consumes one call from the run's 12-call budget,
  including malformed arguments.
- A normal Graph 1 log line is
  `{"requestId": "r05", "seq": 2, "tool": "search_places", "args": {"setting": "indoor"}}`
  with only the filters the model actually chose; absent filters are absent from
  the logged arguments.
- Log the arguments exactly as the model sent them, before any server-side
  correction.
- `toolCalls` in the run result must equal the number of log lines for the run.

## 8. Retries

The endpoint is a `POST` and each invocation is recorded and counted. Clients
must not retry automatically: a repeated request is a new attempt and consumes
another call. Search is read-only, so an explicit retry after a `503` is safe
but must be a deliberate decision that spends budget.

## 9. Versions

Initial version. Additive response properties are compatible. Adding an optional
request property is compatible only when existing requests stay valid, and every
new argument name must also stay inside the evaluation's tool structure or it
will cost structure score. Renaming or removing an argument, changing its type
or requiredness, or changing ordering semantics requires a separately reviewed
new version.

## 10. Decisions and amendments

### 2026-12-12 — Argument names follow the evaluation vocabulary

`category` was renamed to `type` and `indoorOutdoor` was renamed to `setting`,
because the evaluation tool log accepts only `type`, `district`, `setting`,
`date`, `time`, and `priceLevel` for `search_places` and counts every extra
argument as a wrong call. Results kept `category` and `indoorOutdoor` to stay
identical to the F1 place contracts.

### 2026-12-12 — `openDuring` was replaced by `date` and `time`

The ISO half-open window `openDuring: {start, end}` was removed. The evaluation's
structure has no such argument, and an interval match is not what Graph 1 needs
when shortlisting. `date` plus `time` asks "is this place open at that instant",
which the model can produce from the trip request and which the server resolves
against the same weekly hours the validator uses.

### 2026-12-12 — Pagination was removed

`pageSize`, `cursor`, and `nextCursor` were removed. Any argument the evaluation
does not list lowers tool-structure score, and Graph 1 needs at most a few dozen
results to produce 8–12 candidates. The tool returns up to 50 eligible matches
sorted by place ID, which covers the whole published catalog for any realistic
filter.

### 2026-12-12 — Eligibility matches the evaluation's candidate rule

The previous draft required a known indoor/outdoor classification for
eligibility. The evaluation treats a place as a candidate when it has usable
hours and at least one menu item. Requiring more would hide places the
evaluation still considers candidates and could push a run below 8 candidates.
`setting` is therefore a filter only, not an eligibility gate.

**Superseded by the 2026-12-12 correction below.** This entry is kept as history
and no longer describes the tool.

### 2026-12-12 — Correction: eligibility requires a known ticket price and one shared policy

The entry above was wrong on two counts, and this correction replaces it.

First, the evaluation's candidate rule has three conditions, not two. In
`eval.mjs`, a place is marked not-a-candidate when `openHours` is unknown, when
`ticketPrice === null`, or when its menu is empty. The earlier draft dropped the
ticket-price condition, which would have let the tool offer places the evaluation
refuses as scheduled stops.

Second, the Feature 1 places endpoint already implements the reviewed policy:
usable hours, a nonnegative ticket price, a complete valid menu with at least one
item, a known indoor/outdoor classification, and no planning restriction.
Keeping a slightly different rule in this tool would give the project two
answers to "which places may be planned", which is worse than the extra
condition it adds.

The decision is therefore to reuse the Feature 1 policy unchanged, including its
indoor/outdoor requirement, and to extract it into one shared type rather than
duplicating it. The `setting` filter still applies on top of that set. On the
published dataset all 150 places are classified, so the requirement removes
nothing in practice.

### 2026-12-12 — Unpublished filter values return `400`

A model typo such as `district: "Quan 3"` returns `400` with repairable feedback
rather than an empty `200`, because an empty result would silently consume a
call and look like "no places match".
