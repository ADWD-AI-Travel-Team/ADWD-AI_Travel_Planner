# F1 - Place search and details

Status: draft for continued review | Owner: Nhan - Feature of: AI Travel Planner

This revision carries the reviewed Vietnamese structure and concise acceptance wording into English. It does not claim implementation or completed tests; wire/integration proposals remain identified in Decisions / Open Questions.

## Goal

Let visitors find and inspect public HCMC places by category, district, price level and visit interval while supplying one catalog/eligibility policy to agent, manual planning and final validation.

## Out of scope

Plan creation/Save, model calls, F2 personal data, F3 group management, full-text/radius search, GPS/directions, photo scraping/uploads, automatic PO corrections or live places/routing calls. Prices are planning estimates, not booking/payment guarantees.

## Flow

Happy path:

1. An anonymous visitor opens Places; the frontend loads supported filters and the first page.
2. The visitor selects category, district, price level and a dated visit interval; filter changes reset page to 1.
3. The backend validates input, selects public records and combines filters with AND.
4. It counts matches, sorts source IDs and paginates; the UI shows cards and planning status.
5. The visitor opens a card for description, hours, menu/tickets, photos, coordinates and sources.
6. Planning pickers use eligible records; F4/F7 check again server-side and F6 checks final Save.

## Contract

Endpoint-specific contract drafts are proposed for team review:

- [`GET /places/filters`](../contract/feature-1/get-places-filters.md)
- [`GET /places`](../contract/feature-1/get-places.md)
- [`GET /places/{placeId}`](../contract/feature-1/get-place-detail-placeId.md)

The F1 `GET /places` draft changes the PA#2 contract at the same route. The
PA#2 contract remains the current implementation baseline until the F1
contract set is approved and the implementation/tests are updated. The
public response schema must be reconciled with the approved F1 relational
schema before implementation. Public place/menu IDs remain stable source-data
IDs mapped to internal database keys; database primary keys are not exposed.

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

Public browsing and planning eligibility differ: incomplete public records remain
visible with reasons, never plannable. Planning needs usable weekly hours,
nonnegative admission, required supported fields and at least one valid item;
free entry counts. Flags cannot bypass missing data. Invalid menu prices cannot
be silently discarded to trust a partial menu. Known closed days differ from
missing hours. Missing photos/English names/notes and street precision alone do
not invalidate planning. Use complete visit coverage/carry-over, not closed-gap
bridging; do not double charge tickets. Preserve source bytes and publish imports
atomically, retaining the prior catalog on failure; no invented freshness policy.

The [consolidated database schema](../database/schema.md) describes the shared
F1-F9 design. Its F1 storage boundary is the three tables above; entities for
other features are not F1 data dependencies. The companion feature diagram shows
the same F1 boundary.

These describe storage responsibility/invariants, not proof that the current schema already supports them. Migrations/dependencies require the repository approval process.

## Errors

| Condition | User-visible outcome | System behavior |
| --- | --- | --- |
| Invalid/unknown/repeated/empty query | Field-specific correction | 400, aggregate errors before catalog access; no ignored filter |
| No matches/beyond last page | Empty state with filters retained | 200 empty items and correct totals |
| Unknown/nonpublic detail | Place unavailable | Nondisclosing 404 |
| Incomplete public planning data | Readable detail plus reasons | 200, eligibility false, no planning bypass |
| Storage unavailable/unexpected failure | Safe retry/failure guidance | 503/500, not a fake empty success |
| Photo/map rendering fails | Labeled placeholder or address/coordinates | Keep readable details and business eligibility |
| Rejected import | Previous catalog remains usable | No partial catalog-data replacement |

Detailed request/response contracts and final error mappings are deferred. Existing behavioral requirements in this specification remain in force; do not invent conflicting semantics.

## Acceptance

Each criterion states an observable pass/fail condition. A failure means the feature is not yet accepted, not permission to waive a requirement. These are not claims of executed tests. Example labels/amounts are controlled examples rather than real-world venue verification.

### AC1 - Anonymous public access

An anonymous visitor gets 200 for public list/detail without a login redirect. A private record is absent from the list and direct detail returns 404.

### AC2 - Source fidelity

Importing the current PO export into an empty catalog produces exactly 150 places and 602 correctly linked menu items, preserving source IDs, names, categories, districts, prices and coordinates. PO files remain unchanged.

### AC3 - AND filtering

Given A is a cafe in District 3, B a cafe in District 1 and C a museum in District 3, category=cafe plus the dataset District 3 label returns only A and totalItems=1. Adding a price-level condition retains A only if it matches that exact level.

### AC4 - Closed gaps and boundaries

A place open 08:00-11:30 and 13:00-17:00 is excluded for 11:00-13:30, included for 13:00-14:00 and 16:30-17:00, and excluded for a visit starting at 17:00.

### AC5 - Overnight opening

Saturday 17:00-26:00 with no Sunday period still includes Sunday 01:00-01:30, but excludes 02:00-02:30. A 00:00-24:00 period means a full day, not an empty interval.

### AC6 - Browsable is not plannable

A public place missing hours, admission price or menu retains a 200 detail with planningEligible=false and the corresponding reason. It is absent from both items and totalItems of planningEligible=true; discarding a malformed menu price cannot make it eligible.

### AC7 - One item and no double admission charge

A place meeting all other requirements with one zero-priced entry item remains eligible, without padded items. In shared cost integration, selecting quantity 2 of a 60000 VND ticket already in the menu totals 120000 VND without adding admission again.

### AC8 - No direct-request bypass

Direct F4/F7 selection of a place missing hours cannot create an accepted planning selection. If hours disappear after selection but before Save, F6 rejects with V2 and the schedule remains unshared.

### AC9 - Stable pagination

For exactly three matching IDs A,B,C ascending and pageSize=2, page 1 returns A/B, page 2 C, both totalItems=3/totalPages=2. Page 3 is empty with page=3 and correct totals; unchanged data yields no duplicate IDs across pages.

### AC10 - Honest photo/map fallback

Without photos, thumbnail=null/photos=[] and a labeled placeholder appear without changing eligibility. If map tiles fail, address/coordinates/menu remain readable; street precision is marked approximate and actual photos retain source credit.

### AC11 - Failures do not become success

page=0, an unknown key and page=1&page=1 each return 400 invalid-query, never an unfiltered list. An available empty catalog is 200, unavailable storage 503 and unexpected failure safe 500; a duplicate-ID import leaves the previous accepted catalog data intact.

## Constraints

Use the existing .NET 10/React/TypeScript/EF Core/PostgreSQL layers and checks. Tests use fixed catalog/time/failure fixtures without live model, weather, map or places calls. Keep source bytes/tag pa2 unchanged. API behavior is defined only in the linked contracts; the migration record separates the current PA2 baseline from proposed F1 changes.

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
| Selected | Public browsing versus planning, minimum one valid item, dataset IDs/coordinates and placeholder fallback. |
| Wire proposals | Photo field names and priceLevels object representation require final contract review. |
| Migration | Review the explicit PA2 integer/enums/eligible-only transition and version-policy exception before adopting it; do not alter tagged history. |
| Aligned | F4 get_menu now distinguishes the PO attraction minimum-one exception from the 3-8 supplied items for restaurants/cafes/bars/malls; no universal minimum-three planning rule. |
| Storage | F1 uses `places`, `menu_items` and `place_photos`; no catalog metadata/version table. Licensed photo acquisition, final wire fields and Accept/406 policy remain open. |

Proposals are not completed implementation or automatically approved changes to another feature. Resolve pending items before relying on them in executable contracts.
