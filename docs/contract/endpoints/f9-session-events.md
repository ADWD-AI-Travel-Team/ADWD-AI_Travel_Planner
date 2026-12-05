# GET /planning-sessions/{id}/events

Status: draft · Owner: Nhan · Feature: F9

One-operation review contract. [Shared schemas and rules](../shared-schemas.md) are incorporated by reference. Proposed additions and integration gaps are not claims of implemented behavior.

## Request

- Method: `GET`
- Path: `/planning-sessions/{id}/events`
- Headers: F2 session cookie; caller must be the session/run owner with required membership or operations.read. No body; no Content-Type is required.
- Accept: application/json, application/problem+json. Unsupported Accept/406 policy remains open.

| Field/location | Type, presence, default and validation |
| --- | --- |
| `path.id` | Required opaque string resolved through server ownership/correlation mapping before reading. |
| `query.afterSequence` | Optional checked nonnegative ASCII-digit integer, default 0; return events with larger sequence. |
| `query.pageSize` | Optional ASCII-digit integer 1-100, default 50; unknown/repeated/empty/wrong-case/range failures 400. |

Reject fields/query parameters not listed. Use shared case/multiplicity/value validation; resource IDs never grant authorization.

Run-ID lookup includes execution and linked later Save/report events. Trace links enforce the same access rather than act as credentials. [Observability rules](../observability-rules.md) apply. Event-specific payload schemas remain a joint review task, not claimed complete.

## Responses

| HTTP | Body | Headers |
| --- | --- | --- |
| 200 | [EventPage](../shared-schemas.md#eventpage) | Cache-Control: no-store; Content-Type: application/json |
| 400 | [Problem](../shared-schemas.md#problem); applicable type/condition below, with field errors, conflict metadata or violations where specified | Content-Type: application/problem+json; Cache-Control: no-store |
| 401 | [Problem](../shared-schemas.md#problem); applicable type/condition below, with field errors, conflict metadata or violations where specified | Content-Type: application/problem+json; Cache-Control: no-store |
| 403 | [Problem](../shared-schemas.md#problem); applicable type/condition below, with field errors, conflict metadata or violations where specified | Content-Type: application/problem+json; Cache-Control: no-store |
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
| Owner lost required bound membership; operator privilege is checked separately. | 403 | group-access-denied |
| Unknown/inaccessible schedule, report, run or planning session. | 404 | resource-not-found |
| Unexpected application failure; safe fixed generic detail. | 500 | internal-error |
| Application store unavailable; no fabricated success. | 503 | reporting-store-unavailable |

Validation prose is not stable text; match type/status/keys. Never expose secrets, raw exceptions or private resource details.

## Lists

Session sequence ascending. nextAfterSequence is the last returned sequence or unchanged when empty; use it for the next request with the same ID. hasMore describes currently available events. New append-only events may appear later; no snapshot token.

## Retries

Read-only; re-fetching does not execute or reconstruct calls. Delivery duplicates deduplicate by eventId.

## Versions

After approval, optional response fields with unchanged meaning may be added without prior notice when clients ignore unknown fields. Request requirements/types/ranges, nullability, permissions, error meaning, ordering and retry semantics must not change silently. Breaking changes require contract review before tests/code and a version/migration plan. Before retiring an interface used by clients, announce an actual replacement, deprecation and removal schedule; do not invent dates or emit misleading retirement headers.
