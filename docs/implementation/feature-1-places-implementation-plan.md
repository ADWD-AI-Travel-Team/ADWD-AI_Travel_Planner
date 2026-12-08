# Feature 1 — Places Search and Details Implementation Plan

Status: implementation complete; automated checks pass. PostgreSQL import/read
integration and the full catalog-backed browser flow remain unverified.

This plan records the implementation sequence and current completion status.
The reviewed F1 contracts and specification remain the behavioral source of
truth and were not changed during implementation.

## 1. Scope and invariants

Implement the Feature 1 behavior for:

- `GET /places/filters`
- `GET /places`
- `GET /places/{placeId}`
- The anonymous Places search and detail experience in the React frontend.
- Reading the single PO dataset into the existing `places`, `menu_items`, and
  `place_photos` data boundary.

Keep these decisions fixed:

- Implement only the routes and behavior defined by the Feature 1 contracts.
  Do not add uncontracted endpoints or behaviors.
- Public identifiers are exact source IDs such as `p001`; internal UUIDs never
  appear in F1 responses.
- Publicly browsable records may be planning-ineligible. Ineligibility must be
  visible as `planningEligibility` reasons, not silently hidden from normal
  browsing.
- The only list eligibility filter is `planningEligible=true`.
- An availability window matches any positive overlap with a valid weekly
  opening period. It has no product-level maximum duration. It does not
  establish that a specific planned stop is open throughout its duration; stop
  validation is outside this Feature 1 plan.
- Use the PO dataset only. Do not invent or scrape place/menu data. Do not
  create a catalog metadata/version table.
- Until licensed photos are approved, return `thumbnail: null` and
  `photos: []`; never fabricate photo URLs or attribution.
- Do not automatically run migrations, import data into a live database,
  deploy, commit, or push.

## 2. Current baseline observed

| Area | Current repository state | Implementation consequence |
| --- | --- | --- |
| HTTP | The current `GET /places` parser only accepts `page`, `pageSize`, `category`, and `district`; no Feature 1 filters or source-ID detail route were found. | Implement the list, filter-options, and detail behavior defined by the reviewed contracts. |
| Application catalog | `IPlaceCatalog` and `ListPlaces` use a reduced record with integer IDs and a small response DTO. | Evolve the existing catalog port/use case rather than adding a second competing public catalog. Use a typed application read model; do not expose EF entities as HTTP DTOs. |
| Persistence | EF entities/configurations and an initial migration exist for `places`, `menu_items`, and `place_photos`. The EF place entity already has source IDs, hours, prices, visibility, menu-state, and photo relationships. | Reuse the three-table boundary, but verify the actual target database schema before relying on it. A checked-in migration does not prove that a deployed database has been migrated. |
| Catalog data | `atp-data-export/places.json` and `menu_items.json` contain the shared source export. The normal runtime registration uses `EmptyPlaceCatalog`; the optional development fixture is synthetic. No importer was found. | Add a validated, explicit import/read path. Never make synthetic fixture data the production fallback. |
| Frontend | The router currently has sign-in, sign-up, profile, and My Places routes; no public Places search/detail pages or Places API client were found. | Add anonymous public routes and client behavior without requiring a session. |
| Tests | The existing Places HTTP contract tests assert numeric IDs and reduced response fields. The existing test host already replaces the catalog dependency. | Add Feature 1 contract coverage first. Update superseded expectations only to match the approved Feature 1 contract; do not weaken tests. |

Primary references:

- [F1 specification](../Specs/feature-1-places-search-and-details.md)
- [GET /places contract](../contract/feature-1/get-places.md)
- [GET /places/filters contract](../contract/feature-1/get-places-filters.md)
- [GET /places/{placeId} contract](../contract/feature-1/get-place-detail-placeId.md)
- [Database schema](../database/schema.md)

## 3. Delivery sequence

### Phase 0 — Confirm the baseline and data boundary

1. After this plan PR is reviewed, move implementation to a dedicated branch
   such as `feat/f1-places-api`; do not mix this documentation branch with
   implementation changes.
2. Run the existing repository checks before implementation and record any
   pre-existing failure without weakening its test.
3. Compare `AppDbContext`, EF configurations, the initial migration, and the
   deployed database schema against `docs/database/schema.md`. Stop before
   making a schema change if they disagree; request approval for any required
   migration.
4. Confirm the PO source file/version that the team will ship. Preserve the
   source files byte-for-byte.
5. Confirm the source fields and validation rules needed to calculate Feature 1
   planning eligibility. Do not expand this implementation into behavior
   outside Feature 1.

**Gate:** Baseline and data/schema assumptions are documented; no migration or
live import has been run.

### Phase 1 — Write HTTP contract tests first

Add deterministic tests in the existing contract-test project. Exercise the
real ASP.NET Core routes through its test host and replace only catalog/data
dependencies. Do not mock endpoint responses.

Create test cases for:

1. **List and pagination**
   - Anonymous success, stable source-ID ordering, filtered totals, default
     values, empty result, beyond-last-page, and maximum page/page-size.
   - Exact category/district/price filters and AND composition.
   - `planningEligible=true`; omitted eligibility filter; reject
     `planningEligible=false`.
2. **Availability window**
   - Positive partial overlap, closed gaps, exact half-open boundaries,
     multiple periods, overnight `17:00–26:00`, and multi-day windows.
   - A window match does not assert continuous availability for a planned stop.
   - Missing or invalid hours cannot match a supplied time window.
3. **Filter options**
   - Categories/districts come from public browseable catalog records, including
     incomplete planning records.
   - Exclude private, draft, unpublished, inactive, and deleted records.
   - Price levels are exactly 1–4 with the `{value,label}` shape, even if a
     level has no current records.
4. **Detail**
   - Exact source-ID lookup, complete response shape, ordered menu/photos, hours,
     sources, and optional/null fields.
   - Public but planning-incomplete records return 200 with reasons.
   - Unknown, malformed, private, draft, unpublished, inactive, and deleted IDs
     return the same nondisclosing 404.
5. **Eligibility**
   - Missing/invalid hours, negative/missing ticket price, missing/invalid
     indoor/outdoor classification, and missing/empty/invalid menu.
   - Valid zero-priced item and an attraction with one item remain eligible.
   - A malformed menu is not made eligible by silently dropping invalid rows.
   - Missing price level, typical duration, interest tags, or photos alone do
     not block eligibility.
6. **Protocol and failures**
   - Exact query key spelling, duplicate/empty/unknown keys, invalid grammar,
     invalid date-time, repeated query keys, and aggregate 400 errors.
   - Known error keys are canonical; unknown/disallowed keys are grouped under
     `query`, without reflecting client key/value content.
   - `Accept` negotiation returns 406 when JSON is not accepted; validate it
     before query/catalog work as the contract specifies.
   - Every response has the required media type and `Cache-Control: no-store`.
   - Empty available catalog is 200; unavailable catalog is 503; unexpected
     failures are safe 500s. Invalid queries do not read the catalog.

Use the existing test host/fake-catalog pattern. Keep tests offline, with fixed
clock/data/failure fixtures. Add no new test package unless the existing project
cannot support a required case and dependency approval is obtained.

**Gate:** The new/updated Feature 1 tests fail against the current implementation
for the expected missing behavior. Do not change their assertions to make the
old implementation pass.

### Phase 2 — Build one catalog read model and eligibility policy

1. Replace or evolve the reduced `Domain.Places.Place` catalog shape with a
   typed read model sufficient for the F1 contracts: source identity, public
   fields, hours, ticket/price data, indoor/outdoor, complete menu state/items,
   optional photos, interests, and sources.
2. Keep the EF persistence entity and database-specific query details inside
   Infrastructure. Do not return `Domain.Entities.Place`, `JsonElement`, or EF
   navigation collections directly from WebApi.
3. Keep one eligibility policy shared by list and detail. It must enforce the
   reviewed conjunction:
   usable weekly hours, nonnegative ticket/admission price, complete valid
   linked menu with at least one item, known indoor/outdoor classification, and
   no planning restriction.
4. Keep visibility separate from eligibility:
   - Public: published, not private/draft/inactive/deleted, in the HCMC catalog.
   - Planning eligibility: calculated from complete valid data; do not trust a
     boolean flag to bypass missing or invalid required data.
5. Return stable reason codes and complete valid menu data only. Do not pad,
   invent, truncate, or partially accept a malformed menu.
6. Use source string IDs in public DTOs and internal UUIDs only for relational
   joins.

**Gate:** Unit tests cover visibility, eligibility, malformed records, and
reason codes before the API uses the model.

### Phase 3 — Import the PO dataset and implement the read adapter

1. Add an explicit importer or equivalent controlled loading path for
   `places.json` and `menu_items.json`, mapping source IDs to the existing
   internal UUIDs. Do not create a fourth F1 table.
2. Validate the complete input before publishing it:
   - Expected dataset counts: 150 places and 602 menu items.
   - Unique source place/item IDs and valid links.
   - Required strings, categories, districts, coordinates, nonnegative integer
     prices, and source references.
   - Seven opening-hour keys, valid periods/ranges/order, and preserved
     overnight values through `26:00`.
   - Menu completeness/state and correct source identities.
3. Publish the import atomically in one transaction. If validation or writing
   fails, retain the previous accepted catalog. Never leave a partial import.
4. Implement a read-only Infrastructure adapter over the existing EF model.
   Use no-tracking projections and a coherent read for each response; fetch
   related menus/photos without N+1 queries. Distinguish an available empty
   catalog from database/catalog unavailability.
5. Register the real adapter through the existing DI boundary. Keep
   `EmptyPlaceCatalog` as an explicit empty/test mode only and keep the
   synthetic fixture explicitly development-only.
6. Do not automatically run migrations or import data at application startup.
   Any live database migration/import requires the project's normal approval.
7. Leave photos empty until a licensed source is explicitly approved. The
   importer must not scrape photos or create placeholder photo rows.

**Gate:** Import-validation tests prove counts, relationships, and rollback on
invalid input; repository tests prove public queries do not leak internal IDs
or nonpublic records.

### Phase 4 — Implement query parsing and the three API endpoints

Keep HTTP parsing/status mapping in WebApi and filtering/eligibility in
Application/domain code.

#### 4.1 Query parsing and shared response behavior

- Accept only the keys and grammars in the list contract. Check exact spelling,
  multiplicity, empty values, numeric bounds, date-time format, and paired
  `visitStart`/`visitEnd`.
- Do not trim, case-fold, or decode values a second time. Require `%2B` for the
  positive offset in URL date-time values.
- Aggregate errors before catalog access. Use canonical names for recognized
  keys and the single fixed `query` key for unknown/disallowed keys; never echo
  client values.
- Evaluate `Accept` before query validation or catalog access. Return the
  documented 406 Problem Details response when JSON is not acceptable.
- Apply `Cache-Control: no-store` to every success and application error.
- Map catalog-unavailable to 503 and unexpected failures to the fixed safe 500
  detail. Log internal exceptions without returning them. Avoid a new broad
  catch at each endpoint; extend the existing error boundary with explicit
  expected failure mapping.

#### 4.2 `GET /places`

- Implement the list request/response semantics from the Feature 1 contract,
  including stable source-ID responses.
- Apply public visibility, then eligibility metadata, then exact AND filters,
  availability-window overlap, total calculation, ordinal source-ID sorting,
  and pagination in the contract's order.
- Implement weekly-window overlap as a recurring schedule calculation, not by
  expanding every date in an unbounded interval. For a finite window shorter
  than one week, inspect only the relevant weekly periods including overnight
  carry-over; for a window spanning at least one full week, any valid weekly
  opening period yields positive overlap. Preserve half-open boundary behavior.
- Return incomplete but renderable public records without a time filter, with
  accurate planning reasons.

#### 4.3 `GET /places/filters`

- Return distinct category/district values from public browseable records,
  including planning-incomplete records.
- Return the four fixed price levels in ascending order with `{value,label}`.
- Reject any query parameter. Do not expose a catalog-version field or private
  catalog values.

#### 4.4 `GET /places/{placeId}`

- Resolve one current public record by exact source ID.
- Use one coherent catalog view for the place, menu, photos, and sources.
- Return complete valid menu data; return `[]` for missing/invalid menu and
  `null` for missing/unrepresentable opening hours as contracted.
- Return optional photos only when a fully licensed/attributed record exists;
  otherwise return `thumbnail: null` and `photos: []`.
- Return the same nondisclosing 404 for every unavailable/nonpublic ID.
- Reject any query parameter.

**Gate:** Each endpoint's contract tests pass independently. No endpoint reads
the catalog for invalid requests or unsupported `Accept` values.

### Phase 5 — Build the anonymous frontend flow

1. Add public routes for Places search and place detail; do not route anonymous
   visitors to sign-in for these pages.
2. Add typed API functions for filters, list, and detail using the approved
   response schemas. Build query strings with encoded `+07:00` offsets.
3. Implement category, district, price-level, availability-window, and
   planning-eligibility filters with pagination. Reset page when a filter
   changes. Do not make client-side eligibility a security or planning
   authority.
4. Render loading, empty, retryable error, and field/query error states without
   turning a failed request into an empty-success result.
5. Add a detail view for description, coordinates/map context, hours, ticket
   estimate, menu, eligibility reasons, and source links.
6. Show a labeled photo placeholder while no licensed photos exist. Include
   required attribution for any map tiles/provider used; prefer existing
   dependencies and do not add a paid/keyed map SDK without approval.
7. Keep API keys and private data out of frontend configuration and bundles.

**Gate:** Manual verification demonstrates anonymous list → filters → detail
over HTTPS, including no-result, incomplete-place, and unavailable-service
states.

### Phase 6 — Integrate and verify acceptance

Run the repository's documented checks from the repository root:

```bash
bash scripts/check-lint.sh
bash scripts/check-format.sh
bash scripts/check-types.sh
bash scripts/check-tests.sh
```

Also run the documented frontend lint command from `src/WebFrontend`:

```bash
npm run lint
```

Review the diff for: unchanged PO source bytes, no uncontracted routes, no
catalog metadata table, no photo scraping, no test weakening, no automatic
migration/import, and no secret or internal UUID in responses. Use the Feature
1 contracts' acceptance matrices as the final checklist.

## 4. Suggested commit boundaries

Use a tests-first workflow and keep each commit focused on one Feature 1
responsibility. Preserve red test evidence and never loosen a test in the
commit that makes it pass.

1. `test(f1): add places HTTP contract coverage` — Feature 1 contract tests
   only; verify the expected red result against the current implementation.
2. `feat(f1): add validated PO catalog import and read adapter` — data mapping,
   transaction/rollback behavior, DI, and matching tests.
3. `feat(f1): implement place search and availability filtering` — parser,
   eligibility, list route, pagination, and list-contract tests.
4. `feat(f1): implement place filter options` — public category/district
   options, fixed price levels, and endpoint tests.
5. `feat(f1): implement place details` — source-ID lookup, menu/photos/hours,
   visibility rules, and detail endpoint tests.
6. `feat(f1): add anonymous places search and detail UI` — frontend API
   client, routes, loading/error states, filters, and details.
7. Documentation/evidence updates in a focused commit after real results exist.

If implementation reveals a contract ambiguity, stop and resolve it with the
team before changing tests or behavior. Do not silently revise the reviewed
contracts during implementation.

## 5. Completion checklist

- [x] F1 HTTP contract tests were written before implementation.
- [x] All three endpoints match their reviewed contracts, including 400/404/
  406/503/500 behavior, media types, and `no-store`.
- [x] List results preserve public incomplete records and exact eligibility
  reasons; `planningEligible=false` is rejected.
- [x] Availability overlap handles closed gaps, exact boundaries, overnight
  periods, and arbitrarily long valid windows without expanding every date.
- [ ] The validated dataset has been imported into PostgreSQL and the EF read
  adapter/import transaction has been integration-tested.
- [ ] The complete anonymous browse-to-detail flow has been verified against
  an imported catalog.
- [x] No photos are invented or scraped; no catalog metadata/version table or
  uncontracted endpoint is added.
- [x] All documented repository checks pass; remote CI is reported only after
  observing a real run.
- [x] No migration or live data import was run.

The explicit validator accepted the shipped 150-place/602-menu files. The
import command was not run and no database was accessed. The browser smoke
check confirmed the anonymous Places route and its unavailable-service state;
the catalog-backed browse/detail flow still requires a migrated database and
an approved import.

## 6. Out of scope

This plan covers only the three Feature 1 endpoints, the PO catalog read path,
and the anonymous Places search/detail experience. It does not define
itinerary creation or validation, live model calls, travel-time matrix
behavior, weather, photo acquisition, or deployment behavior.
