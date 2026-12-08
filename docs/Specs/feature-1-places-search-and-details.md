# F1 - Place search and details

Status: reviewed PA3 target; implementation and tests pending | Owner: Nhan - Feature of: AI Travel Planner

This reviewed draft records the F1 decisions for PA3 implementation planning. It does not claim that the endpoints are implemented or tested. Licensed photo sourcing remains open.

## Goal

Let visitors find and inspect public HCMC places by category, district, price level and availability window while supplying one catalog/eligibility policy to agent, manual planning and final validation.

## Out of scope

Plan creation/Save, model calls, F2 personal data, F3 group management, full-text/radius search, GPS/directions, photo scraping/uploads, automatic PO corrections or live places/routing calls. Prices are planning estimates, not booking/payment guarantees.

## Flow

Happy path:

1. An anonymous visitor opens Places; the frontend loads supported filters and the first page.
2. The visitor selects category, district, price level and an optional dated availability window; filter changes reset page to 1.
3. The backend validates input, selects public records and combines filters with AND.
4. It counts matches, sorts source IDs and paginates; the UI shows cards and planning status.
5. The visitor opens a card for description, hours, menu/tickets, photos, coordinates and sources.
6. Planning pickers use eligible records; F4/F7 check again server-side and F6 checks final Save.

## Contract

The reviewed endpoint contracts define the PA3 target behavior; they do not
claim that implementation or tests are complete:

- [`GET /places/filters`](../contract/feature-1/get-places-filters.md)
- [`GET /places`](../contract/feature-1/get-places.md)
- [`GET /places/{placeId}`](../contract/feature-1/get-place-detail-placeId.md)

F1 is the PA3 target contract and intentionally replaces the PA#2 assignment
behavior at the same routes; a `/v2` route is not planned because PA#2 was not
released as a production API. Preserve the PA#2 tag and submitted snapshot.
The current code remains on its PA#2 behavior until implementation and tests
are updated. Public place/menu IDs remain stable source-data IDs mapped to
internal database keys; database primary keys are not exposed.

## Data

F1 uses exactly three relational tables:

| Table or input | Use and invariants |
| --- | --- |
| `places` | The single PO-supplied `places.json` dataset: source identity, names/category/district, address, coordinates, descriptions, weekly hours, ticket/price level, indoor/outdoor and sources |
| `menu_items` | PO-supplied linked item IDs, kinds and integer VND prices; never invented or padded |
| `place_photos` | Optional photo records with source, license and attribution; photos are not supplied by the PO dataset and are not scraped or uploaded by F1 |
| Travel-time matrix | Separate file input shared with F4/F6, indexed through `place_ids`; not an F1 table |

There is one PO dataset, not multiple catalogs. F1 has no separate
`catalog_metadata`, publication-metadata or import-manifest table, and does not
persist catalog-version history. Place-level publication/planning fields belong
on `places`; optional photo metadata belongs on `place_photos`. The PO source
files remain unchanged.

Public browsing and planning eligibility differ: incomplete public records stay
visible with reasons, but cannot be used for planning. Planning requires usable
weekly hours, a present nonnegative admission/ticket price, a complete valid
linked menu with at least one item, and a known `indoorOutdoor` value. A valid
zero-priced item qualifies. Missing `priceLevel`, `typicalDurationMin`, or
interest tags alone does not invalidate planning; those fields are optional or
advisory. Flags cannot bypass missing required data. Invalid menu prices cannot
be silently discarded to trust a partial menu. Known closed days differ from
missing hours. Missing photos/English names/notes and street precision alone do
not invalidate planning. The F1 time filter treats the requested interval as an
availability window and matches any positive overlap with an opening period;
F6 still requires continuous coverage for each actual scheduled stop. Do not
double charge tickets. Preserve source bytes and publish imports atomically,
retaining the prior catalog on failure; no invented freshness policy.

The [consolidated database schema](../database/schema.md) describes the shared
F1-F9 design. Its F1 storage boundary is the three tables above; entities for
other features are not F1 data dependencies. The companion feature diagram shows
the same F1 boundary.

These describe storage responsibility/invariants, not proof that the current schema already supports them. Migrations/dependencies require the repository approval process.

## Errors

| Condition | User-visible outcome | System behavior |
| --- | --- | --- |
| Invalid/unknown/repeated/empty query | Field-specific correction for known keys; generic query error for unknown keys | 400, aggregate errors before catalog access; no ignored filter |
| No matches/beyond last page | Empty state with filters retained | 200 empty items and correct totals |
| Unknown/nonpublic detail | Place unavailable | Nondisclosing 404, including inactive records |
| Incomplete public planning data | Readable detail plus reasons | 200, eligibility false, no planning bypass |
| Storage unavailable/unexpected failure | Safe retry/failure guidance | 503/500, not a fake empty success |
| Photo/map rendering fails | Labeled placeholder or address/coordinates | Keep readable details and business eligibility |
| Rejected import | Previous catalog remains usable | No partial catalog-data replacement |

Detailed request/response contracts and final error mappings are deferred. Existing behavioral requirements in this specification remain in force; do not invent conflicting semantics.

## Acceptance

Each criterion states an observable pass/fail condition. A failure means the feature is not yet accepted, not permission to waive a requirement. These are not claims of executed tests. Example labels/amounts are controlled examples rather than real-world venue verification.

### AC1 - Anonymous public access

An anonymous visitor gets 200 for public list/detail without a login redirect. A private, draft, unpublished, inactive, or deleted record is absent from the list and direct detail returns 404.

### AC2 - Source fidelity

Importing the current PO export into an empty catalog produces exactly 150 places and 602 correctly linked menu items, preserving source IDs, names, categories, districts, prices and coordinates. PO files remain unchanged.

### AC3 - AND filtering

Given A is a cafe in District 3, B a cafe in District 1 and C a museum in District 3, category=cafe plus the dataset District 3 label returns only A and totalItems=1. Adding a price-level condition retains A only if it matches that exact level.

### AC4 - Availability-window overlap and boundaries

A place open 08:00-11:30 and 13:00-17:00 matches the window 11:00-13:30 because it overlaps both open periods. It does not match 11:30-13:00, where the window touches only closed time. It matches 16:30-18:00, but not 17:00-18:00. Matching a window does not mean the place is open continuously throughout it.

### AC5 - Overnight opening-window overlap

Saturday 17:00-26:00 with no Sunday period overlaps a Sunday 01:00-03:00 search window, but does not overlap a window starting at Sunday 02:00. A 00:00-24:00 period means a full day, not an empty interval. A later itinerary stop must still be fully covered by its opening period at F6 validation.

### AC6 - Browsable is not plannable

A public place missing hours, admission price, menu, or indoor/outdoor classification retains a 200 detail with planningEligible=false and the corresponding reason. It is absent from both items and totalItems of planningEligible=true; `planningEligible=false` is rejected as an invalid query. Discarding a malformed menu price cannot make it eligible. Missing price level, typical duration, or an empty interest-tag list alone does not make it ineligible.

### AC7 - One item and no double admission charge

A place meeting all other requirements with one zero-priced entry item remains eligible, without padded items. In shared cost integration, selecting quantity 2 of a 60000 VND ticket already in the menu totals 120000 VND without adding admission again.

### AC8 - No direct-request bypass

Direct F4/F7 selection of a place missing hours cannot create an accepted planning selection. If hours disappear after selection but before Save, F6 rejects with V2 and the schedule remains unshared.

### AC9 - Stable pagination

For exactly three matching IDs A,B,C ascending and pageSize=2, page 1 returns A/B, page 2 C, both totalItems=3/totalPages=2. Page 3 is empty with page=3 and correct totals; unchanged data yields no duplicate IDs across pages.

### AC10 - Honest photo/map fallback

Without photos, thumbnail=null/photos=[] and a labeled placeholder appear without changing eligibility. If map tiles fail, address/coordinates/menu remain readable; street precision is marked approximate and actual photos retain source credit.

### AC11 - Failures do not become success

page=0, an unknown key and page=1&page=1 each return 400 invalid-query, never an unfiltered list; known invalid keys use canonical error keys and unknown keys use the generic `query` key. A non-JSON Accept request returns 406. An available empty catalog is 200, unavailable storage 503 and unexpected failure safe 500; a duplicate-ID import leaves the previous accepted catalog data intact.

## Constraints

Use the existing .NET 10/React/TypeScript/EF Core/PostgreSQL layers and checks. Tests use fixed catalog/time/failure fixtures without live model, weather, map or places calls. Keep source bytes/tag pa2 unchanged. API behavior is defined only in the linked contracts; the PA2 tag remains the historical assignment baseline while F1 replaces the route behavior for PA3. The current implementation is not changed by this documentation update.

Do not assert compatibility with the current database without checking it. Do not weaken assertions or validator rules for green checks. Behavior changes require contract review before tests/code. No automatic commit, push, PR, protection change, migration execution or deployment is authorized by this documentation revision.

## Dependencies / Integration

| Dependency | Responsibility and boundary |
| --- | --- |
| PO export | One supplied dataset; preserve source identity/labels/hours/prices. No separate catalog manifest or metadata table is used. |
| F4/F7 | One eligibility predicate, enforced beyond UI filtering. |
| F6 | Recheck current data at Save; extended source hours do not change same-date stop format. |

## Decisions / Open Questions

| State | Decision or unresolved item |
| --- | --- |
| Selected | Public browsing versus planning; minimum one valid item; eligibility requires usable hours, nonnegative admission/ticket price, a complete valid menu and known indoor/outdoor classification. Missing price level, typical duration, or interest tags alone does not block planning. |
| Selected | F1 replaces the PA2 assignment behavior on the same routes for PA3; no `/v2` route. Keep the PA2 tag and submitted snapshot unchanged. |
| Selected | Availability filtering uses any positive overlap with an opening period, not continuous coverage. The user-selected window has no product-level maximum; F6 still validates each actual stop for continuous coverage. |
| Selected | Only `planningEligible=true` is a list filter; omitting it includes all public records, and `false` is invalid. |
| Selected | Inactive places are hidden from public lists and filter options; detail returns the same nondisclosing 404 as other nonpublic records. |
| Selected | Known query fields use canonical error keys; unknown/disallowed query parameters are grouped under `query`. |
| Selected | `priceLevels` uses `{value,label}` options; photos remain optional and empty until a licensed source is approved; unacceptable `Accept` values receive 406 Problem Details. |
| Aligned | F4 get_menu now distinguishes the PO attraction minimum-one exception from the 3-8 supplied items for restaurants/cafes/bars/malls; no universal minimum-three planning rule. |
| Storage | F1 uses `places`, `menu_items` and `place_photos`; no catalog metadata/version table. Do not scrape or expose photos until a licensed source is approved. |

These decisions define the reviewed F1 target contract; they are not claims of completed implementation or tests. Keep the contracts and directly dependent feature requirements aligned before implementation.
