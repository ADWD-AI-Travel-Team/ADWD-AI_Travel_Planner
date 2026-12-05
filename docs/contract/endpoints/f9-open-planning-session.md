# POST /planning-sessions

Status: draft · Owner: Nhan · Feature: F9

One-operation review contract. [Shared schemas and rules](../shared-schemas.md) are incorporated by reference. Proposed additions and integration gaps are not claims of implemented behavior.

## Request

- Method: `POST`
- Path: `/planning-sessions`
- Headers: F2 session cookie; caller must be a signed-in member. X-CSRF-TOKEN is required; Origin, when present, must match the allowed frontend. Content-Type: application/json.
- Accept: application/json, application/problem+json. Unsupported Accept/406 policy remains open.

| Field/location | Type, presence, default and validation |
| --- | --- |
| `body.mode` | Required agent/manual, immutable for this session. |
| `body.requestKey` | Required known prepared comparison request string or null for ordinary use; unknown 422. Does not grant access to another owner request/session. |
| `body.clientSubmissionId` | Required UUID scoped to owner; same body replays, changed body conflicts. |

Reject fields/query parameters not listed. Use shared case/multiplicity/value validation; resource IDs never grant authorization.

The UI opens the session before generation/manual selection. Backend receipt is the timing boundary, not an exact browser-render claim. F4/F7 planningSessionId linkage needs reviewed request additions; bind one initial run/manual draft per session, reject reassignment/cross-owner binding. First Save commit minus openedAt includes user waiting/failures; do not trust client durations.

## Responses

| HTTP | Body | Headers |
| --- | --- | --- |
| 201 | [PlanningSession](../shared-schemas.md#planningsession) with server receipt request_opened timestamp. | Cache-Control: no-store; Content-Type: application/json |
| 200 | [PlanningSession](../shared-schemas.md#planningsession) for the original replayed creation. | Cache-Control: no-store; Content-Type: application/json |
| 400 | [Problem](../shared-schemas.md#problem); applicable type/condition below, with field errors, conflict metadata or violations where specified | Content-Type: application/problem+json; Cache-Control: no-store |
| 401 | [Problem](../shared-schemas.md#problem); applicable type/condition below, with field errors, conflict metadata or violations where specified | Content-Type: application/problem+json; Cache-Control: no-store |
| 403 | [Problem](../shared-schemas.md#problem); applicable type/condition below, with field errors, conflict metadata or violations where specified | Content-Type: application/problem+json; Cache-Control: no-store |
| 409 | [Problem](../shared-schemas.md#problem); applicable type/condition below, with field errors, conflict metadata or violations where specified | Content-Type: application/problem+json; Cache-Control: no-store |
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
| Submission reused with different body or later owner/mode/context binding mismatch. | 409 | planning-session-conflict |
| Body exceeds 16 KiB. | 413 | request-too-large |
| JSON body has unsupported Content-Type. | 415 | unsupported-media-type |
| Unknown comparison request or invalid context. | 422 | validation-failed |
| Unexpected application failure; safe fixed generic detail. | 500 | internal-error |
| Session/open event cannot be persisted. | 503 | reporting-store-unavailable |

Validation prose is not stable text; match type/status/keys. Never expose secrets, raw exceptions or private resource details.

## Lists

One session, no pagination. Events have their own contract.

## Retries

Same owner/submission/body keeps the same ID/openedAt. Resume never resets timing; an explicit new attempt uses a new submission ID.

## Versions

After approval, optional response fields with unchanged meaning may be added without prior notice when clients ignore unknown fields. Request requirements/types/ranges, nullability, permissions, error meaning, ordering and retry semantics must not change silently. Breaking changes require contract review before tests/code and a version/migration plan. Before retiring an interface used by clients, announce an actual replacement, deprecation and removal schedule; do not invent dates or emit misleading retirement headers.
