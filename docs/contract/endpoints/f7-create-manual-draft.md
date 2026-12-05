# POST /schedules/manual-drafts

Status: draft · Owner: Nhan · Feature: F7

One-operation review contract. [Shared schemas and rules](../shared-schemas.md) are incorporated by reference. Proposed additions and integration gaps are not claims of implemented behavior.

## Request

- Method: `POST`
- Path: `/schedules/manual-drafts`
- Headers: F2 session cookie; caller must be a signed-in member, with active membership in group mode. X-CSRF-TOKEN is required; Origin, when present, must match the allowed frontend. Content-Type: application/json.
- Accept: application/json, application/problem+json. Unsupported Accept/406 policy remains open.

| Field/location | Type, presence, default and validation |
| --- | --- |
| `body.dates` | Required 1-7 unique contiguous ascending local YYYY-MM-DD dates. |
| `body.dailyWindow` | Required object with same-date HCMC HH:mm startTime/endTime, end>start; no unknown nested fields. |
| `body.startingPlaceId` | Required known source catalog/matrix ID, context rather than an automatically inserted stop. |
| `body.budgetMode` | Required individual or group. |
| `body.personalBudgetVnd` | Required integer 0-1000000000 for individual; explicit null for group. Type 400/business range 422. |

Reject fields/query parameters not listed. Use shared case/multiplicity/value validation; resource IDs never grant authorization.

Bind server owner/group and snapshot individual budget. Null group caps allow private preparation with warning, but final Save fails budget-not-configured. No model run or fabricated candidate confirmation. Shared get/update draft and F6 Save contracts are reused, not redefined.

## Responses

| HTTP | Body | Headers |
| --- | --- | --- |
| 201 | [DraftEnvelope](../shared-schemas.md#draftenvelope) with manual origin, null runId, revision 1, configured days with empty stops, incomplete status. | Cache-Control: no-store; Content-Type: application/json; Location: /schedules/{scheduleId}/draft |
| 400 | [Problem](../shared-schemas.md#problem); applicable type/condition below, with field errors, conflict metadata or violations where specified | Content-Type: application/problem+json; Cache-Control: no-store |
| 401 | [Problem](../shared-schemas.md#problem); applicable type/condition below, with field errors, conflict metadata or violations where specified | Content-Type: application/problem+json; Cache-Control: no-store |
| 403 | [Problem](../shared-schemas.md#problem); applicable type/condition below, with field errors, conflict metadata or violations where specified | Content-Type: application/problem+json; Cache-Control: no-store |
| 404 | [Problem](../shared-schemas.md#problem); applicable type/condition below, with field errors, conflict metadata or violations where specified | Content-Type: application/problem+json; Cache-Control: no-store |
| 413 | [Problem](../shared-schemas.md#problem); applicable type/condition below, with field errors, conflict metadata or violations where specified | Content-Type: application/problem+json; Cache-Control: no-store |
| 415 | [Problem](../shared-schemas.md#problem); applicable type/condition below, with field errors, conflict metadata or violations where specified | Content-Type: application/problem+json; Cache-Control: no-store |
| 422 | [Problem](../shared-schemas.md#problem); applicable type/condition below, with field errors, conflict metadata or violations where specified | Content-Type: application/problem+json; Cache-Control: no-store |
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
| Group mode without a valid active membership. | 403 | group-access-denied |
| Unknown starting place. | 404 | starting-place-not-found |
| Body exceeds 256 KiB. | 413 | request-too-large |
| JSON body has unsupported Content-Type. | 415 | unsupported-media-type |
| Invalid dates/window/context/range; field errors. | 422 | validation-failed |
| Unexpected application failure; safe fixed generic detail. | 500 | internal-error |
| Draft cannot be persisted atomically. | 503 | draft-store-unavailable |

Validation prose is not stable text; match type/status/keys. Never expose secrets, raw exceptions or private resource details.

## Lists

One new draft, no pagination; days preserve configured date order.

## Retries

Not idempotent; do not auto-replay uncertain creation. Retain acknowledged ID for resume. Owner draft discovery for a wholly lost creation response remains open.

## Versions

After approval, optional response fields with unchanged meaning may be added without prior notice when clients ignore unknown fields. Request requirements/types/ranges, nullability, permissions, error meaning, ordering and retry semantics must not change silently. Breaking changes require contract review before tests/code and a version/migration plan. Before retiring an interface used by clients, announce an actual replacement, deprecation and removal schedule; do not invent dates or emit misleading retirement headers.
