# PUT /schedules/{scheduleId}/draft

Status: draft · Owner: Nhan · Feature: F5/F7 shared

One-operation review contract. [Shared schemas and rules](../shared-schemas.md) are incorporated by reference. Proposed additions and integration gaps are not claims of implemented behavior.

## Request

- Method: `PUT`
- Path: `/schedules/{scheduleId}/draft`
- Headers: F2 session cookie; caller must be the draft owner with required current group membership. X-CSRF-TOKEN is required; Origin, when present, must match the allowed frontend. Content-Type: application/json.
- Accept: application/json, application/problem+json. Unsupported Accept/406 policy remains open.

| Field/location | Type, presence, default and validation |
| --- | --- |
| `path.scheduleId` | Required nonempty opaque schedule ID; resolve owner/group from trusted storage. |
| `body.expectedRevision` | Required positive integer equal to current revision; stale values conflict without partial writes. |
| `body.days` | Required complete replacement. Agent: complete ScheduleDays. Manual: every configured date exactly once, up to 12 stops/day, empty stop/item arrays and HH:mm or null times allowed privately; quantities 1-99 and unique(itemId,memberId) within a stop. |
| `body.removedPinnedPlaceIds` | Agent: required distinct original pins absent from days, matching explicit owner acknowledgment. Manual: this request field is not accepted. Readding a pin removes its acknowledgment. |

Reject fields/query parameters not listed. Use shared case/multiplicity/value validation; resource IDs never grant authorization.

Agent places remain in confirmed selection; manual has no shortlist restriction. Wrong date/member/item association, duplicate allocations or acknowledgment mismatch is 400. Shape-valid business violations may remain private. Existing references that later disappear remain identifiable for correction. Reference-preview outage may still persist content with cost null/not_checked; persistence failure is 503. No owner/origin/context/price changes are accepted. Mode-specific schema and lifecycle integration require joint review before implementation.

## Responses

| HTTP | Body | Headers |
| --- | --- | --- |
| 200 | [DraftEnvelope](../shared-schemas.md#draftenvelope) at the updated/current no-op revision. | Cache-Control: no-store; Content-Type: application/json |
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
| Draft owner no longer belongs to its bound group. | 403 | group-access-denied |
| Unknown draft or nonowner caller; disclose no private content. | 404 | draft-not-found |
| Stale revision, already-saved state or lifecycle/content mismatch; include code/currentRevision as applicable. | 409 | draft-state-conflict |
| Body exceeds 256 KiB. | 413 | request-too-large |
| JSON body has unsupported Content-Type. | 415 | unsupported-media-type |
| New manual selection is unknown/ineligible; no selection is written. | 422 | place-not-plannable |
| Structural bounds exceeded. | 422 | schedule-limit-exceeded |
| More than 12 private updates per schedule/minute. | 429 | rate-limit-exceeded |
| Unexpected application failure; safe fixed generic detail. | 500 | internal-error |
| Persistence unavailable; no partial write. | 503 | draft-store-unavailable |

Validation prose is not stable text; match type/status/keys. Never expose secrets, raw exceptions or private resource details.

## Lists

Full private replacement, not pagination. Retain editor order; manual moves preserve times/items, without silent rescheduling. Incomplete/null fields remain private only.

## Retries

Atomic expected revision. Same content/current revision is no-op 200; changed content increments once. Stale replay 409/currentRevision requires reload/reapply. No model restart, limit reset or publication.

## Versions

After approval, optional response fields with unchanged meaning may be added without prior notice when clients ignore unknown fields. Request requirements/types/ranges, nullability, permissions, error meaning, ordering and retry semantics must not change silently. Breaking changes require contract review before tests/code and a version/migration plan. Before retiring an interface used by clients, announce an actual replacement, deprecation and removal schedule; do not invent dates or emit misleading retirement headers.
