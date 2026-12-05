# PUT /groups/{groupId}/members/{memberId}/cap

Status: draft · Owner: Nhan · Feature: F3

One-operation review contract. [Shared schemas and rules](../shared-schemas.md) are incorporated by reference. Proposed additions and integration gaps are not claims of implemented behavior.

## Request

- Method: `PUT`
- Path: `/groups/{groupId}/members/{memberId}/cap`
- Headers: F2 session cookie; caller must be the current member identified by memberId. X-CSRF-TOKEN is required; Origin, when present, must match the allowed frontend. Content-Type: application/json.
- Accept: application/json, application/problem+json. Unsupported Accept/406 policy remains open.

| Field/location | Type, presence, default and validation |
| --- | --- |
| `path.groupId` | Required nonempty opaque string; check existence and membership server-side. |
| `path.memberId` | Required opaque member/account string matching the authenticated caller in this group. |
| `body.capVnd` | Required integer 0-1000000000, non-null; explicit 0 allowed; type 400/range 422. |
| `body.expectedRevision` | Required positive integer equal to current revision; stale values conflict without partial writes. |

Reject fields/query parameters not listed. Use shared case/multiplicity/value validation; resource IDs never grant authorization.

Even the creator cannot change another member cap; reject before writing.

## Responses

| HTTP | Body | Headers |
| --- | --- | --- |
| 200 | [GroupDetail](../shared-schemas.md#groupdetail) after the update or current-value no-op. | Cache-Control: no-store; Content-Type: application/json |
| 400 | [Problem](../shared-schemas.md#problem); applicable type/condition below, with field errors, conflict metadata or violations where specified | Content-Type: application/problem+json; Cache-Control: no-store |
| 401 | [Problem](../shared-schemas.md#problem); applicable type/condition below, with field errors, conflict metadata or violations where specified | Content-Type: application/problem+json; Cache-Control: no-store |
| 403 | [Problem](../shared-schemas.md#problem); applicable type/condition below, with field errors, conflict metadata or violations where specified | Content-Type: application/problem+json; Cache-Control: no-store |
| 404 | [Problem](../shared-schemas.md#problem); applicable type/condition below, with field errors, conflict metadata or violations where specified | Content-Type: application/problem+json; Cache-Control: no-store |
| 409 | [Problem](../shared-schemas.md#problem); applicable type/condition below, with field errors, conflict metadata or violations where specified | Content-Type: application/problem+json; Cache-Control: no-store |
| 415 | [Problem](../shared-schemas.md#problem); applicable type/condition below, with field errors, conflict metadata or violations where specified | Content-Type: application/problem+json; Cache-Control: no-store |
| 422 | [Problem](../shared-schemas.md#problem); applicable type/condition below, with field errors, conflict metadata or violations where specified | Content-Type: application/problem+json; Cache-Control: no-store |
| 500 | [Problem](../shared-schemas.md#problem); applicable type/condition below, with field errors, conflict metadata or violations where specified | Content-Type: application/problem+json; Cache-Control: no-store |

A 204 has no body. No unlisted Location, ETag or Retry-After promise is made. Transport/proxy failures before routing are outside this application catalog.

## Errors

Types have prefix `urn:travel-planner:problem:`.

| Condition | Status | Type suffix |
| --- | --- | --- |
| Malformed input, unsupported/repeated/empty query, invalid type or unknown/duplicate property. | 400 | invalid-request |
| No valid session. | 401 | authentication-required |
| Missing/invalid CSRF token or disallowed Origin; no write. | 403 | csrf-validation-failed |
| Caller is not a current member, creator where required, or the owner of the cap being edited. | 403 | group-access-denied |
| Unknown group. | 404 | group-not-found |
| Stale expectedRevision; include currentRevision; no partial write. | 409 | group-revision-conflict |
| JSON body has unsupported Content-Type. | 415 | unsupported-media-type |
| Amount outside range; field errors. | 422 | validation-failed |
| Unexpected application failure; safe fixed generic detail. | 500 | internal-error |

Validation prose is not stable text; match type/status/keys. Never expose secrets, raw exceptions or private resource details.

## Lists

One group, no pagination; member array uses ordinal memberId order.

## Retries

Atomic revision compare. Changed value increments once; same value/current revision returns 200 without increment. Retrying stale revision returns 409, requiring reload/review, not a blind overwrite.

## Versions

After approval, optional response fields with unchanged meaning may be added without prior notice when clients ignore unknown fields. Request requirements/types/ranges, nullability, permissions, error meaning, ordering and retry semantics must not change silently. Breaking changes require contract review before tests/code and a version/migration plan. Before retiring an interface used by clients, announce an actual replacement, deprecation and removal schedule; do not invent dates or emit misleading retirement headers.
