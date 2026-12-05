# POST /schedules/{scheduleId}/save

Status: draft · Owner: Nhan · Feature: F6 reused by F5/F7/F8

One-operation review contract. [Shared schemas and rules](../shared-schemas.md) are incorporated by reference. Proposed additions and integration gaps are not claims of implemented behavior.

## Request

- Method: `POST`
- Path: `/schedules/{scheduleId}/save`
- Headers: F2 session cookie; caller must be the schedule owner with required current group membership. X-CSRF-TOKEN is required; Origin, when present, must match the allowed frontend. Content-Type: application/json.
- Accept: application/json, application/problem+json. Unsupported Accept/406 policy remains open.

| Field/location | Type, presence, default and validation |
| --- | --- |
| `path.scheduleId` | Required nonempty opaque schedule ID; resolve owner/group from trusted storage. |
| `body.revision` | Required current positive persisted draft/working revision. Exact already-saved retries follow Retries; stale or mismatched content conflicts. |
| `body.days` | Required complete ScheduleDays: 1-7 unique dates, 1-12 stops/day, non-null same-date HH:mm/end>start, nonempty items, integer quantities 1-99 and authorized trip member allocations. No prices/costs/budget fields. |

Reject fields/query parameters not listed. Use shared case/multiplicity/value validation; resource IDs never grant authorization.

V1 checks IDs/associations; V2 full opening coverage; V3 directional travel gap; V4 code costs/own+lowest caps/total; V5 outdoor overlapping hourly rain >60% or missing coverage. Missing days/stops/items, bad shape or foreign member IDs are 400 before rule checks. Agent confirmation/selection/pin acknowledgment and exact persisted-content guards need explicit integration review; manual origin exempts only agent confirmation, not review/validation. Proposed type mappings beyond F6 schedule-validation are review additions. Use one consistent trusted-data read and atomic publication; F8 changes during validation conflict. Individual Save remains personal.

## Responses

| HTTP | Body | Headers |
| --- | --- | --- |
| 201 | [SavedSchedule](../shared-schemas.md#savedschedule) after first successful Save. | Cache-Control: no-store; Content-Type: application/json |
| 200 | [SavedSchedule](../shared-schemas.md#savedschedule) for an exact saved retry or valid later F8 revision, same identity. | Cache-Control: no-store; Content-Type: application/json |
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
| Caller is not owner or is no longer a current group member. | 403 | schedule-access-denied |
| Missing/inaccessible schedule under F6 resource policy. | 404 | schedule-not-found |
| Stale revision, content mismatch, changed same saved revision, unmet lifecycle gate or concurrent working update; currentRevision/code as applicable. | 409 | schedule-state-conflict |
| Body exceeds 256 KiB. | 413 | request-too-large |
| JSON body has unsupported Content-Type. | 415 | unsupported-media-type |
| More than 7 days or 12 stops/day. | 422 | schedule-limit-exceeded |
| V1-V5 failures; nonempty violations ordered by rule then schedule order, with rule/code/path/message. | 422 | schedule-validation |
| More than 12 validation attempts per schedule/minute. | 429 | rate-limit-exceeded |
| Unexpected application failure; safe fixed generic detail. | 500 | internal-error |
| Required backend source/persistence unavailable; no publication. | 503 | validation-source-unavailable |

Validation prose is not stable text; match type/status/keys. Never expose secrets, raw exceptions or private resource details.

## Lists

One schedule, no pagination. Keep validated chronological order. A preview is not final validation; an invalid working copy is not the group-visible saved schedule.

## Retries

First successful Save 201. Exact sequential/concurrent saved revision/body retries return 200 with the same ID and one publication. Stale 409; changed later F8 revisions validate again before 200. Never reset gates or model limits.

## Versions

After approval, optional response fields with unchanged meaning may be added without prior notice when clients ignore unknown fields. Request requirements/types/ranges, nullability, permissions, error meaning, ordering and retry semantics must not change silently. Breaking changes require contract review before tests/code and a version/migration plan. Before retiring an interface used by clients, announce an actual replacement, deprecation and removal schedule; do not invent dates or emit misleading retirement headers.
