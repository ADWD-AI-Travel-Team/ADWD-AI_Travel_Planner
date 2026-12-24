# Contract Feature 7 - Manual itinerary planning

> Source spec: [`docs/Specs/feature-7-manual-planning.md`](../../../docs/Specs/feature-7-manual-planning.md).
> Vietnamese translation of this contract: `knowledge/contract/feature-7/`.

Status: proposal for the team to review; the endpoints below are implemented
except where a file says otherwise.

Entry flow: on **Plan a trip** the member picks Agent or Manual, then the group.
In Manual, the page lists the group's saved plans and the member's own private
drafts first, so an existing draft can be opened instead of creating a new one.
Starting a new plan means choosing the dates (1-7 days) and daily window before
adding places; members and caps come from the selected group.

This contract set has one file per endpoint:

- [`GET /planner`](get-planner.md) - list the group's saved plans and the caller's own private drafts for the manual entry screen.
- [`POST /schedules/manual-drafts`](post-schedules-manual-drafts.md) - create a planning session and an empty private draft for manual mode.
- [`GET /schedules/{scheduleId}/draft`](get-schedule-draft.md) - read the owner's private draft.
- [`GET /schedules/{scheduleId}/context`](get-schedule-context.md) - read the owner's planning context (dates, hours, group, members).
- [`PUT /schedules/{scheduleId}/draft`](put-schedule-draft.md) - persist edits as a new private revision.
- [`POST /schedules/{scheduleId}/save`](post-schedule-save.md) - validate and publish the schedule to its group.

The last three endpoints already have a route and behavior in the current code
(`ScheduleDraftsController`, `SchedulesController`, `ScheduleDraftStore`,
`ScheduleSave`); their descriptions follow that code, and what is still a proposal
is marked as such. Every value, limit and error code written here comes from the
code at the time of writing; the contract must be updated when the code changes.

## 1. Shared conventions

### Purpose, access and identity

These endpoints let a member build a group itinerary by hand: create a private
draft, read/edit it, then Save to publish it to the group. No endpoint calls a
model: F7 creates no agent run, and `runId` is `null`.

- Authentication: a valid, active session is required (cookie). Missing or expired gives `401 unauthenticated`.
- Write operations (POST/PUT) also require CSRF: a valid `X-CSRF-TOKEN` header and the correct origin. Otherwise `403 security-validation-failed`.
- Ownership: only the draft owner can read/edit the draft; other group members cannot read it before Save.
- The schedule is identified by `scheduleId` (a UUID) in the path.

### Wire format

- JSON UTF-8 requests and responses; a write request must send `Content-Type: application/json`.
- Property names are case-sensitive (camelCase); unknown properties are rejected (`UnmappedMemberHandling.Disallow`).
- Success uses `application/json`; errors use `application/problem+json`.
- Every response sends `Cache-Control: no-store`.
- Query strings are not supported: any query on these endpoints is rejected with `400`.
- A write request body is limited to 262144 bytes.

### Error format

Application errors are Problem Details (RFC 9457) with `type` of the form
`https://ai-travel.example/problems/{code}`, plus `title`, `status`, `detail`,
`instance` (the request path) and a `code` extension. `status` equals the HTTP
status. No exception text, SQL, local path or secret is put in a response.

## 2. Shared error codes

| `code` | Status | Condition |
| --- | --- | --- |
| `unauthenticated` | 401 | No valid/active session |
| `security-validation-failed` | 403 | Invalid CSRF token or origin |
| `invalid-draft-request` | 400 | Draft body is bad JSON/schema, a query is present, wrong content type, or structural limits are exceeded |
| `invalid-save-request` | 400 | Save body is bad JSON/schema, a query is present, wrong content type |
| `invalid-idempotency-key` | 400 | Missing or malformed `Idempotency-Key` header (must be a canonical UUID) |
| `draft-not-found` | 404 | The draft does not exist or is not the caller's |
| `run-not-found` | 404 | The related run does not exist when the draft is created |
| `draft-not-ready` | 409 | The run has no reviewable draft yet |
| `draft-already-saved` | 409 | The schedule is saved; the draft can no longer change |
| `revision-conflict` | 409 | The sent `revision` is not the current one (someone wrote first) |
| `planning-context-changed` | 409 | Group membership/budget changed since planning |
| `idempotency-key-reused` | 409 | The same `Idempotency-Key` was used for a different request |
| `already-saved` | 409 | This revision was already saved |
| `budget-not-configured` | 422 | The group total or a member cap is not configured |
| `schedule-too-large` | 422 | Structural limits exceeded |
| `invalid-schedule` | 422 | V1-V5 violation (with the violation list) |

## 3. Shared invariants

- The draft is private; only Save publishes it. Revisions are immutable, never edited in place.
- `incomplete` (form not filled in), `complete` (all data present) and `validator-valid`
  (passes V1-V5) are three different states (AC5).
- Stop order is exactly as the user edited it; moving a stop does not change its times (AC3).
- Allocations belong to specific members; they are never duplicated or charged twice (AC4).
- Times, prices or free items are never invented to make Save pass.
- A request's wall time includes waiting, failures and resume (AC9).
