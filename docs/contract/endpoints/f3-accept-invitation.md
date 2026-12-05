# POST /group-invitations/accept

Status: draft · Owner: Nhan · Feature: F3

One-operation review contract. [Shared schemas and rules](../shared-schemas.md) are incorporated by reference. Proposed additions and integration gaps are not claims of implemented behavior.

## Request

- Method: `POST`
- Path: `/group-invitations/accept`
- Headers: F2 session cookie; caller must be a signed-in member. X-CSRF-TOKEN is required; Origin, when present, must match the allowed frontend. Content-Type: application/json.
- Accept: application/json, application/problem+json. Unsupported Accept/406 policy remains open.

| Field/location | Type, presence, default and validation |
| --- | --- |
| `body.token` | Required string of exactly 43 base64url characters without padding; syntax error 400. Not an authentication/CSRF credential. |

Reject fields/query parameters not listed. Use shared case/multiplicity/value validation; resource IDs never grant authorization.

Explicit Join confirmation only; GET/link previews do not write. Server UTC now >= expiresAt is invalid. Never export plaintext tokens.

## Responses

| HTTP | Body | Headers |
| --- | --- | --- |
| 201 | [GroupDetail](../shared-schemas.md#groupdetail) after one new null-cap membership and revision increment. | Cache-Control: no-store; Content-Type: application/json |
| 200 | [GroupDetail](../shared-schemas.md#groupdetail) for an existing membership, without resetting cap/revision. | Cache-Control: no-store; Content-Type: application/json |
| 400 | [Problem](../shared-schemas.md#problem); applicable type/condition below, with field errors, conflict metadata or violations where specified | Content-Type: application/problem+json; Cache-Control: no-store |
| 401 | [Problem](../shared-schemas.md#problem); applicable type/condition below, with field errors, conflict metadata or violations where specified | Content-Type: application/problem+json; Cache-Control: no-store |
| 403 | [Problem](../shared-schemas.md#problem); applicable type/condition below, with field errors, conflict metadata or violations where specified | Content-Type: application/problem+json; Cache-Control: no-store |
| 404 | [Problem](../shared-schemas.md#problem); applicable type/condition below, with field errors, conflict metadata or violations where specified | Content-Type: application/problem+json; Cache-Control: no-store |
| 415 | [Problem](../shared-schemas.md#problem); applicable type/condition below, with field errors, conflict metadata or violations where specified | Content-Type: application/problem+json; Cache-Control: no-store |
| 500 | [Problem](../shared-schemas.md#problem); applicable type/condition below, with field errors, conflict metadata or violations where specified | Content-Type: application/problem+json; Cache-Control: no-store |

A 204 has no body. No unlisted Location, ETag or Retry-After promise is made. Transport/proxy failures before routing are outside this application catalog.

## Errors

Types have prefix `urn:travel-planner:problem:`.

| Condition | Status | Type suffix |
| --- | --- | --- |
| Malformed input, unsupported/repeated/empty query, invalid type or unknown/duplicate property. | 400 | invalid-request |
| No valid session. | 401 | authentication-required |
| Missing/invalid CSRF token or disallowed Origin; no write. | 403 | csrf-validation-failed |
| Well-formed token is unknown, expired or revoked; same nondisclosing response. | 404 | invitation-unavailable |
| JSON body has unsupported Content-Type. | 415 | unsupported-media-type |
| Unexpected application failure; safe fixed generic detail. | 500 | internal-error |

Validation prose is not stable text; match type/status/keys. Never expose secrets, raw exceptions or private resource details.

## Lists

One stored group, no pagination; caller cannot choose group or acting member.

## Retries

Validate token availability on every attempt, including existing membership. Valid repeat 200; expired/revoked repeat 404. Unique group/account and transactions prevent concurrent duplicates.

## Versions

After approval, optional response fields with unchanged meaning may be added without prior notice when clients ignore unknown fields. Request requirements/types/ranges, nullability, permissions, error meaning, ordering and retry semantics must not change silently. Breaking changes require contract review before tests/code and a version/migration plan. Before retiring an interface used by clients, announce an actual replacement, deprecation and removal schedule; do not invent dates or emit misleading retirement headers.
