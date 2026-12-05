# POST /groups/{groupId}/invitations

Status: draft · Owner: Nhan · Feature: F3

One-operation review contract. [Shared schemas and rules](../shared-schemas.md) are incorporated by reference. Proposed additions and integration gaps are not claims of implemented behavior.

## Request

- Method: `POST`
- Path: `/groups/{groupId}/invitations`
- Headers: F2 session cookie; caller must be the group creator. X-CSRF-TOKEN is required; Origin, when present, must match the allowed frontend. No body; no Content-Type is required.
- Accept: application/json, application/problem+json. Unsupported Accept/406 policy remains open.

| Field/location | Type, presence, default and validation |
| --- | --- |
| `path.groupId` | Required nonempty opaque string; check existence and membership server-side. |

Reject fields/query parameters not listed. Use shared case/multiplicity/value validation; resource IDs never grant authorization.

No body/query. Generate random 32-byte base64url token without padding (43 characters), persist hash only. Fragment token stays in memory, not query/storage/analytics/logs. If login loses it, reopen the original link. Opening it does not join.

## Responses

| HTTP | Body | Headers |
| --- | --- | --- |
| 201 | Object: invitationUrl (frontend /join#token=<token> string), createdAt/expiresAt (UTC strings); expiry is creation plus seven 24-hour days. | Cache-Control: no-store; Content-Type: application/json |
| 400 | [Problem](../shared-schemas.md#problem); applicable type/condition below, with field errors, conflict metadata or violations where specified | Content-Type: application/problem+json; Cache-Control: no-store |
| 401 | [Problem](../shared-schemas.md#problem); applicable type/condition below, with field errors, conflict metadata or violations where specified | Content-Type: application/problem+json; Cache-Control: no-store |
| 403 | [Problem](../shared-schemas.md#problem); applicable type/condition below, with field errors, conflict metadata or violations where specified | Content-Type: application/problem+json; Cache-Control: no-store |
| 404 | [Problem](../shared-schemas.md#problem); applicable type/condition below, with field errors, conflict metadata or violations where specified | Content-Type: application/problem+json; Cache-Control: no-store |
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
| Unexpected application failure; safe fixed generic detail. | 500 | internal-error |

Validation prose is not stable text; match type/status/keys. Never expose secrets, raw exceptions or private resource details.

## Lists

One active invitation per group; creation atomically revokes/replaces the prior link. No pagination.

## Retries

Not idempotent; replay creates a replacement and revokes the old link. Do not automatically retry. After a lost response, creator may intentionally replace it.

## Versions

After approval, optional response fields with unchanged meaning may be added without prior notice when clients ignore unknown fields. Request requirements/types/ranges, nullability, permissions, error meaning, ordering and retry semantics must not change silently. Breaking changes require contract review before tests/code and a version/migration plan. Before retiring an interface used by clients, announce an actual replacement, deprecation and removal schedule; do not invent dates or emit misleading retirement headers.
