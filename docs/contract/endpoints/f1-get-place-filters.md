# GET /places/filters

Status: draft · Owner: Nhan · Feature: F1

One-operation review contract. [Shared schemas and rules](../shared-schemas.md) are incorporated by reference. Proposed additions and integration gaps are not claims of implemented behavior.

## Request

- Method: `GET`
- Path: `/places/filters`
- Headers: No credentials required. No body; no Content-Type is required.
- Accept: application/json, application/problem+json. Unsupported Accept/406 policy remains open.

No path parameters, query or body.

Reject fields/query parameters not listed. Use shared case/multiplicity/value validation; resource IDs never grant authorization.

Literal filters is reserved rather than a place ID. No body/query.

## Responses

| HTTP | Body | Headers |
| --- | --- | --- |
| 200 | [FilterOptions](../shared-schemas.md#filteroptions) | Cache-Control: no-store; Content-Type: application/json |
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

No pagination. Categories/districts use ordinal value order; numeric price levels ascend. Values reflect the accepted public catalog. Exact price-level label object shape is a review proposal.

## Retries

Read-only, no mutation; catalog version changes may change choices.

## Versions

This proposed internal PA2-to-F1 migration changes existing unversioned routes only after explicit review; see [migration notes](../places-api-migration.md). Source string IDs, dataset enums, public-but-ineligible browsing and expanded responses are breaking changes, not retroactive PA2 requirements. Keep the pa2 tag/history unchanged. This exception does not authorize future silent breaks; later retirement needs a real client migration/version/deprecation plan. Optional response additions may be compatible when ignored by old clients.
