# Contract Feature 8 - Collaborative schedule editing

> Source spec: [`docs/Specs/feature-8-collaborative-schedule-editing.md`](../../Specs/feature-8-collaborative-schedule-editing.md).
> English canonical contracts; the F6 Save contract is in
> [`../feature-7/post-schedule-save.md`](../feature-7/post-schedule-save.md).

Status: **proposal for team review**. The working-copy endpoints are not
implemented yet; their routes, payloads, headers and Problem codes below are a
design proposal derived from the F8 spec and the existing F5/F6/F7 code. Nothing
here changes V1–V5 or the F6 Save authority.

## Operation table

| Method | Path | Purpose | Auth |
| --- | --- | --- | --- |
| `GET` | `/schedules/{scheduleId}/working-copy` | Read the current working copy of a saved group schedule | Member session of the bound group |
| `PUT` | `/schedules/{scheduleId}/working-copy` | Replace the whole working copy at an expected revision | Member session + CSRF + Origin + `Idempotency-Key` |
| `POST` | `/schedules/{scheduleId}/save` | F6 validation and publication (F8 coordination only) | Owner session + CSRF + Origin + `Idempotency-Key` |

Endpoint files:

- [`GET /schedules/{scheduleId}/working-copy`](get-schedule-working-copy.md)
- [`PUT /schedules/{scheduleId}/working-copy`](put-schedule-working-copy.md)
- [`POST /schedules/{scheduleId}/save` under F8](post-schedule-save.md)

## 1. Shared conventions

- Authentication: a valid, active session cookie is required. Missing or expired
  gives `401 unauthenticated` with no schedule content.
- Mutations require `X-CSRF-TOKEN` and an allowed `Origin`; failure gives
  `403 security-validation-failed`.
- Authorization is derived from the session and the persisted schedule/planning
  context. Current membership in the bound group is checked before returning any
  content, retry receipt or conflict snapshot.
- JSON UTF-8, camelCase property names, case-sensitive, unknown properties
  rejected (`UnmappedMemberHandling.Disallow`), duplicate properties rejected.
  A mutation must send `Content-Type: application/json`; queries are not
  accepted. Success is `application/json`, errors are `application/problem+json`
  with RFC 9457 `type`, `title`, `status`, `detail`, `instance` and a `code`
  extension. Every response sends `Cache-Control: no-store`.
- Body limit: 262144 bytes (256 KiB); exceeding it returns `413` (Kestrel does
  not guarantee a Problem Details body for this status).
- The complete working copy uses the F6 structural shape:
  `days[].date`, `days[].stops[].placeId`, `startTime`, `endTime`,
  `items[].itemId`, `items[].travelerAlias`, `items[].quantity`, plus
  `removedPinnedPlaceIds`. One schedule identity has one monotonic
  `currentRevision` and a separate `savedRevision` pointer; Saving advances
  `savedRevision` to the exact validated current revision and never resets or
  increments the content revision.

## 2. Shared error codes

Proposed codes follow the existing F5/F6/F7 style; codes marked *existing* are
already present in the code.

| `code` | Status | Condition |
| --- | --- | --- |
| `invalid-working-copy-request` | 400 | Bad JSON/schema, duplicate or unknown property, query present, wrong content type |
| `invalid-idempotency-key` | 400 | Missing or non-canonical UUID `Idempotency-Key` (existing on F6 Save) |
| `unauthenticated` | 401 | No valid/active session (existing) |
| `security-validation-failed` | 403 | Wrong CSRF token or origin (existing) |
| `group-membership-required` | 403 | Caller is not a current member of the bound group; no content returned (existing on F6) |
| `pin-removal-not-acknowledged` | 403 | Nonowner submits a pin removal without recorded owner acknowledgment |
| `not-schedule-owner` | 403 | Nonowner calls Save (existing on F6) |
| `schedule-not-found` | 404 | Missing, never-saved private draft, or individual schedule; uniform response (existing on F6) |
| `working-copy-conflict` | 409 | Stale `expectedRevision`; returns `currentRevision` and latest authorized working snapshot |
| `idempotency-key-reused` | 409 | Same `mutationId` with a different canonical fingerprint (existing on F6) |
| `revision-conflict` | 409 | Save revision is stale (existing on F6) |
| `draft-changed` | 409 | Save body is not the persisted working revision (existing on F6) |
| `already-saved` | 409 | That revision was already published (existing on F6) |
| `planning-context-changed` | 409 | Group membership changed since planning (existing on F6) |
| `schedule-too-large` | 422 | More than 7 days, more than 12 stops/day, empty items, invalid times or quantities outside 1–99 (existing on F6) |
| `invalid-schedule` | 422 | V1–V5 violation on Save, with the violation list (existing on F6) |
| `budget-not-configured` | 422 | Group total or a member cap is unset (existing on F6) |
| `update-rate-limit-exceeded` | 429 | More than 60 update attempts per member and schedule in one minute |
| `persistence-unavailable` | 503 | Storage unavailable; content, revision and receipt roll back together |
| `internal-error` | 500 | Safe unexpected failure; detail `An unexpected error occurred.` (existing) |

## 3. Shared invariants

- **Saved-group-only.** F8 read/update is available only after the schedule's
  first successful F6 Save. A never-saved agent or manual draft remains
  owner-only through F5/F7 and returns `404` on F8 endpoints, including to its
  owner. Individual schedules have no F8 working copy.
- **No implicit merge.** A working update is a full replacement of
  days/stops/items against `expectedRevision`, preserving submitted order, times
  and quantities. No silent sorting, rescheduling or merging.
- **Complete structural shape.** F7 incomplete-form allowances do not carry
  into F8: 1–7 bound dates, 1–12 stops/day, nonempty items, same-date valid
  `HH:mm` times and quantities 1–99. Shape-valid but business-invalid content
  (opening hours, travel gap, cost, rain) may be retained as unsaved work; F6
  rejects publication.
- **Receipts.** `Idempotency-Key` is a client-generated canonical UUID scoped to
  schedule and authenticated member. The receipt stores the canonical
  fingerprint of `(expectedRevision, days, removedPinnedPlaceIds,
  pinRemovalAcknowledged)` and the original applied result. Array order is
  semantic; raw JSON formatting is not. Identical retry returns the original
  result even after newer revisions exist; same ID with a different fingerprint
  returns `409 idempotency-key-reused`.
- **Atomicity.** Working replacement, revision increment and receipt creation
  commit in one transaction guarded by the expected revision (conditional
  update / concurrency token). A pre-commit failure changes none of them.
- **Publication gate.** `POST /schedules/{scheduleId}/save` remains the only
  publication path, owner-only, validating the exact persisted latest working
  revision against trusted data and V1–V5. Ordinary group views show
  `savedRevision` content, never pending working edits.
- **Pin evidence.** Original confirmed/pinned evidence is immutable. An owner
  may acknowledge pin removal; the acknowledgment is stored separately. A
  nonowner removal without recorded owner acknowledgment is rejected.
- **Polling (client contract).** At most one poll every 5 seconds per open
  editor, only one in-flight poll; refresh immediately after a conflict. A
  newer revision with dirty local edits shows a warning and keeps local edits;
  a failed poll must never claim the editor is current. No realtime dependency.

## Related acceptance criteria

- AC1–AC3: access, private-draft exclusion, starting from saved content.
- AC4–AC8: concurrency, conflict recovery, polling, retry idempotency, atomic failure.
- AC9–AC16: F6 publication gate, monotonic revision, receipts, limits, polling with dirty edits, owner/pin rules, transaction ordering.
