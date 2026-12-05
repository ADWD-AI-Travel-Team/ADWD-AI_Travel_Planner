# POST /schedules/{scheduleId}/problem-reports

Status: draft · Owner: Nhan · Feature: F9

One-operation review contract. [Shared schemas and rules](../shared-schemas.md) are incorporated by reference. Proposed additions and integration gaps are not claims of implemented behavior.

## Request

- Method: `POST`
- Path: `/schedules/{scheduleId}/problem-reports`
- Headers: F2 session cookie; caller must be the private draft owner or an authorized member of a saved group schedule. X-CSRF-TOKEN is required; Origin, when present, must match the allowed frontend. Content-Type: application/json.
- Accept: application/json, application/problem+json. Unsupported Accept/406 policy remains open.

| Field/location | Type, presence, default and validation |
| --- | --- |
| `path.scheduleId` | Required nonempty opaque schedule ID; resolve owner/group from trusted storage. |
| `body.revision` | Required current accessible positive draft/saved revision, not an F8 unsaved working copy. Stale 409. |
| `body.dayIndex / body.stopIndex` | Required zero-based nonnegative integers within the stored revision. Invalid index 400. Server derives date/place/times. |
| `body.category` | Required closed/wrong-price/too-far/unsuitable string; unsupported 422. |
| `body.description` | Optional nullable string; omission/trimmed empty becomes null as a review proposal matching optional source description. At most 1000 Unicode scalar values; no controls except line breaks. |
| `body.clientSubmissionId` | Required UUID scoped to reporter/schedule. Do not accept reporterId/groupId/placeId/runId. |

Reject fields/query parameters not listed. Use shared case/multiplicity/value validation; resource IDs never grant authorization.

Visibility scope is fixed private-owner/shared-group at creation; later Save does not expose private reports. Descriptions are escaped on display and excluded from model/log bodies. Snapshot survives later stop reordering. No catalog edit, replanning or moderation status flow. Collector outage does not lose committed report/event linkage.

## Responses

| HTTP | Body | Headers |
| --- | --- | --- |
| 201 | [Report](../shared-schemas.md#report) with one durable report_created event. | Cache-Control: no-store; Content-Type: application/json; Location: /problem-reports/{reportId} |
| 200 | [Report](../shared-schemas.md#report) for an authorized identical submission replay. | Cache-Control: no-store; Content-Type: application/json |
| 400 | [Problem](../shared-schemas.md#problem); applicable type/condition below, with field errors, conflict metadata or violations where specified | Content-Type: application/problem+json; Cache-Control: no-store |
| 401 | [Problem](../shared-schemas.md#problem); applicable type/condition below, with field errors, conflict metadata or violations where specified | Content-Type: application/problem+json; Cache-Control: no-store |
| 403 | [Problem](../shared-schemas.md#problem); applicable type/condition below, with field errors, conflict metadata or violations where specified | Content-Type: application/problem+json; Cache-Control: no-store |
| 404 | [Problem](../shared-schemas.md#problem); applicable type/condition below, with field errors, conflict metadata or violations where specified | Content-Type: application/problem+json; Cache-Control: no-store |
| 409 | [Problem](../shared-schemas.md#problem); applicable type/condition below, with field errors, conflict metadata or violations where specified | Content-Type: application/problem+json; Cache-Control: no-store |
| 413 | [Problem](../shared-schemas.md#problem); applicable type/condition below, with field errors, conflict metadata or violations where specified | Content-Type: application/problem+json; Cache-Control: no-store |
| 415 | [Problem](../shared-schemas.md#problem); applicable type/condition below, with field errors, conflict metadata or violations where specified | Content-Type: application/problem+json; Cache-Control: no-store |
| 422 | [Problem](../shared-schemas.md#problem); applicable type/condition below, with field errors, conflict metadata or violations where specified | Content-Type: application/problem+json; Cache-Control: no-store |
| 429 | [Problem](../shared-schemas.md#problem); applicable type/condition below, with field errors, conflict metadata or violations where specified | Content-Type: application/problem+json; Cache-Control: no-store |
| 500 | [Problem](../shared-schemas.md#problem); applicable type/condition below, with field errors, conflict metadata or violations where specified | Content-Type: application/problem+json; Cache-Control: no-store |
| 503 | [Problem](../shared-schemas.md#problem); applicable type/condition below, with field errors, conflict metadata or violations where specified | Content-Type: application/problem+json; Cache-Control: no-store |

A 204 has no body. No unlisted Location, ETag or Retry-After promise is made. Transport/proxy failures before routing are outside this application catalog.

## Errors

Types have prefix `urn:travel-planner:problem:`.

| Condition | Status | Type suffix |
| --- | --- | --- |
| Malformed input, unsupported/repeated/empty query, invalid type or unknown/duplicate property. | 400 | invalid-request |
| No valid session. | 401 | authentication-required |
| Missing/invalid CSRF token or disallowed Origin; no write. | 403 | csrf-validation-failed |
| Unknown/inaccessible schedule, report, run or planning session. | 404 | resource-not-found |
| Stale revision or submission ID reused with different normalized body. | 409 | report-state-conflict |
| Body exceeds 16 KiB. | 413 | request-too-large |
| JSON body has unsupported Content-Type. | 415 | unsupported-media-type |
| Invalid category/description; field errors. | 422 | validation-failed |
| More than 10 new reports per account/rolling hour; exact replay does not consume another slot. | 429 | rate-limit-exceeded |
| Unexpected application failure; safe fixed generic detail. | 500 | internal-error |
| Application store unavailable; no fabricated success. | 503 | reporting-store-unavailable |

Validation prose is not stable text; match type/status/keys. Never expose secrets, raw exceptions or private resource details.

## Lists

Creates one report; pagination belongs to the separate list operation.

## Retries

Same reporter/schedule/submission/body returns 200 with the same report/event; changed body 409. Reauthorize retries and atomically persist snapshot/report/outbox to prevent concurrent duplicates.

## Versions

After approval, optional response fields with unchanged meaning may be added without prior notice when clients ignore unknown fields. Request requirements/types/ranges, nullability, permissions, error meaning, ordering and retry semantics must not change silently. Breaking changes require contract review before tests/code and a version/migration plan. Before retiring an interface used by clients, announce an actual replacement, deprecation and removal schedule; do not invent dates or emit misleading retirement headers.
