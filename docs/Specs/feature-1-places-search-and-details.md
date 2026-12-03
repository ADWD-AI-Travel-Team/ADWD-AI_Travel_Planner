# Places search and details

Status: draft for team review · Owner: team · Feature: F1, AI Travel Planner

## Goal

Let visitors browse the public HCMC catalog, filter places by category,
district, price level and a chosen opening interval, and inspect descriptions,
photos, map coordinates and menu/ticket prices. Supply the same trusted catalog
to F4 tools, F6 validation and F7 manual planning, with eligibility enforced
server-side.

## Scope

### In

- Public list, filter options and place-detail screens; no sign-in required.
- The supplied PO export in `atp-data-export`: dataset string IDs, 12 categories,
  20 legacy district labels, weekly opening periods, menu/ticket prices and
  supplied coordinates. Counts describe this export, not permanent API limits.
- Separate public browsing eligibility from planning eligibility. A public place
  with missing planning data remains viewable with a reason, but is never a
  planning candidate.
- Complete-interval opening checks, including weekday closures, lunch breaks,
  24-hour opening and periods whose closing hour exceeds 24.
- Description, map, price estimate, complete menu/ticket list, source attribution
  and photo support. Missing photos have an honest placeholder.
- Data-version/provenance tracking without modifying the supplied export files.
- A proposed, explicitly breaking PA3 revision of the existing Places API,
  authorized for design by the user; migration steps are specified below.

### Out

- Full-text or distance/radius search, navigation, live GPS and inferred travel
  costs. A map displays supplied coordinates; it does not validate them online.
- Calling Google Places or another places API during search or plan generation.
- Scraping photos, photo uploads, automatic catalog corrections or a new admin
  catalog-management UI.
- Authentication, personal wishlists/check-ins/reviews (F2), group management
  (F3), agent orchestration (F4), Save validation (F6), and manual editing (F7).
- Real-world operational guarantees about the PO data. This is an academic
  planning dataset; prices remain estimates, not quotes or booking offers.

## Flow

1. An anonymous visitor opens Places. The frontend loads supported filter values
   from the current public catalog and fetches the first page.
2. They select category, district, price level and optionally a visit start/end.
   Filters combine with AND; changing a filter resets page to 1.
3. The backend validates every query group, selects public records, applies
   filters, counts matches, sorts by ID and returns a bounded page.
4. Cards display name, category, district, price level, ticket price when known,
   and any planning-unavailable warning. Missing photo uses a labeled placeholder.
5. Opening a card loads detail: description, weekly hours/notes, menu/tickets,
   coordinate-based map and any sourced photos.
6. A planning picker requests only planning-eligible places. F4 tools/F7 backend
   recheck eligibility regardless of what the browser requested or displayed.
7. A place missing required planning data can still be inspected, but shows why
   it cannot be added. No UI or tool flag can override the server predicate.

## Contract

### Source and design provenance

Brief section 4.1 requires description/photos/map/menu and search filters;
PA3 criterion 1 adds weekday/all-opening-period correctness and candidate-data
requirements. `atp-data-export/README.md` records PO decisions: legacy district
names, extended closing hours, at least one menu item for planning, and no
double charging ticket prices. These are source requirements/clarifications.

Public browsing, the request/response names, pagination, endpoints and reason
codes below are team design proposals. They are not attributed to the lecturer.
The user selected public browsing, dataset coordinates, in-place API evolution
if needed, and the browse/planning distinction. No new implementation exists
merely because it is specified here.

### Compatibility and shared conventions

- Proposed routes: `GET /places`, `GET /places/filters`,
  `GET /places/{placeId}`. The literal `filters` route is reserved, not a place ID.
- This PA3 proposal changes the PA2 API's integer IDs, small enums and eligible-
  only list. Do not silently deploy it against the unchanged PA2 contract/tests.
  First approve a contract revision explicitly superseding those behaviors and
  the old route-versioning policy, then update the corresponding tests and code
  in traceable changes. The immutable `pa2` tag is not rewritten. F2/F4/F6 must
  use the same dataset IDs; do not maintain an implicit integer/string mapping.
- JSON is UTF-8 with camelCase fields. Required members are present; optional
  missing dataset values use the documented null/empty representation.
- No session, role, user ID or ownership check applies to public catalog reads.
  Private/draft/unpublished/inactive records are never exposed, even when a
  caller supplies credentials. Catalog reads have no user-visible write effects.
- Errors use RFC 9457 `application/problem+json` with type/title/status/detail/
  instance; the HTTP/body status agree. No secret, raw exception or SQL leaks.
- Use framework query parsing with explicit allowed-key, multiplicity and value
  validation as in the existing parser. Unknown keys, repeated groups (including
  identical values or mixed case), empty values and wrong key spelling fail.
  No trimming or invalid-input fallback. Use exposed parsed spelling for error
  keys; do not implement another URL decoder. Infrastructure rejection before
  routing is not promised as an application Problem Details response.

### `GET /places`

| Query key | Rules | Default |
| --- | --- | --- |
| `page` | ASCII-digit integer, 1–100000, no overflow or clamping; leading zeros accepted. | 1 |
| `pageSize` | ASCII-digit integer, 1–50. | 10 |
| `category` | Exact case-sensitive dataset code, for example `museum` or `cafe`; supported values from `/places/filters`. | No category filter |
| `district` | Exact dataset label, for example `Quận 3`; URL-encode as needed. Do not translate into q1/q3 or modern administrative names. | No district filter |
| `priceLevel` | One integer value 1–4, exact level match; does not mean minimum/maximum price. | No price filter |
| `openFrom`, `openUntil` | Both absent or both present. ISO date-time strings with explicit `+07:00` offset, minute precision, such as `2026-12-05T23:00+07:00`. Until must be later than From and the interval must be at most 24 hours. A raw plus must be URL-encoded. | No opening filter; never silently use the current clock |
| `planningEligible` | Literal `true` or `false`. `true` restricts to planning candidates; `false` restricts to public records failing that predicate. | Both eligible and ineligible public places |

The 24-hour search-interval bound is a proposed F1 query limit, not a change to
F6's schedule-date/time rules. An optional “Open now” UI fills an explicit
interval using the user's current HCMC time; the API never relies on an implicit
server-time default.

Processing order: public visibility predicate, query filters including computed
eligibility/opening filters, totalItems, stable ordinal ascending dataset ID,
then skip/take. Current fixed-width IDs sort `p001` before `p010`. Sorting must
not depend on database locale or input-file order.

Response `200` contains `items`, `page`, `pageSize`, `totalItems`, `totalPages`,
and `datasetVersion`. `items` is non-null and at most pageSize; every item is a
PlaceCard. Totals are nonnegative integer counts after filters; totalPages is
ceiling(totalItems/pageSize), or zero when empty. Beyond-last pages return 200,
empty items and the requested page/size with the correct totals. An empty
catalog is not 404. Each response uses a coherent read; multiple requests are
not a pinned snapshot and catalog changes can shift offset pages.

### PlaceCard and PlaceDetail

| Field | JSON type and rule |
| --- | --- |
| `id` | Required nonempty string; preserve the source `id` such as `p001`. |
| `name` | Required nonempty Vietnamese display name. |
| `nameEn` | String or null; null is legitimate, not a data error. |
| `category`, `categoryLabel` | Required dataset code and its supplied Vietnamese label. |
| `district` | Required dataset legacy district label. |
| `priceLevel` | Integer 1–4 or null if missing from a browsable record. |
| `ticketPriceVnd` | Nonnegative integer or null if unavailable; zero means free admission. |
| `thumbnail` | Photo object or null when no licensed photo is supplied. |
| `planningEligible` | Required computed boolean, never accepted from a caller as authority. |
| `planningIneligibilityReasons` | Required string array, empty iff planningEligible is true; reason codes below. |

`GET /places/{placeId}` returns `200` with a PlaceDetail: all PlaceCard fields
plus the fields below. Missing/nonpublic IDs return a nondisclosing `404`.

| Additional field | JSON type and rule |
| --- | --- |
| `description`, `address` | Required display strings from the accepted catalog. |
| `location` | Object with numeric `lat`, `lon` and `precision` (`poi` or `street`), copied from the dataset. |
| `indoorOutdoor` | `indoor`, `outdoor`, or null if required planning data is unavailable. |
| `typicalDurationMin` | Positive integer or null; advisory, not proof a schedule fits. |
| `openingHours` | Object with mon–sun period arrays in the source's extended-hour form, or null if unavailable/unusable. `[]` for a weekday means known closed, not missing. |
| `openingHoursNote` | String or null; display notes without inventing machine-readable holiday/last-entry exceptions. |
| `menuItems` | Non-null array of objects with required `itemId`, `name`, `kind` and nonnegative integer `priceVnd`. May be empty for an ineligible browsable place. Only items of this place; preserve deterministic ordinal itemId order. |
| `photos` | Non-null array of sourced Photo objects; empty when unavailable. |
| `sources` | Array of dataset source URL/covers objects; present for accepted source records. |
| `datasetVersion` | Required string identifying the accepted import manifest. |

Photo object: required URL, meaningful altText, sourceUrl and license/attribution
text. F1 does not scrape or upload photos. The supplied export has none; maintain
any approved image metadata separately and do not alter the PO files. Use a
clearly generic placeholder and `photos: []` when absent, not a fabricated venue
photo. Photo failure must not block readable details or create false eligibility
failures. A placeholder is a fallback, not evidence that real venue photos are
complete. Brief F1/PA5 still require photos unless a cited PO decision cuts them.

The map uses the given WGS84 coordinates. `street` precision is displayed as an
approximate street-level marker, not rejected or claimed as surveyed accuracy.
If a map tile provider is unavailable, keep address/coordinates and other detail
content readable. No GPS correction, geospatial search or directions is added.

### `GET /places/filters`

Return `200` with `categories` (`value`/`label` pairs), `districts` (dataset label
strings), `priceLevels` (1–4 and explanatory labels), and `datasetVersion`.
Values reflect the currently accepted public catalog, sorted by ordinal value.
Unsupported filter values return 400 rather than an unfiltered list. No query
keys are supported on filters/detail endpoints; unexpected keys return 400.

The source defines levels 1–4 as indicative spend bands. Show those labels, but
filter using the supplied integer; do not derive it from admission price or the
cheapest menu item, or invent boundary rounding rules for stored levels.

### Public visibility and planning eligibility (P4)

The accepted export supplies provenance, not literal verified/published flags.
The importer records its PO source and manifest; application publication/state
metadata is stored separately. Do not claim an automated import independently
verified real-world hours or prices. Untrusted/unaccepted imports are not public.

A public browsable record must have a valid unique ID, display identity and
accepted HCMC catalog provenance, and be active, published, not private/draft.
Missing/unusable planning data alone does not remove an otherwise public record.
Duplicate identities or invalid fundamental browse fields reject the import
atomically rather than guessing which duplicate to display.

Planning requires that public predicate plus usable weekday opening data,
nonnegative ticket price, supported category/district/indoor-outdoor data and at
least one valid linked menu/ticket item with a nonnegative integer price. An
internal explicit ineligible flag can further restrict, never override missing
data. If a linked menu contains malformed price data, do not silently discard
that item and declare the remaining menu trustworthy.
For a browsable record with an unusable linked menu, return `menuItems: []`
with `menu-data-invalid`; do not expose an invalid JSON price or pretend it is
a valid partial menu. An absent/empty menu instead uses `menu-unavailable`.

Reasons are returned once each in this fixed order when applicable:
`opening-hours-unavailable`, `ticket-price-unavailable`, `menu-unavailable`,
`menu-data-invalid`, `planning-fields-unavailable`, `catalog-restricted`.
Only safe public reasons are exposed, not moderation notes or internal errors.
Unknown weekdays/malformed periods mean unusable hours; a complete seven-key
object containing a closed day remains usable. Known closure on the chosen day
affects the opening filter, not the record's overall planningEligible value.

PO permits attractions to have fewer than three menu entries, down to **one**.
Restaurants/cafes/bars/malls in the export have the larger menus described by PO;
do not pad, invent or truncate items. The eligibility floor is one valid item,
not a universal three-item requirement. A free-entry item with price 0 counts.

F4 search/get_menu and F7 selection must use this same predicate without an
override parameter. F6 must still validate final selections at Save even if
the place was eligible earlier. A caller asking to browse ineligible records
does not gain permission to use them in an itinerary.

### Opening intervals

- Interpret schedules in `Asia/Ho_Chi_Minh` (UTC+7). Periods belong to their
  opening weekday. Convert an extended closing hour to elapsed minutes from
  that opening date; never reduce it modulo 24 before determining the date.
- Example: Saturday `17:00–26:00` is Saturday 17:00 through Sunday 02:00.
  Sunday 01:00–01:30 is inside Saturday's period even if Sunday's own array
  is empty. Sunday 02:00–02:30 is not inside that Saturday period.
- `00:00–24:00` means that whole opening date. Do not parse closing 24:00 as
  opening-date 00:00. To test a visit, include carry-over periods from the
  previous date as well as periods starting on the visit dates.
- Use half-open intervals [start,end). A visit may end exactly at closing, but
  cannot start there unless another opening period covers it. The whole visit
  must be covered by the union of opening intervals; gaps are never bridged.
- With `08:00–11:30` and `13:00–17:00`, a visit 11:00–13:30 fails, while
  13:00–14:00 passes. Select the actual weekday of the specified local date.
- Read-only search may cover midnight within its bound. This does not authorize
  overnight stops in F6, whose current request format explicitly forbids them.
  Opening-hours notes are shown as advisory text, not automatically interpreted
  into new holiday rules that the dataset does not encode.

### Prices and retries

Menu includes tickets/services. `ticketPriceVnd` is for display; do not add it a
second time to chosen menu items. F4 compute_cost/F6 calculate money in code.
Prices are estimates. An entry fee of zero does not mean all food/drinks are free.
GET retries have no catalog mutation or publication effect; no Idempotency-Key
is required. Same unchanged dataset/query gives equal values and order, not a
promise of byte-identical JSON or a snapshot across requests.

## Data

### Records used or changed

- Read `places.json` and `menu_items.json`, linking source IDs exactly. Keep the
  matrix available to F4/F6 with indexes resolved by its place_ids array.
- Application-owned catalog metadata: source ID, active/publication state,
  accepted import version and any explicit restriction. No owner identity is
  exposed through F1.
- Separate optional photo metadata keyed by source ID; attribution is required.
- Separate import manifest with source README/date, file SHA256 values and
  import validation outcome. No dataset.json is supplied in the current export;
  do not label a generated manifest as the PO's original manifest.

### Invariants and partial failures

- Preserve the supplied source files byte-for-byte; no local repair of PO data
  merely to satisfy an evaluator. Report suspected source errors through the
  PO process described in its README.
- Import validation/publication is atomic: a rejected import does not partially
  replace the previously accepted catalog. An unavailable catalog store returns
  an error, not a misleading successful empty list.
- No per-record freshness timeout or invented re-verification workflow is added.
- Optional null nameEn/note, missing photos and street-level precision do not
  make an otherwise usable place ineligible.
- All consumers use the same source identity and catalog policy. Changes can
  invalidate later selection; earlier display is not a reservation or guarantee.

## Errors

| Condition | User experience | Backend response |
| --- | --- | --- |
| Unknown/repeated/empty/unsupported filter, invalid interval or integer | Show field-specific validation without silently changing filters. | 400 `urn:travel-planner:problem:invalid-query`, aggregated errors dictionary; no catalog search before query validation. |
| No matches or page beyond end | Empty-state message with retained filters/page metadata. | 200, empty items and correct totals. |
| Unknown, private, draft or removed detail ID | Place unavailable; no private metadata. | 404 `urn:travel-planner:problem:place-not-found`. |
| Public place lacks planning data | Show detail/card and reasons; prevent planning selection. | 200 with planningEligible false; not a transport error. |
| Catalog storage unavailable | Retry message, retain user's filter selections. | 503 `urn:travel-planner:problem:catalog-unavailable`, no fabricated records. |
| Unexpected application failure | Generic safe failure. | 500 `urn:travel-planner:problem:internal-error`. |
| Photo/map rendering fails | Placeholder or address/coordinate fallback. | Does not change successful catalog data or imply new planning eligibility. |

The new 404/503 semantics and expanded query/response schema belong to the
proposed PA3 contract revision; they are not retroactively asserted for PA2.

## Acceptance

### AC1 — Anonymous public browse and detail

Given an accepted public place, an anonymous HTTP caller can list and open its
detail without an authentication redirect, while private/draft/removed records
are absent from lists and return nondisclosing 404 on direct detail requests.

### AC2 — Dataset identity and source fidelity

Given the supplied export, IDs/category/district labels match the source and
all 150 places and 602 linked items import without invented records. Null English
names/notes and all five street-level coordinate cases remain supported.

### AC3 — Individual and combined filters

Category, district and price-level filters work separately and with AND. Use
independently calculated expected IDs for the chosen dataset snapshot. Repeated,
unknown, wrong-case, empty and unsupported parameters return 400 with complete
error keys, correct media type and no unfiltered fallback.

### AC4 — Hours, closure and lunch breaks

With fixed weekday/date fixtures, test closure, exact opening/closing boundaries,
multiple opening periods and a visit spanning a closed gap. Entire-interval
coverage is required; tests are independent of the real current time.

### AC5 — Overnight and full-day hours

Saturday 2026-12-05 17:00–26:00 permits Sunday 2026-12-06 01:00–01:30 even if
Sunday has no own periods. It rejects 02:00–02:30. Test 00:00–24:00 separately,
explicit +07:00 query encoding, and invalid/missing interval endpoints.

### AC6 — Browseable but not plannable

Remove hours, admission price or menu data independently from an otherwise
public fixture. List/detail still return it with null/empty data and a stable
reason; planningEligible=true excludes it from items and totalItems. Inject an
invalid linked item price and prove it does not silently remain eligible.

### AC7 — Menu minimum and prices

A valid one-item attraction and a free-entry item pass eligibility. The supplied
one/two-item attractions are not discarded or padded. Detail returns correct
integer prices; a chosen ticket is not represented as an additional mandatory
fee in integration with compute_cost. No model computes money.

### AC8 — Planning consumers cannot bypass P4

Direct F4/F7 requests selecting an ineligible source ID are refused before
generation/selection is accepted, even if UI filtering was bypassed. Save still
performs F6 checks independently after edits or data changes.

### AC9 — Pagination and repeatability

Shuffled fixture input returns stable source-ID ordering and nonoverlapping
pages under unchanged data. Assert exact IDs, counts, page bounds, empty totals,
beyond-last page and repeated read values, not merely HTTP 200.

### AC10 — Photos, map and attribution

Known photo metadata renders the correct venue photo and credit. Missing/broken
photos show a labeled fallback. Dataset lat/lon are used without online correction;
street precision is marked approximate. Place details remain usable if map tiles
fail. Product credits OSM/OSRM, Wikimedia when used and Open-Meteo for weather;
no Google Places photos/reviews are imported.

### AC11 — Error and import safety

HTTP tests assert every documented problem type, body status/type/instance,
content type and no secret leakage. Simulated storage outage returns 503, while
an actually empty accepted catalog returns 200. A failed import leaves the prior
dataset visible without partially updated identities/prices.

## Constraints

- Follow ASP.NET Core 10, React/TypeScript and the declared EF Core/PostgreSQL
  architecture. This specification does not authorize installing dependencies.
- No model, live weather, map or places API is called by unit/HTTP contract tests.
  Use fixed catalog/time fixtures and controlled external-service failures.
- This specification does not modify PA2 tests, its tagged submission, existing
  F2/F4/F6 specs, or code. Changes are made later in reviewed contract-first work.
- Cross-spec follow-up: F4 get_menu currently says 3–8 entries universally; it
  needs the PO's minimum-one attraction exception. F6's same-day stop rule is
  separate from understanding source periods that close after midnight.
- The supplied export has no photos; licensed venue-photo acquisition remains
  a concrete open delivery item, not a silently removed brief requirement.
- The definitions above are proposed implementation behavior. No feature,
  database import, photo coverage or acceptance test is claimed implemented/run.
