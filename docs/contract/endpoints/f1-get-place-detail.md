# GET /places/{placeId}

Status: draft · Owner: Nhan · Feature: F1

One-operation review contract. [Shared schemas and rules](../shared-schemas.md) are incorporated by reference. Proposed additions and integration gaps are not claims of implemented behavior.

## Request

- Method: `GET`
- Path: `/places/{placeId}`
- Headers: No credentials required. No body; no Content-Type is required.
- Accept: application/json, application/problem+json. Unsupported Accept/406 policy remains open.

| Field/location | Type, presence, default and validation |
| --- | --- |
| `path.placeId` | Required nonempty case-sensitive source ID. Unknown/nonpublic/removed IDs return nondisclosing 404. |

Reject fields/query parameters not listed. Use shared case/multiplicity/value validation; resource IDs never grant authorization.

Public records lacking planning data still return 200 with reasons. Missing photos use null/empty representations, not a failed detail or false eligibility failure.

## Responses

| HTTP | Body | Headers |
| --- | --- | --- |
| 200 | [PlaceDetail](../shared-schemas.md#placedetail) | Cache-Control: no-store; Content-Type: application/json |
| 400 | [Problem](../shared-schemas.md#problem); applicable type/condition below, with field errors, conflict metadata or violations where specified | Content-Type: application/problem+json; Cache-Control: no-store |
| 404 | [Problem](../shared-schemas.md#problem); applicable type/condition below, with field errors, conflict metadata or violations where specified | Content-Type: application/problem+json; Cache-Control: no-store |
| 500 | [Problem](../shared-schemas.md#problem); applicable type/condition below, with field errors, conflict metadata or violations where specified | Content-Type: application/problem+json; Cache-Control: no-store |
| 503 | [Problem](../shared-schemas.md#problem); applicable type/condition below, with field errors, conflict metadata or violations where specified | Content-Type: application/problem+json; Cache-Control: no-store |

A 204 has no body. No unlisted Location, ETag or Retry-After promise is made. Transport/proxy failures before routing are outside this application catalog.

## Errors

Types have prefix `urn:travel-planner:problem:`.

| Condition | Status | Type suffix |
| --- | --- | --- |
| Invalid parsed query key, multiplicity, spelling, value, range or interval; aggregate field errors before catalog access. | 400 | invalid-query |
| Unknown, private, draft, inactive or removed place; disclose no internal state. | 404 | place-not-found |
| Unexpected application failure, including invalid catalog invariants. | 500 | internal-error |
| Catalog storage is temporarily unavailable; do not return a successful empty catalog. | 503 | catalog-unavailable |

Validation prose is not stable text; match type/status/keys. Never expose secrets, raw exceptions or private resource details.

## Lists

One resource, no next page. menuItems use ordinal itemId order. No independent photo/source pagination or promised photo/source ordering.

## Retries

Read-only without Idempotency-Key; later reads may reflect catalog changes.

## Versions

This proposed internal PA2-to-F1 migration changes existing unversioned routes only after explicit review; see [migration notes](../places-api-migration.md). Source string IDs, dataset enums, public-but-ineligible browsing and expanded responses are breaking changes, not retroactive PA2 requirements. Keep the pa2 tag/history unchanged. This exception does not authorize future silent breaks; later retirement needs a real client migration/version/deprecation plan. Optional response additions may be compatible when ignored by old clients.
