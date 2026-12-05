# POST /agent/runs/{runId}/candidate-confirmations

Status: draft · Owner: Nhan · Feature: F4 reused by F5

One-operation review contract. [Shared schemas and rules](../shared-schemas.md) are incorporated by reference. Proposed additions and integration gaps are not claims of implemented behavior.

## Request

- Method: `POST`
- Path: `/agent/runs/{runId}/candidate-confirmations`
- Headers: F2 session cookie; caller must be the run owner with required current group membership. X-CSRF-TOKEN is required; Origin, when present, must match the allowed frontend. Content-Type: application/json.
- Accept: application/json, application/problem+json. Unsupported Accept/406 policy remains open.

| Field/location | Type, presence, default and validation |
| --- | --- |
| `path.runId` | Required nonempty opaque ID; missing/nonowner is 404. |
| `body.selectedPlaceIds` | Required 1-12 distinct source IDs from this run proposal; empty/duplicate/foreign IDs are 400. |
| `body.pinnedPlaceIds` | Required distinct string array, subset of selection. All pins must appear in the generated draft; removed candidates must not. |

Reject fields/query parameters not listed. Use shared case/multiplicity/value validation; resource IDs never grant authorization.

F4 owns this operation. Detailed proposed type names for 409/502/503 and the schedule identity handoff do not silently amend the existing F4 spec. Limit results remain private/unvalidated; schema/reference gates must honor pins/removals. Final handoff/nested schemas are still a joint review item.

## Responses

| HTTP | Body | Headers |
| --- | --- | --- |
| 200 | Object with runId/status, F4 schema-valid draft, code costSummary, repairRounds integer 0-2, toolCalls integer 0-12 and null/red warning. Proposed scheduleId/revision handoff needs F4 review. | Cache-Control: no-store; Content-Type: application/json |
| 400 | [Problem](../shared-schemas.md#problem); applicable type/condition below, with field errors, conflict metadata or violations where specified | Content-Type: application/problem+json; Cache-Control: no-store |
| 401 | [Problem](../shared-schemas.md#problem); applicable type/condition below, with field errors, conflict metadata or violations where specified | Content-Type: application/problem+json; Cache-Control: no-store |
| 403 | [Problem](../shared-schemas.md#problem); applicable type/condition below, with field errors, conflict metadata or violations where specified | Content-Type: application/problem+json; Cache-Control: no-store |
| 404 | [Problem](../shared-schemas.md#problem); applicable type/condition below, with field errors, conflict metadata or violations where specified | Content-Type: application/problem+json; Cache-Control: no-store |
| 409 | [Problem](../shared-schemas.md#problem); applicable type/condition below, with field errors, conflict metadata or violations where specified | Content-Type: application/problem+json; Cache-Control: no-store |
| 415 | [Problem](../shared-schemas.md#problem); applicable type/condition below, with field errors, conflict metadata or violations where specified | Content-Type: application/problem+json; Cache-Control: no-store |
| 500 | [Problem](../shared-schemas.md#problem); applicable type/condition below, with field errors, conflict metadata or violations where specified | Content-Type: application/problem+json; Cache-Control: no-store |
| 502 | [Problem](../shared-schemas.md#problem); applicable type/condition below, with field errors, conflict metadata or violations where specified | Content-Type: application/problem+json; Cache-Control: no-store |
| 503 | [Problem](../shared-schemas.md#problem); applicable type/condition below, with field errors, conflict metadata or violations where specified | Content-Type: application/problem+json; Cache-Control: no-store |

A 204 has no body. No unlisted Location, ETag or Retry-After promise is made. Transport/proxy failures before routing are outside this application catalog.

## Errors

Types have prefix `urn:travel-planner:problem:`.

| Condition | Status | Type suffix |
| --- | --- | --- |
| Malformed input, unsupported/repeated/empty query, invalid type or unknown/duplicate property. | 400 | invalid-request |
| No valid session. | 401 | authentication-required |
| Missing/invalid CSRF token or disallowed Origin; no write. | 403 | csrf-validation-failed |
| Owner no longer belongs to the bound group. | 403 | group-access-denied |
| Unknown run or nonowner caller. | 404 | run-not-found |
| Already accepted or terminal; no duplicate generation. | 409 | candidate-confirmation-conflict |
| JSON body has unsupported Content-Type. | 415 | unsupported-media-type |
| Unexpected application failure; safe fixed generic detail. | 500 | internal-error |
| Provider failed before a usable schedule. | 502 | model-failure |
| Provider unavailable before a usable result. | 503 | model-unavailable |

Validation prose is not stable text; match type/status/keys. Never expose secrets, raw exceptions or private resource details.

## Lists

No pagination. Ordinary initial proposal has 8-12 candidates; confirmed selection may retain only one. Output schedule ordering follows F4.

## Retries

Accepted once; duplicate 409 leads the UI to read the existing run, not start another generation. Human wait is excluded from active execution time.

## Versions

After approval, optional response fields with unchanged meaning may be added without prior notice when clients ignore unknown fields. Request requirements/types/ranges, nullability, permissions, error meaning, ordering and retry semantics must not change silently. Breaking changes require contract review before tests/code and a version/migration plan. Before retiring an interface used by clients, announce an actual replacement, deprecation and removal schedule; do not invent dates or emit misleading retirement headers.
