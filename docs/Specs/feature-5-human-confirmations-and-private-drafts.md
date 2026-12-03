# Human confirmations, private drafts, and Save

Status: proposed for team review after design approval · Owner: team · Feature: F5, AI Travel Planner

## Goal

Give the planning member control at two explicit gates: confirm the candidate
places before itinerary generation, then review/edit spending and the itinerary
before Save. A group draft remains private until backend validation and Save
successfully commit. This applies to the person creating a group plan, not a
requirement that every group member approve it.

## Scope

### In

- Candidate review with removal, pinning and explicit confirmation.
- Private schedule review, per-person spending and manual edits after generation.
- Separate Update draft and Save actions, with revision-safe private persistence.
- Explicit acknowledgment when the owner removes a previously pinned place.
- Owner-only draft access, including direct HTTP requests and group listings.
- Reuse of F6 validation/publication and duplicate-Save protection.
- Clear limit/failure states without automatic sharing or bypassing either gate.

### Out

- Model orchestration, scoring logic and execution limits, defined in F4.
- Reimplementing V1–V5 or introducing a second Save endpoint alongside F6.
- Group voting, merging different members' drafts or leader approval.
- Manual-mode creation from scratch (F7) and editing shared working copies (F8).
- Sharing URLs, notifications or collaborative access to never-saved drafts.

## Flow

1. The signed-in member starts an individual or group run through F4. A group
   plan uses the server-resolved group's interests and budget settings.
2. The owner sees the ordinary 8–12 candidate proposal, scores/reasons and
   suggested day frames. They remove or pin places, then explicitly confirm.
3. Backend confirmation records the selected/pinned sets once before generation
   starts. Refreshes and duplicate submissions never start another generation.
4. F4 generates a private draft containing every pin and no removed candidate.
   The owner reviews dates, stop times, item quantities and code-computed spending.
5. The owner edits and chooses **Update draft** to retain a private revision.
   The interface says this has not shared or validated the itinerary for travel.
6. The owner chooses **Save to group** (or **Save** for individual mode). F5
   checks the confirmation/revision gates; F6 validates the submitted content
   with current trusted data and commits only if it is valid.
7. After commit, current group members can read the saved schedule. Two owners'
   separate drafts remain separate schedules, never combined or overwritten.

## Contract

### Provenance and responsibilities

Brief section 3 and PA3 criterion 3 require both human confirmations, honored
pins/removals, private pre-Save access and one schedule after repeated Save.
Final F5/R3/H1/H2 reinforce those gates; F6/H3 require validation after edits.

The user approved four design choices: a separate Update draft action; explicit
failure/reselection when pins cannot be fitted; owner-confirmed manual removal
of pins during review; and review/edit of limit-warning drafts subject to final
validation. Endpoints, acknowledgment fields and persistence details below are
team design proposals. No new implementation is implied by these documents.

F4 owns run/confirmation routes; F5 adds private review/draft lifecycle routes;
F6 remains the only validation-and-publication operation. F8 starts only after
the first successful Save. Links: [F4](./feature-4-agent-through-seven-tools.md),
[F6](./feature-6-backend-validator.md),
[F8](./feature-8-collaborative-schedule-editing.md).

### Authentication, ownership and privacy

- Follow F2 session cookies, CSRF token and allowed-Origin rules on mutations.
  No session returns `401`; invalid CSRF/Origin returns `403` without changes.
- The run/draft owner is the authenticated account that started the run, even
  for a group plan. A group creator has no additional draft-reading permission.
- Another member or outsider requesting a private run/draft receives a
  nondisclosing `404`; lists/counts, search, notifications and F8 routes must
  not reveal its content or existence. Backend authorization is mandatory.
- An owner who no longer belongs to the bound group receives `403`. Selecting
  another active group does not change a run's owner or bound group.
- Client IDs identify resources, not permission. Do not accept client-supplied
  owners, group context, prices, budgets or computed totals as authority.
- Use camelCase JSON. Unknown/duplicate/wrong-case JSON properties and malformed
  JSON/types return `400`. Unsupported JSON mutation media type returns `415`.
  GET routes accept no query parameters; unexpected keys return `400`.
- JSON successes use `application/json`; errors use RFC 9457 Problem Details.
  Responses containing private drafts use `Cache-Control: no-store`.

### Gate 1: candidate selection

Reuse `POST /agent/runs/{runId}/candidate-confirmations` from F4, including its
selectedPlaceIds/pinnedPlaceIds schema, bounds and response statuses.

- Initially keep all proposed candidates selected, with no automatic pins.
- Removing a candidate also unpins it in the UI; submission still requires pins
  to be a subset of selection. The backend rejects inconsistent requests.
- Confirm requires 1–12 distinct selected IDs from the proposal. The initial
  8–12 proposal requirement does not force users to keep eight after removal.
- Every pin is required in the generated draft; all omitted candidates are
  forbidden in that draft. Other selected candidates may be omitted if needed.
- Before accepted confirmation there is no schedule generation, private schedule
  creation or usable Save operation, even via direct requests. A candidate-stage
  limit result cannot be treated as a confirmed schedule.
- Duplicate confirmation returns F4's `409`; the UI fetches the existing run
  instead of replaying generation. No automatic confirmation is permitted.
- If pins cannot all fit, do not silently omit pins or display a successful
  schedule that breaks the selection. Use F4's bounded repair/failure behavior.
  Ask the owner to change choices through a new run; terminal runs do not reset
  their limits or reopen confirmation. No additional generation bypass is added.

### Run-to-schedule handoff

Once an accepted confirmation produces a usable schema/reference-valid schedule,
associate exactly one opaque scheduleId with the run. Start its private revision
at 1. A unique run-to-schedule association prevents duplicate creation on refresh,
generation completion retries or concurrent requests.

F4's draft response needs the scheduleId and revision for F6 Save. This is an
explicit proposed additive integration change to F4's detailed contract, not
a claim that its current response already contains those fields. Reconcile the
contract before implementation; do not duplicate an itinerary under a second ID.

Pin/reference failures are not usable generated schedules. A schema-valid limit
draft can carry known V1–V5 violations, but never fabricate confirmation or ignore
the selected/pinned sets. If there is no usable schedule, there is no reviewable
scheduleId. Display the explicit failure or candidate result and offer a new run.

### `GET /schedules/{scheduleId}/draft`

Owner-only read for a never-saved schedule. Return `200` with:

| Field | JSON type and meaning |
| --- | --- |
| `scheduleId`, `runId` | Required opaque strings identifying the single draft and source run. |
| `revision` | Positive integer, current persisted private revision. |
| `status` | Literal `draft`; independent of F4 run execution status. |
| `days` | Complete schedule in F6's date/stop/item shape; no costs inside stops. |
| `selectedPlaceIds`, `originalPinnedPlaceIds` | Confirmed source-ID arrays, unchanged by later manual edits. |
| `removedPinnedPlaceIds` | Distinct original pins explicitly removed by the owner; initially empty. |
| `costSummary` | Object with memberCosts (`memberId`, integer totalVnd), integer groupTotalVnd and calculatedAt UTC timestamp; or null if costs cannot currently be calculated. |
| `validation` | `not_checked`, `valid` or `invalid`, evaluated for this revision; advisory until final Save. |
| `violations` | Array of current known rule/code/path/message entries; empty is not proof that Save will pass. |
| `warning` | Null or F4's red-warning object with severity/code/message. |

Recompute costs in code against current catalog prices, never model text.
Include all trip members, including zero-cost members. A null costSummary shows
an explicit unavailable state, not zero spending. Show applicable caps and group
total from authoritative data; never ask the browser to determine compliance.
The warning retains its execution-history meaning even after manual edits.

After the first Save, the draft routes return `409` without draft content and
direct the owner to the saved schedule/F8. They never reopen pre-Save privacy as
a separate editable copy of the same shared schedule.

### `PUT /schedules/{scheduleId}/draft` — Update draft

Request fields: expectedRevision (positive integer), days (complete F6 schedule
shape), and removedPinnedPlaceIds (required array, possibly empty).

- Allow edits to times, ordering and item/quantity allocations within F6's
  structural limits. Place IDs remain within confirmed selectedPlaceIds. Adding
  a previously removed/unproposed candidate requires a new run in this flow.
- The UI requires explicit confirmation before removing an original pin. The
  request's removedPinnedPlaceIds is the complete set of original pins absent
  from days. Reject missing/extraneous/duplicate acknowledgments with `400`.
  Readding a pin removes its acknowledgment. Never permit the model or a group
  manager to issue this action as though they were the owner.
- Store valid request shape privately even if it violates opening hours, travel,
  budget or rain checks; present known violations. Do not silently repair input.
  Invalid shape/types return `400`; exceeding F6 structural limits returns `422`.
  Incomplete form edits stay local until they form a structurally valid request.
- Atomically compare expectedRevision. A stale revision returns `409` with
  currentRevision, with no partial update. Preserve local edits for explicit
  recovery; do not use last-write-wins.
- A successful changed update increments revision once and returns `200` with
  the draft envelope. Identical content at the current revision is a no-op.
  A stale retry returns `409`; reload instead of silently applying it again.
- Update draft does not restart a model, reset run limits, mark the schedule
  saved, emit group notifications or make the draft visible to another account.
- Use the F6 256 KiB body limit (`413`). Enforce at most 12 private updates per
  schedule per minute (`429`); this is a proposed F5 bound, not extra model calls.

This route writes private draft storage, not F6's validated saved day/stop/item
rows. Costs/validation are advisory outputs. If a required source is unavailable,
retain a structurally accepted draft with costSummary null and validation
not_checked; distinguish this from failure to persist the draft itself (`503`).

### Gate 2: Save

Reuse `POST /schedules/{scheduleId}/save` and its complete revision/days body,
statuses, limits and V1–V5 behavior from F6. Do not add a second publish API.

- The UI first persists any pending edits through Update draft, then explicitly
  submits Save with the returned revision and exactly those persisted days.
  Update draft alone is never the second confirmation.
- A lifecycle guard verifies accepted candidate confirmation, ownership, current
  membership, selection/pin acknowledgment and exact current draft content.
  Missing confirmation or content/revision mismatch returns `409`. This is an
  explicit F5 integration constraint to reconcile with F6 before implementation;
  it is not a new V1–V5 rule or a change to F6's existing saved-retry behavior.
- F6 validates final content against current trusted data even if an earlier
  preview was valid. No successful preview can authorize Save on its own.
- First successful Save returns F6's `201`, existing scheduleId, revision and
  computed member/group totals. Publish atomically after validation commits.
- Retry the exact successfully saved revision/body through F6: `200`, the same
  scheduleId and no duplicate shared row. Check this saved-retry path before
  treating a request as an attempt to edit a closed private draft.
- Invalid Save returns F6's rule violations, leaves the current private draft
  available for correction and shares nothing. Source/permission failures also
  leave it unsaved. There is no leader override or forced-save parameter.
- In individual mode, Save retains personal visibility; it never assigns a group
  from whatever happens to be selected in the session at Save time.

### Limit warnings and retry behavior

A red warning means F4 stopped at an execution limit, not that validation passed.
Only a usable, confirmed schedule may enter private review. Its owner can edit it
and Save if all final checks pass; a warning neither automatically publishes it
nor permanently forbids a later valid manual result. Keep the warning visible.
Candidate-only or failed results cannot jump to Save. Do not restart model work
as a side effect of refresh, Update draft, Save or an automatic retry.

## Data

- Private draft: schedule ID, source run ID, owner, bound group/budget mode,
  current revision, schedule JSON and explicit pin-removal acknowledgments.
- Confirmed candidate/pin sets stay bound to the run; manual acknowledgments
  do not rewrite the original agent input or evidence.
- Retain original run warning/limit metadata and confirmation timestamp as
  history. They do not grant access or substitute for current validation.
- Reuse F6's schedule identity/saved revision and atomic publication. Separate
  private-draft storage from validated saved schedule rows; F8 handles later
  shared working copies. Do not expose private content through group aggregates.
- Suggested cost/validation results identify the private revision they describe;
  they are never authoritative stored prices or budget settings.

## Errors

Use RFC 9457 application/problem+json. Project-required fields are type, title,
status, safe nonempty detail and instance; RFC 9457 does not mandate all of them.
HTTP/body statuses agree. Validation includes errors keyed by field; lifecycle
conflicts use a stable code and currentRevision where applicable. Clients/tests
match type/status/code/keys, not exact prose. Never leak another draft, exception,
secret, raw provider output or private account data.

| Condition on F5 private-draft routes | Status | Type under `urn:travel-planner:problem:` |
| --- | --- | --- |
| Malformed body/query, invalid acknowledgment, forbidden candidate or field | 400 | `invalid-request` |
| Missing session | 401 | `authentication-required` |
| Owner no longer in bound group | 403 | `group-access-denied` |
| Invalid CSRF/Origin | 403 | `csrf-validation-failed` |
| Unknown draft or nonowner caller | 404 | `draft-not-found` |
| Revision conflict, already saved, or unmet lifecycle gate | 409 | `draft-state-conflict` |
| Request over 256 KiB | 413 | `request-too-large` |
| Wrong mutation media type | 415 | `unsupported-media-type` |
| Structural limits exceeded | 422 | `schedule-limit-exceeded` |
| Private-update rate limit exceeded | 429 | `rate-limit-exceeded` |
| Draft persistence unavailable | 503 | `draft-store-unavailable` |
| Unexpected application failure | 500 | `internal-error` |

Conflict codes are revision-conflict, already-saved, confirmation-required and
draft-content-mismatch. F4 confirmation/provider errors and F6 Save violations
retain their documented statuses; their detailed Problem Details type mapping
must be reconciled in the corresponding API contracts before implementation.
Do not relabel an ordinary invalid Save as a successful private update.

## Acceptance

### AC1 — First gate cannot be bypassed (H1)

With a fake model, stop at candidate review. No schedule-generation call occurs
before accepted confirmation, including after refresh and direct requests.
Premature Save fails without shared rows. Test the ordinary 8–12 proposal and
selection down to one candidate, plus empty/duplicate/foreign/mismatched IDs.

### AC2 — Pin and removal guarantees

Pin one candidate and remove another. Generated output includes the pin and
excludes the removed ID. A violating model result is rejected/repaired within
F4 limits, not shown as successful. Impossible pins give an explicit failure;
the user must choose again in a new run. Repeated confirmation never regenerates.

### AC3 — Owner-only pre-Save access (R3)

Using owner, second member, group creator and outsider accounts, prove only the
owner can read/update a never-saved draft. Nonowners receive 404 via direct HTTP;
group lists/counts and F8 working-copy routes reveal no draft. Assert response
body/content type and no-store, not just UI hiding. Missing session returns 401.

### AC4 — Update draft stays private

Update times/items and reload: revision/content persist, spending comes from
backend prices, and the second account still sees nothing. A structurally valid
but outside-hours edit may be retained privately; Save rejects it with V2.
Malformed/oversized input changes nothing. A stale update returns 409 without
overwriting another tab's revision.

### AC5 — Intentional manual unpin

Removing an original pin requires explicit UI confirmation and the exact missing
pin set in the request. Missing/extra/duplicate acknowledgment returns 400.
Acknowledged removal persists without rewriting original pin history. The model
cannot use this manual path. Readding the pin clears its removal acknowledgment.

### AC6 — Review and final validation (H2/H3)

Show itinerary and every member's code-computed spending before Save. Persist
edits first; Save must match the latest revision/content. Inject current budget,
catalog or weather changes after preview: F6 uses current values and refuses any
violation. UI button state is not an authorization control. Failed Save leaves
the draft private and editable, without notifications or shared rows.

### AC7 — One successful Save, one shared schedule

First valid Save returns 201 and becomes visible to the group after commit.
Identical sequential and concurrent retries return the same saved identity, with
at most one creation result and one shared row. Each later retry returns 200.
Two different owners' runs yield independent schedules, never automatic merging.
Private Update draft after Save returns 409; subsequent collaboration uses F8.

### AC8 — Limits do not bypass gates

A candidate-stage limit never generates/shares a schedule. A usable confirmed
limit draft displays its red warning and known violations. The owner can correct
it manually, but Save fails until all checks pass. Successful manual correction
does not erase run-limit history. No model calls restart on read/update/Save.

### AC9 — Identity, CSRF and safe failures

Cover every F5 error type with HTTP/body status, type, required extensions and
content-type assertions. Use fake persistence exceptions/outages for 500/503;
no debug endpoint. Cross-group selection, forged identity/cost fields and invalid
CSRF cannot change permissions or money. Assert state remains private on failure.

## Constraints

- Use the declared stack/architecture and existing repository check commands.
  No dependency installation or database migration is authorized by this spec.
- Keep lifecycle/selection rules server-side, transport details in WebApi and
  private/saved persistence in Infrastructure; do not trust frontend-only gates.
- Use fixed catalog/time/weather fixtures and controlled fake model/store behavior
  in tests; no real provider calls or production secrets.
- Before implementation, reconcile F4's schedule identity/revision response and
  F6's draft-content guard in reviewed contracts. Existing specs/tests are not
  silently changed here; the F4 universal menu-count follow-up remains separate.
- This document describes proposed behavior, not implemented endpoints, executed
  tests, successful CI or a completed deployment.
