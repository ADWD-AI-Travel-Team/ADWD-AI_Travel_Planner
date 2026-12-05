# GET /problem-reports/{reportId}

Status: draft · Owner: Nhan · Feature: F9

One-operation review contract. [Shared schemas and rules](../shared-schemas.md) are incorporated by reference. Proposed additions and integration gaps are not claims of implemented behavior.

## Request

- Method: `GET`
- Path: `/problem-reports/{reportId}`
- Headers: F2 session cookie; caller must be the report owner, authorized current member for a shared report, or operations.read. No body; no Content-Type is required.
- Accept: application/json, application/problem+json. Unsupported Accept/406 policy remains open.

| Field/location | Type, presence, default and validation |
| --- | --- |
| `path.reportId` | Required opaque string; check current resource access. Operator permission is separately provisioned, not automatic creator privilege. |

Reject fields/query parameters not listed. Use shared case/multiplicity/value validation; resource IDs never grant authorization.

Shared members receive no hidden run IDs/private prompts or unauthorized diagnostic links. Private nonowner reads are nondisclosing 404. Operators have read access only, not report/catalog write permission.

## Responses

| HTTP | Body | Headers |
| --- | --- | --- |
| 200 | [Report](../shared-schemas.md#report) | Cache-Control: no-store; Content-Type: application/json |
| 400 | [Problem](../shared-schemas.md#problem); applicable type/condition below, with field errors, conflict metadata or violations where specified | Content-Type: application/problem+json; Cache-Control: no-store |
| 401 | [Problem](../shared-schemas.md#problem); applicable type/condition below, with field errors, conflict metadata or violations where specified | Content-Type: application/problem+json; Cache-Control: no-store |
| 404 | [Problem](../shared-schemas.md#problem); applicable type/condition below, with field errors, conflict metadata or violations where specified | Content-Type: application/problem+json; Cache-Control: no-store |
| 500 | [Problem](../shared-schemas.md#problem); applicable type/condition below, with field errors, conflict metadata or violations where specified | Content-Type: application/problem+json; Cache-Control: no-store |
| 503 | [Problem](../shared-schemas.md#problem); applicable type/condition below, with field errors, conflict metadata or violations where specified | Content-Type: application/problem+json; Cache-Control: no-store |

A 204 has no body. No unlisted Location, ETag or Retry-After promise is made. Transport/proxy failures before routing are outside this application catalog.

## Errors

Types have prefix `urn:travel-planner:problem:`.

| Condition | Status | Type suffix |
| --- | --- | --- |
| Malformed input, unsupported/repeated/empty query, invalid type or unknown/duplicate property. | 400 | invalid-request |
| No valid session. | 401 | authentication-required |
| Unknown/inaccessible schedule, report, run or planning session. | 404 | resource-not-found |
| Unexpected application failure; safe fixed generic detail. | 500 | internal-error |
| Application store unavailable; no fabricated success. | 503 | reporting-store-unavailable |

Validation prose is not stable text; match type/status/keys. Never expose secrets, raw exceptions or private resource details.

## Lists

One report; no next page. The stored snapshot is historical, not the latest content at that index.

## Retries

Read-only. Access can change between requests; reading never broadens scope.

## Versions

After approval, optional response fields with unchanged meaning may be added without prior notice when clients ignore unknown fields. Request requirements/types/ranges, nullability, permissions, error meaning, ordering and retry semantics must not change silently. Breaking changes require contract review before tests/code and a version/migration plan. Before retiring an interface used by clients, announce an actual replacement, deprecation and removal schedule; do not invent dates or emit misleading retirement headers.
