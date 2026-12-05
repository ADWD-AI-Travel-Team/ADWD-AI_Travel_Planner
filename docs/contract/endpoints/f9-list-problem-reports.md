# GET /schedules/{scheduleId}/problem-reports

Status: draft · Owner: Nhan · Feature: F9

One-operation review contract. [Shared schemas and rules](../shared-schemas.md) are incorporated by reference. Proposed additions and integration gaps are not claims of implemented behavior.

## Request

- Method: `GET`
- Path: `/schedules/{scheduleId}/problem-reports`
- Headers: F2 session cookie; caller must be a caller with current schedule/report visibility. No body; no Content-Type is required.
- Accept: application/json, application/problem+json. Unsupported Accept/406 policy remains open.

| Field/location | Type, presence, default and validation |
| --- | --- |
| `path.scheduleId` | Required nonempty opaque schedule ID; resolve owner/group from trusted storage. |
| `query.page` | Optional ASCII-digit integer 1–100000, default 1; checked conversion accepts leading zeros. |
| `query.pageSize` | Optional ASCII-digit integer 1–50, default 10. |

Reject fields/query parameters not listed. Use shared case/multiplicity/value validation; resource IDs never grant authorization.

## Responses

| HTTP | Body | Headers |
| --- | --- | --- |
| 200 | [Page](../shared-schemas.md#page) of [Report](../shared-schemas.md#report) | Cache-Control: no-store; Content-Type: application/json |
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

Authorization/filter before count; createdAt descending then ordinal reportId ascending. Default 10/max 50. Next page+1 until totalPages; empty/beyond-last 200. Private reports stay outside unauthorized items/counts after Save. No pinned snapshot.

## Retries

Read-only; new reports may shift pages, but reads create no reports or tool calls.

## Versions

After approval, optional response fields with unchanged meaning may be added without prior notice when clients ignore unknown fields. Request requirements/types/ranges, nullability, permissions, error meaning, ordering and retry semantics must not change silently. Breaking changes require contract review before tests/code and a version/migration plan. Before retiring an interface used by clients, announce an actual replacement, deprecation and removal schedule; do not invent dates or emit misleading retirement headers.
