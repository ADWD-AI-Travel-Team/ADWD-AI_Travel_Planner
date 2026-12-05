# Shared schemas and rules

Status: draft · Owner: Nhan · Feature of: AI Travel Planner

These resource definitions are incorporated by the individual operation contracts.
This is not a second contract for any endpoint. Draft wire additions remain
proposals, as identified below. Nothing here claims implemented behavior.

## HTTP

- JSON is UTF-8 with case-sensitive camelCase properties. Required fields are
  present and non-null unless explicitly nullable. Integers are JSON numbers
  without a fractional part. Opaque nonempty string IDs identify resources,
  not permissions. Clients ignore unknown response fields.
- JSON mutation bodies require `Content-Type: application/json`; otherwise 415.
  Bodyless requests do not require Content-Type. Clients may request
  `application/json, application/problem+json`. Unsupported Accept/406 behavior
  is still an open decision; no additional response is promised.
- Malformed JSON, duplicate/unknown/wrong-case properties and wrong types return
  400. External input is validated server-side; client identity, prices or totals
  do not override trusted state. Business-validation failures may be 422 where
  the operation defines them.
- Protected routes use F2 cookie sessions. Mutations require `X-CSRF-TOKEN` and
  reject a disallowed Origin when present. Identity comes from the server session.
  No new bearer-token scheme is introduced. Public catalog reads have no 401/403.
- JSON successes use `application/json`; errors use `application/problem+json`.
  Application responses use `Cache-Control: no-store`. A 204 has no body and
  requires no Content-Type. Location is supplied only where specified.
  Optional `charset=utf-8` is allowed; tests compare parsed media types.
- Transport/proxy rejection before routing and unrelated routes/methods are
  outside these application-error catalogs. GET does not create business records.

## Problem

Project conventions require `type` (URI string), `title` (safe nonempty string),
`status` (integer matching HTTP), `detail` (safe nonempty string) and `instance`
(request path without query secrets). RFC 9457 does not mandate all these members
in every situation. Types use the prefix `urn:travel-planner:problem:`.

Field-validation errors carry `errors`, mapping field names to nonempty string
arrays. Revision conflicts include `currentRevision` when known; lifecycle
conflicts include a stable `code`. Schedule validation uses `violations` instead.
Clients use type/status/keys/codes, not exact validation prose. No exception,
stack trace, SQL, token or another person's private data is returned.

The 500 detail is exactly `An unexpected error occurred. Please try again later.`
The 400 detail is safe/nonempty but not fixed text. Titles for newly proposed
problem types still need final wording review; type/status semantics are specified
in the operation drafts.

## Page

| Field | Type and rule |
| --- | --- |
| items | Non-null array of the operation's item schema, at most pageSize |
| page | Applied positive integer page |
| pageSize | Applied positive integer size |
| totalItems | Nonnegative integer after filtering/authorization |
| totalPages | ceil(totalItems/pageSize), or 0 when empty |

Unless overridden, `page` defaults to 1, range 1–100000, and `pageSize` to 10,
range 1–50. Checked ASCII-digit conversion accepts leading zeros. Unknown,
repeated, mixed-case duplicate, incorrectly spelled, empty, signed, fractional,
out-of-range or unsupported query values return 400. Do not trim, clamp, ignore
bad filters or replace empty values with defaults. Use framework query parsing,
not a custom raw-query decoder; no reserved `$query` error key is introduced.

Beyond-last pages return 200 with empty items and the requested page/size plus
correct totals. One response uses a coherent read; there is no multi-request
snapshot token. Non-list routes accept no query unless explicitly stated.

## PlaceCard

| Field | Type and rule |
| --- | --- |
| id | Required nonempty source string ID |
| name | Required nonempty Vietnamese display string |
| nameEn | String or null |
| category/categoryLabel/district | Required source code/label/legacy district strings |
| priceLevel | Integer 1–4 or null for incomplete browsable data |
| ticketPriceVnd | Nonnegative integer or null; 0 means free entry |
| thumbnail | Photo or null |
| planningEligible | Required backend-computed boolean |
| planningIneligibilityReasons | Required string array, empty iff eligible; fixed order below |

## PlaceDetail

Includes every PlaceCard member and the following fields:

| Field | Type and rule |
| --- | --- |
| description/address | Required catalog display strings |
| location | Required object: numeric WGS84 lat/lon, precision poi or street |
| indoorOutdoor | indoor, outdoor, or null |
| typicalDurationMin | Positive integer or null; advisory |
| openingHours | Seven-key mon–sun period-array object or null if unusable/missing |
| openingHoursNote | String or null; advisory rather than inferred holiday rules |
| menuItems | Non-null array: itemId/name strings, kind ticket/food/drink/service, priceVnd nonnegative integer; ordinal itemId order, correct place association |
| photos | Non-null Photo array, empty if unavailable |
| sources | Array of objects with url string and covers string array |
| datasetVersion | Required nonempty accepted-import manifest identifier |

An opening period is a pair of source extended-hour strings, not a conventional
clock that truncates 26:00. A weekday `[]` means known closed. An invalid menu
is represented as `[]` and `menu-data-invalid`, never invalid JSON prices.

## Photo

Proposed wire fields: `url`, `altText`, `sourceUrl`, `license`, `attribution`, all
nonempty strings. URLs are HTTP(S), without embedded credentials. These exact
names are a proposal completing the earlier semantic photo requirements, not a
claim of prior implementation. Missing photos mean thumbnail null/photos empty;
generic placeholders are not fabricated venue photos or completed photo coverage.

## FilterOptions

`categories`: array of nonempty string `value`/`label` objects; `districts`:
source-label string array; `datasetVersion`: nonempty string. Proposed
`priceLevels` representation: objects with integer `value` 1–4 and nonempty
string `label`. This object shape still requires final review. Values reflect
the accepted public catalog. Category/district values sort ordinally; numeric
price levels sort ascending. Preserve supplied bands rather than infer levels
from admission or the cheapest item.

## GroupDetail

| Field | Type and rule |
| --- | --- |
| id/name | Nonempty strings |
| creatorMemberId | Opaque creator account/member string |
| revision | Positive integer membership/budget revision |
| totalBudgetVnd | Integer 0–1000000000 |
| members | All current members, ordinal memberId order |
| members[].memberId/displayName | Required strings; identifier is not an email or authorization token |
| members[].role | creator or member; exactly one creator |
| members[].capVnd | Integer 0–1000000000 or null if unset |
| members[].joinedAt | UTC RFC 3339 string |
| budgetReady | Boolean: total and every current cap are configured |
| missingCapMemberIds | Ordinal string array, empty when ready |
| lowestMemberCapVnd | Minimum configured cap when ready, otherwise null |

No email, invitation token, interests or private draft is included. Zero is
configured and differs from null. Legacy missing totals must fail closed in
planning, not be inferred from caps.

## GroupCard

Required fields: `id`, `name` (nonempty strings), `role` (creator/member),
`memberCount` (integer >=1), `totalBudgetVnd` (integer 0–1000000000),
`budgetReady` (boolean). No full membership list is embedded.

## ActiveGroup

Required `groupId`: opaque string or null. This session selection does not grant
membership and cannot retarget a previously created run/draft.

## ScheduleDays

Complete Save input is an array of 1–7 unique local-date objects. Each has `date`
in YYYY-MM-DD and `stops` with 1–12 items. A stop has nonempty `placeId`, local
HH:mm `startTime`/`endTime` on that date with end > start, and nonempty `items`.
Each allocation has `memberId`, `itemId` strings and integer `quantity` 1–99.
No prices, costs or budgets are accepted inside days. F6 also applies V1–V5.

Manual private drafts may have empty stop/item arrays and null times. This is
not a relaxation of the complete Save schema. The manual draft includes every
configured date exactly once, in context order; duplicate (itemId, memberId)
allocations within a stop are rejected rather than silently combined.

## DraftEnvelope

Required common fields: `scheduleId` string, positive integer `revision`,
`status: draft`, `days`, nullable `costSummary`, `validation`
(not_checked/valid/invalid), `violations` array and nullable `warning`.
Violation entries have rule/code/path/message. Limit warning objects use
severity red, code and safe message from F4.

Proposed origin discriminator `creationMode`: agent/manual. Agent envelopes
include non-null `runId` and confirmed `selectedPlaceIds`,
`originalPinnedPlaceIds`, `removedPinnedPlaceIds` string arrays. Removed pins
are the distinct original pins absent after explicit owner acknowledgment.
Manual envelopes have null runId and empty candidate/pin arrays, and include
dates/dailyWindow/startingPlaceId/budgetMode, `completeness` complete/incomplete
and `blockers` code/path/message array. Context returned for display is not editable
authority. Final blocker/warning schemas and F4 identity handoff require review.

CostSummary: memberCosts array of memberId/totalVnd, integer groupTotalVnd, UTC
calculatedAt; include all members, even zero totals. Amounts are nonnegative
integers from backend prices. Proposed `isPartial` boolean labels manual
incomplete estimates. Unknown selected prices make the summary null, not 0.
Preview validity never substitutes for final Save validation.

## SavedSchedule

Required scheduleId string, status saved, positive revision, UTC savedAt,
memberCosts array (memberId string/totalVnd nonnegative integer) and nonnegative
integer groupTotalVnd. Exact retries return the existing identity. Do not expose
private run context through group-visible responses.

## Report

Required reportId/scheduleId strings, positive revision, nonnegative dayIndex/
stopIndex, category closed/wrong-price/too-far/unsuitable, nullable description,
UTC createdAt, and stopSnapshot (date/placeId/startTime/endTime). Snapshot times
may be null for incomplete private work. Proposed nullable `diagnosticsUrl` is
returned only when authorized and is not a bearer credential. Internal scope is
private-owner/shared-group and is not client-selectable; private reports do not
automatically become shared after Save.

## EventPage

`items`: event array; `nextAfterSequence`: nonnegative integer;
`hasMore`: boolean. Events have eventId, positive sequence increasing per session,
UTC occurredAt, level/service/eventName strings, planningSessionId, and nullable
runId/scheduleId/reportId/traceId/spanId as available. Sanitized `payload` varies
by eventName. The event-specific payload catalog is still an open schema task;
this draft is not claimed fully machine-consumable in that area. Never permit
arbitrary raw request bodies, secrets or prompts as payload.

## PlanningSession

Response: nonempty planningSessionId and UTC openedAt. Creation input has mode
agent/manual, nullable known comparison requestKey, and UUID clientSubmissionId.
The server binds owner/mode/context, one initial agent run or manual draft, and
server start time. A client cannot set elapsed duration or another owner's context.

## Business rules

### Places

Public records need accepted HCMC provenance, unique valid identity and active,
published, nonprivate/nondraft state. Planning additionally requires usable
weekly hours, nonnegative admission, supported category/district/indoor-outdoor
data and at least one valid linked menu/ticket. A restriction may narrow, never
override, these requirements. A malformed item cannot simply be discarded to
declare the remaining menu trustworthy.

Reason order: opening-hours-unavailable, ticket-price-unavailable,
menu-unavailable, menu-data-invalid, planning-fields-unavailable,
catalog-restricted. Known closure is not missing data. Missing photos, English
names/notes and street precision alone do not remove eligibility.

Hours use Asia/Ho_Chi_Minh. A Saturday 17:00–26:00 period covers Sunday until
02:00, including when Sunday's own periods are empty. Include previous-day
carry-over. 00:00–24:00 is a full day. Use half-open intervals and complete visit
coverage; never bridge a closed gap. Advisory notes do not invent holiday rules.
Source extended hours do not authorize F6 overnight stops.

Preserve PO files byte-for-byte; import/publication is atomic and a rejected
import leaves the prior version intact. No invented freshness/reverification
policy. Photos/manifest/publication metadata are stored separately. An import
does not independently verify real-world venue facts. Ticket prices already
present in selected menu items are not added again.

### Groups and private drafts

Creator manages total/invitations; each member alone changes their cap. Null is
unset, 0 configured. Every member must fit their own cap and the lowest current
cap; the sum must fit the total for the whole schedule. The total is not inferred
from caps and does not represent a daily wallet.

Budget changes and joins increment group revision once; invitation/active-group
changes do not. Current-value writes are no-ops; stale writes conflict atomically.
Budget changes do not rewrite saved schedules or publish private drafts. Save
uses current trusted data.

Never-saved drafts are owner-only, including against a group leader. Agent
confirmation precedes generation; selected IDs are a distinct 1–12 subset of
the proposal, pins a subset of selection. Generated drafts honor pins/removals.
Only the owner can explicitly acknowledge manual removal of original pins.
Manual origin has no fabricated agent confirmation, but retains review and F6.
Limit warnings never bypass Save validation or publish a draft.

### Manual editing and Save

Drag/drop changes array order/date placement, preserving times/items. Complete
Save needs chronological nonoverlapping same-date stops within the configured
window and sufficient travel. Context/order guards outside V1–V5 require explicit
F6 reconciliation. Starting-place departure-leg validation is not yet defined
by F6's consecutive-stop rule; do not claim it is already checked.

Private updates do not publish. First valid Save returns 201 after atomic commit;
exact saved revision/body retries return 200 with the same identity. Stale
requests conflict. F8 edits committed during Save validation make that Save
conflict rather than publish an old snapshot. Later collaboration follows F8.

### Reporting and measurement

Capture the accessible stop revision and snapshot. Shared reports do not grant
raw diagnostic access. Raw histories require owner access with any required
current membership, or separately provisioned operations.read; creator/admin
status alone does not imply that permission. Reports do not fix catalog data,
replan, create model calls or prove a real-world claim.

[Observability rules](observability-rules.md) define trace/metric/SLO semantics.
Request-open-to-first-Save wall time uses backend receipt/commit timestamps and
includes waiting/failures; active run time is separate. Edit counts represent
normalized persisted changes, not keystrokes/replays. Resume does not reset the
start; no Save means incomplete, not zero duration. Collector failure must not
lose committed reports/events or falsely mark missing telemetry healthy.
