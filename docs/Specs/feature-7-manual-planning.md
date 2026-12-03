# Manual itinerary planning

Status: proposed for team review after design approval · Owner: team · Feature: F7, AI Travel Planner

## Goal

Let a signed-in member build an individual or group itinerary without a model:
choose places, drag/drop stops, set visit times and allocate menu items/tickets.
Use the same catalog, deterministic costs and final backend validator as agent
mode, so a saved manual plan has the same safety requirements.

## Scope

### In

- Create a manual draft from trip dates, daily window, starting place and budget
  mode; group mode uses F3's active group and authoritative budget settings.
- Select eligible catalog places and allocate menu items by member and quantity.
- Reorder stops within/across trip dates using drag/drop and accessible move
  controls; manually edit times without silent rescheduling.
- Keep incomplete drafts private and reloadable; show cost/validation feedback.
- Explicit Save through F6, with the same V1–V5 rules and duplicate-Save behavior.
- System-event instrumentation needed for the PA5 agent/manual comparison.

### Out

- Model suggestions, scoring, generation, automatic route optimization or repair.
- Invented places/items, caller-entered prices or bypasses for missing data.
- Editing group caps/total in the itinerary editor; use F3 for those operations.
- Shared editing before Save, voting or merging drafts; later collaboration is F8.
- Running the ten-request comparison or claiming measured performance now.

## Flow

1. The member chooses Manual and enters trip context. For group mode, the UI
   displays the active group, total, caps and any missing-budget warning.
2. Create a private manual draft with the selected dates and empty stop arrays.
3. Search the F1 catalog and add a planning-eligible place to a date. Load its
   hours and menu; do not preselect paid items or silently allocate to everyone.
4. Set start/end times, select items and assign quantities to specific members.
   The same item can be allocated independently to different members.
5. Drag/drop stops or use move controls. Their order/date changes, but their
   clock times do not. Show ordering, overlap, opening and travel-gap warnings.
6. Choose Update draft to retain changes privately, even if incomplete. Display
   computed spending and actionable validation feedback where available.
7. Review the itinerary and each member's costs, then explicitly choose Save.
   Persist pending edits first; F6 validates the complete latest revision.
8. Only a successful Save shares a group schedule. Individual schedules remain
   personal. Failures preserve the private draft for correction.

## Contract

### Provenance and integration

Brief section 3 requires manual choice, drag/drop and menu selection using the
same data/validator as agent mode. Final F7 and PA5 criterion 2 require both
modes. PA5 criterion 4 requires system-log timing for ten paired requests.

The user approved individual/group support, reorder without automatic time
changes, explicit per-member item allocation and incomplete private persistence.
API names and representations below are team design proposals.

Reuse [F1](./feature-1-places-search-and-details.md) eligibility,
[F3](./feature-3-groups-invitations-and-budgets.md) budgets,
[F5](./feature-5-human-confirmations-and-private-drafts.md) private ownership,
and [F6](./feature-6-backend-validator.md) Save. Manual mode has no agent run,
8–12 candidate proposal, pin set or candidate-confirmation prerequisite. Do not
fabricate an agent confirmation or weaken that gate for agent-origin schedules.

F5 currently assumes runId, confirmed candidates and complete draft bodies.
Before implementation, reconcile it explicitly with a creationMode discriminator
and manual incomplete-draft schema. This document does not silently modify F5/F6.
Their common Save path must enforce origin-appropriate lifecycle rules.

### Authentication and transport

- F2 session authentication is required. Missing session returns `401` JSON
  Problem Details, not an HTML redirect. Mutations require its CSRF token and
  allowed-Origin checks (`403` with no writes on failure).
- Resolve identity and active group server-side. The draft owner alone can
  read/update before Save, including when another caller is the group creator.
  Nonowner private access returns nondisclosing `404`.
- JSON properties are case-sensitive. Reject unknown/duplicate properties,
  wrong types and malformed JSON with `400`; JSON bodies require
  application/json (`415` otherwise). No query parameters are accepted on manual
  creation/private-draft routes. Private responses use Cache-Control: no-store.
- Source IDs are opaque strings. Never accept owner/group identities, catalog
  prices, computed costs, caps, weather or travel data as authoritative inputs.
- Maximum body size is 256 KiB (`413`). Follow F5's 12 private updates per schedule
  per minute (`429`); do not install a new dependency merely to implement this.

### `POST /schedules/manual-drafts`

Request fields:

| Field | Rule |
| --- | --- |
| `dates` | 1–7 unique contiguous local dates, YYYY-MM-DD, in ascending order. |
| `dailyWindow` | startTime/endTime in HH:mm, same HCMC date, end later than start. |
| `startingPlaceId` | Known source catalog/matrix location ID; context, not an automatically inserted stop. |
| `budgetMode` | `individual` or `group`. |
| `personalBudgetVnd` | Required nonnegative integer, at most 1,000,000,000 in individual mode; explicit null in group mode. |

Return `201`, Location: /schedules/{scheduleId}/draft, and the private envelope.
Atomically record creationMode manual, owner, immutable initial trip context,
bound group when applicable, revision 1 and one empty stops array per date.
Individual budget is snapshotted into trusted draft context; group mode uses
current authoritative group settings. No caller-chosen groupId is accepted.

Group mode without a valid active membership returns `403`. Missing member caps
do not prevent preparing a private draft, but show the not-ready warning; final
Save remains blocked by F6's budget-not-configured violation. Starting a new
draft is not permission to override a cap. Switching active group later cannot
retarget the draft. An owner whose bound membership is no longer valid gets 403.

Creation is not idempotent. Do not automatically replay a timed-out POST; retain
an acknowledged ID for resume. A later contract must define owner draft discovery
before offering recovery from a completely lost creation response; do not claim
F3's group list already supplies private draft discovery.

### Manual private envelope and updates

Use F5's GET/PUT /schedules/{scheduleId}/draft, with these explicit mode-specific
extensions to be reconciled in the API contract before implementation:

- creationMode is manual, runId is null. Agent candidate/pin acknowledgment
  arrays are empty and cannot impose a confirmed-shortlist restriction here.
- Include scheduleId, revision, status draft, dates/dailyWindow/startingPlaceId,
  budgetMode, days, completeness, blockers, costSummary, validation and violations.
  Identity is server-held; returning context does not authorize changing it.
- days contains all configured dates exactly once, in context order. Each day's
  stops array may be empty and holds at most 12 stops. Each stop has a nonempty
  placeId, startTime/endTime (HH:mm or null), and items array (possibly empty).
- Items have itemId, memberId and integer quantity 1–99. Every allocation must
  reference the correct place's current menu and a current trip member. Repeated
  (itemId, memberId) pairs within a stop return 400; use quantity instead.
- In individual mode only the owner's memberId is permitted. In group mode do
  not infer allocations to other members. Zero-priced entries remain valid.
- PUT accepts expectedRevision and complete days only for manual mode; it does
  not accept pin acknowledgment, origin or context changes. A stale revision
  returns `409`/currentRevision with no partial write. Successful changed content
  increments revision once; identical current content is a no-op.
- Null times and empty item/day arrays are permitted only in private storage.
  Invalid non-null time syntax, foreign dates/allocations and unknown fields
  return 400. Excess structural bounds return 422. Numeric/time values are not
  silently clamped or corrected. Shape-valid but outside-hours/overlapping visits
  may persist privately, with warnings rather than automatic repair.
- A newly added place must pass F1 eligibility; direct API addition of an
  unknown/ineligible place returns 422 without writes. If an existing selected
  place/item becomes unavailable later, keep it identifiable for correction;
  flag it and prevent successful Save. Never substitute another place or price.
- After first Save, private-draft routes return 409, as F5 specifies. Use F8
  for later shared edits; do not make a second private copy of that schedule.

completeness is incomplete when there are empty dates, missing times, an end time
not later than its start or empty item selections; blockers list stable
code/path/message entries for these.
Otherwise it is complete, meaning structurally ready for final validation,
not necessarily valid. validation is not_checked, valid or invalid. Do not pass
incomplete/null-valued bodies into F6 as though they satisfied its request schema.

### Reordering, time and costs

- Persist stop array order from the editor. Dragging to another day changes its
  date placement but preserves times/items. The owner explicitly adjusts times.
- Save requires chronological order with no overlap, valid same-date start/end
  within the configured daily window, and sufficient inter-stop travel gaps.
  Report inconsistencies before Save; never sort by time to conceal a bad order.
- F6's same-day stops remain in force; source opening periods may carry over
  from the prior day as F1 describes. No new overnight-stop format is introduced.
- Use the same directional matrix and index resolution as agent mode. Opening
  notes/typical duration are guidance, not invented fixed travel/opening data.
- Starting place is trip context. F6 currently specifies travel checks between
  consecutive stops only; a departure-leg constraint must be separately reviewed
  before claiming the starting leg is validated. Do not invent a new V3 rule.
- Backend code computes sum(price × quantity) per member and then the group sum.
  Do not add ticketPriceVnd again when admission is already a menu item.
- costSummary is null if a selected price is unavailable; never silently count
  it as zero. Otherwise show all members, including zero totals, and whether
  the displayed amount is partial (incomplete draft) or structurally complete.
  A partial zero is not a successful budget check or a complete trip estimate.
- Preview feedback is advisory and tied to revision/current reference data.
  If required weather/catalog data is unavailable, show not_checked/unavailable;
  retain the private draft if persistence works. Save still fails closed under F6.

### Save and lifecycle

Use POST /schedules/{scheduleId}/save from F6. The UI persists pending edits,
then sends that revision and complete non-null F6 days. It must not serialize
incomplete fields as guessed times or free items just to enable Save.

Manual origin authorizes the absence of an agent confirmation, not absence of
human review or validation. Backend lifecycle guards enforce ownership, current
membership, the latest persisted content and manual context constraints. These
context/order guards require explicit contract reconciliation with F6 before
implementation; they are not silently added V1–V5 rules. Direct incomplete Save
requests fail F6's shape requirements without publication, even if UI was bypassed.

F6 uses the same catalog, code-only money calculation, current caps/total,
opening-hours rules, matrix and weather policy in both modes. No manual override
flag is accepted. First successful Save returns 201; an exact saved retry returns
200 with the same ID. Failed Save preserves the private draft; no group row or
notification is published before a successful atomic commit.

### Measurement hooks for PA5

- Both modes need a correlated planningSessionId, requestId and mode on system
  events. Starting a comparison request records request_opened when the user
  opens it, before manual selection/agent generation, not merely on draft creation.
- Record edit/update actions, validator-blocked Save attempts and the first
  successful Save with server timestamps. Keep failed attempts and user wait time
  in elapsed duration; refreshing/resuming must not reset the measurement start.
- Record user edits to agent schedules as well as manual actions. Save retries
  do not create another completion measurement. Do not expose names/emails in
  model logs; experiment operator identity is documented in the restricted/report
  context appropriate for the course rather than inserted into model arguments.
- F9/instrumentation contracts must define authenticated event ingestion and
  correlation before implementation. Browser-supplied durations/stopwatch notes
  are not the evidence source; do not report draft-create-to-Save as full timing.
- The later experiment uses ten paired requests, alternating first mode, recording
  operator/prior familiarity, raw event lines, blocked violations and edit counts.
  Report median(agent/manual), including a slower/high-edit agent case, honestly.
  This spec provides instrumentation requirements, not fabricated experiment data.

## Data

- Reuse the private schedule identity/revision model with creationMode manual,
  nullable run association, owner, bound budget context and persisted partial JSON.
- Keep incomplete private arrays/nulls outside F6's validated saved rows. Only
  successful Save publishes the fully validated content and code-computed costs.
- Use the same source IDs across modes. Do not copy a separate simplified catalog
  or substitute a fixture for the published shared data in the deployed feature.
- Store correlation metadata and system events for later measurement; never
  store client prices or model totals as budget authority.

## Errors

F5 private-route and F6 Save error conventions remain applicable. All errors use
application/problem+json, with project-required type/title/status/safe detail/
instance, HTTP/body status agreement and no secrets/exceptions. Validation adds
errors or violations with stable codes/paths; do not compare prose verbatim.

| Manual creation/update condition | Status | Proposed type under urn:travel-planner:problem: |
| --- | --- | --- |
| Malformed input, unsupported query, invalid allocation or wrong schema | 400 | invalid-request |
| No session | 401 | authentication-required |
| No valid active group, lost bound membership, invalid CSRF/Origin | 403 | group-access-denied or csrf-validation-failed, according to cause |
| Nonowner private read/update or unknown draft | 404 | draft-not-found |
| Unknown starting location at creation | 404 | starting-place-not-found |
| Stale revision, saved lifecycle or content mismatch | 409 | draft-state-conflict |
| Body too large | 413 | request-too-large |
| Wrong body media type | 415 | unsupported-media-type |
| Newly selected place unknown/ineligible | 422 | place-not-plannable |
| Invalid creation ranges/context | 422 | validation-failed |
| Excess draft structural limits | 422 | schedule-limit-exceeded |
| Private update rate limit | 429 | rate-limit-exceeded |
| Persistence unavailable | 503 | draft-store-unavailable |
| Unexpected application error | 500 | internal-error |

An incomplete draft is a successful private state, not a transport error.
Known V1–V5 failures at Save use F6's 422 schedule-validation response. F6's
data-source failures and malformed/incomplete Save statuses remain unchanged.

## Acceptance

### AC1 — Create individual/group drafts without an agent

Create each mode over HTTP. Assert 201/Location, private mode/context, revision 1,
null runId, empty dates' stop arrays and incomplete status. Group identity comes
from session; unknown starting location/no active membership fail appropriately.
No model call or fabricated candidate confirmation occurs.

### AC2 — Same catalog and eligibility

Choose the same source ID in agent/manual modes and assert identical menu/prices.
Reject direct addition of a place missing hours/menu/ticket data despite a forged
UI selection. Accept a PO-valid one-item/free-entry place; do not pad the menu.

### AC3 — Drag/drop without rescheduling

Move a stop within/across dates and through accessible controls. Reload and prove
the order/date changed while times/items did not. Show conflicts; do not silently
sort or adjust times. A nonchronological/impossible final schedule cannot Save.

### AC4 — Member allocations and costs

Allocate different quantities of one item to two members; assert exact integer
member/group totals, no multiplication by group size and no double admission fee.
Reject foreign member/item IDs, duplicate allocations and caller-entered prices.
Test zero prices, missing prices and clearly labeled partial estimates.

### AC5 — Persist incomplete work privately

Persist an empty day, null time or missing item list, reload and assert content,
revision, blockers and partial-state presentation. No other member/group creator
can read it. Incomplete direct Save fails without a saved row. Complete the draft
and prove it reaches the unchanged F6 request shape.

### AC6 — Same final validator in both modes

Run equivalent complete bodies through both creation modes and assert the same
V1–V5 results with controlled catalog/matrix/weather. Include unknown identifiers,
closed hours, insufficient travel, lowest-member-cap/group-total excess and rain.
Recheck current data after preview and edited content at Save. Manual origin
cannot bypass any rule or grant permission to use ineligible catalog entries.

### AC7 — Concurrency, Save and later editing

Concurrent updates at one revision do not overwrite silently; stale returns 409.
First valid Save publishes one schedule; exact sequential/concurrent retries
keep its identity and create no duplicate. Later private updates return 409;
shared edits follow F8. Failed Save retains the owner's draft and shares nothing.

### AC8 — Safe error and data-source behavior

Cover each proposed error type with status/body/content-type and relevant field
or rule assertions. Use fake exceptions/outages, not production calls. Missing
preview data is visible rather than zero cost or a false valid result. Verify
anonymous/nonowner/CSRF denial, state preservation and no leaked private content.

### AC9 — Honest measurement

With a fake clock/event sink, opening a request precedes drafting, edits and first
successful Save. Failed attempts and resume retain elapsed time; duplicate Save
does not create a second completion. Both modes correlate raw events to the same
comparison request. Do not label this instrumentation test a real ten-request
deployment experiment or claim the half-time objective has been achieved.

## Constraints

- Follow the existing stack/layers and repository check commands. No dependency
  installation, migration execution or live model/service call is authorized.
- Use deterministic data/clocks/fakes in tests. Production manual mode uses the
  accepted shared catalog and backend reference data, not a separate fixture.
- Before implementation, reconcile F5's manual/incomplete envelope and F6's
  origin/content/context guards; define F9 measurement ingestion separately.
  Existing specs/contracts/tests are not modified by this document.
- This is proposed specification work only: no executable tests, deployment,
  database persistence or comparison measurement is claimed completed.
