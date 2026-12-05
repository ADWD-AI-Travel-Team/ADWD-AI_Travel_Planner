# GET /schedules/{scheduleId}/draft

Status: draft · Owner: Nhan · Feature: F5/F7 shared

One-operation review contract. [Shared schemas and rules](../shared-schemas.md) are incorporated by reference. Proposed additions and integration gaps are not claims of implemented behavior.

## Request

- Method: `GET`
- Path: `/schedules/{scheduleId}/draft`
- Headers: F2 session cookie; caller must be the draft owner with required current group membership. No body; no Content-Type is required.
- Accept: application/json, application/problem+json. Unsupported Accept/406 policy remains open.

| Field/location | Type, presence, default and validation |
| --- | --- |
| `path.scheduleId` | Required nonempty opaque schedule ID; resolve owner/group from trusted storage. |

Reject fields/query parameters not listed. Use shared case/multiplicity/value validation; resource IDs never grant authorization.

Never-saved drafts are owner-only, including against a group creator. After first Save return 409/already-saved without private content; use saved/F8 access. Warning history remains visible to its owner. Draft discriminator, handoff and some nested payload schemas remain review proposals.

## Responses

| HTTP | Body | Headers |
| --- | --- | --- |
| 200 | [DraftEnvelope](../shared-schemas.md#draftenvelope) for the reviewed origin-specific schema. | Cache-Control: no-store; Content-Type: application/json |
| 400 | [Problem](../shared-schemas.md#problem); applicable type/condition below, with field errors, conflict metadata or violations where specified | Content-Type: application/problem+json; Cache-Control: no-store |
| 401 | [Problem](../shared-schemas.md#problem); applicable type/condition below, with field errors, conflict metadata or violations where specified | Content-Type: application/problem+json; Cache-Control: no-store |
| 403 | [Problem](../shared-schemas.md#problem); applicable type/condition below, with field errors, conflict metadata or violations where specified | Content-Type: application/problem+json; Cache-Control: no-store |
| 404 | [Problem](../shared-schemas.md#problem); applicable type/condition below, with field errors, conflict metadata or violations where specified | Content-Type: application/problem+json; Cache-Control: no-store |
| 409 | [Problem](../shared-schemas.md#problem); applicable type/condition below, with field errors, conflict metadata or violations where specified | Content-Type: application/problem+json; Cache-Control: no-store |
| 500 | [Problem](../shared-schemas.md#problem); applicable type/condition below, with field errors, conflict metadata or violations where specified | Content-Type: application/problem+json; Cache-Control: no-store |
| 503 | [Problem](../shared-schemas.md#problem); applicable type/condition below, with field errors, conflict metadata or violations where specified | Content-Type: application/problem+json; Cache-Control: no-store |

A 204 has no body. No unlisted Location, ETag or Retry-After promise is made. Transport/proxy failures before routing are outside this application catalog.

## Errors

Types have prefix `urn:travel-planner:problem:`.

| Condition | Status | Type suffix |
| --- | --- | --- |
| Malformed input, unsupported/repeated/empty query, invalid type or unknown/duplicate property. | 400 | invalid-request |
| No valid session. | 401 | authentication-required |
| Draft owner no longer belongs to its bound group. | 403 | group-access-denied |
| Unknown draft or nonowner caller; disclose no private content. | 404 | draft-not-found |
| Stale revision, already-saved state or lifecycle/content mismatch; include code/currentRevision as applicable. | 409 | draft-state-conflict |
| Unexpected application failure; safe fixed generic detail. | 500 | internal-error |
| Persisted draft cannot be read; proposed explicit read-store failure mapping. | 503 | draft-store-unavailable |

Validation prose is not stable text; match type/status/keys. Never expose secrets, raw exceptions or private resource details.

## Lists

One draft, no next page. Days/stops retain configured order; allocations belong to their stops. Agent candidate/pin history is retained; manual arrays are empty. Group lists do not expose private work.

## Retries

Reads never generate, confirm or publish. Current catalog prices may change preview costs; unavailable is null, not 0.

## Versions

After approval, optional response fields with unchanged meaning may be added without prior notice when clients ignore unknown fields. Request requirements/types/ranges, nullability, permissions, error meaning, ordering and retry semantics must not change silently. Breaking changes require contract review before tests/code and a version/migration plan. Before retiring an interface used by clients, announce an actual replacement, deprecation and removal schedule; do not invent dates or emit misleading retirement headers.
