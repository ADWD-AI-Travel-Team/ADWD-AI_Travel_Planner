# GET /places

Status: draft · Owner: Nhan · Feature: F1

One-operation review contract. [Shared schemas and rules](../shared-schemas.md) are incorporated by reference. Proposed additions and integration gaps are not claims of implemented behavior.

## Request

- Method: `GET`
- Path: `/places`
- Headers: No credentials required. No body; no Content-Type is required.
- Accept: application/json, application/problem+json. Unsupported Accept/406 policy remains open.

| Field/location | Type, presence, default and validation |
| --- | --- |
| `query.page` | Optional ASCII-digit integer 1–100000, default 1; checked conversion accepts leading zeros. |
| `query.pageSize` | Optional ASCII-digit integer 1–50, default 10. |
| `query.category` | Optional exact case-sensitive dataset category code, from filter options; absent means no filter. |
| `query.district` | Optional exact source legacy district label, URL-encoded as needed; absent means no filter. |
| `query.priceLevel` | Optional integer 1-4, exact level rather than minimum/maximum; absent means no filter. |
| `query.openFrom / query.openUntil` | Both absent or both present. ISO date-times to minute precision with explicit +07:00 offset, end > start and duration <=24h. Encode plus as %2B. No implicit clock default. |
| `query.planningEligible` | Optional literal true/false. Absent includes both eligible and ineligible public records. |

Reject fields/query parameters not listed. Use shared case/multiplicity/value validation; resource IDs never grant authorization.

Opening covers the entire requested visit using the shared weekly/carry-over rules. Query validation precedes catalog access, so bad input is not obscured by a storage outage.

## Responses

| HTTP | Body | Headers |
| --- | --- | --- |
| 200 | [Page](../shared-schemas.md#page) of [PlaceCard](../shared-schemas.md#placecard), plus required nonempty datasetVersion. | Cache-Control: no-store; Content-Type: application/json |
| 400 | [Problem](../shared-schemas.md#problem); applicable type/condition below, with field errors, conflict metadata or violations where specified | Content-Type: application/problem+json; Cache-Control: no-store |
| 500 | [Problem](../shared-schemas.md#problem); applicable type/condition below, with field errors, conflict metadata or violations where specified | Content-Type: application/problem+json; Cache-Control: no-store |
| 503 | [Problem](../shared-schemas.md#problem); applicable type/condition below, with field errors, conflict metadata or violations where specified | Content-Type: application/problem+json; Cache-Control: no-store |

A 204 has no body. No unlisted Location, ETag or Retry-After promise is made. Transport/proxy failures before routing are outside this application catalog.

## Errors

Types have prefix `urn:travel-planner:problem:`.

| Condition | Status | Type suffix |
| --- | --- | --- |
| Invalid parsed query key, multiplicity, spelling, value, range or interval; aggregate field errors before catalog access. | 400 | invalid-query |
| Unexpected application failure, including invalid catalog invariants. | 500 | internal-error |
| Catalog storage is temporarily unavailable; do not return a successful empty catalog. | 503 | catalog-unavailable |

Validation prose is not stable text; match type/status/keys. Never expose secrets, raw exceptions or private resource details.

## Lists

Public predicate, AND filters including opening/eligibility, count, ordinal source-ID ascending order, then page. Default 10/max 50. Next page: same filters and page+1; stop at totalPages. Empty/beyond-last pages are 200. No multi-request snapshot.

## Retries

Read-only; no Idempotency-Key. Unchanged snapshot/query yields equal values/order, not byte-identical JSON. Catalog changes may shift offset pages.

## Versions

This proposed internal PA2-to-F1 migration changes existing unversioned routes only after explicit review; see [migration notes](../places-api-migration.md). Source string IDs, dataset enums, public-but-ineligible browsing and expanded responses are breaking changes, not retroactive PA2 requirements. Keep the pa2 tag/history unchanged. This exception does not authorize future silent breaks; later retirement needs a real client migration/version/deprecation plan. Optional response additions may be compatible when ignored by old clients.
