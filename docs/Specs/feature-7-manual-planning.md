# F7 - Manual itinerary planning

Status: draft for continued review · Owner: Nhan · Feature of: AI Travel Planner

This revision carries the reviewed Vietnamese structure and concise acceptance wording into English. It does not claim implementation or completed tests; wire/integration proposals remain identified in Decisions / Open Questions.

## Goal

Let a member build an individual or group itinerary without a model while using the same catalog, backend costs and final validator as agent mode.

## Out of scope

Model suggestions/automatic routes/repairs, invented IDs/prices, editing caps inside the itinerary editor, pre-Save collaboration, or performing the real comparison experiment in this specification task.

## Flow

Happy path:

1. The member selects Manual, dates, daily window, starting place and budget mode.
2. The backend creates a private context-bound draft with empty stop arrays.
3. The member finds eligible F1 places and adds them to trip dates.
4. The member sets visit times and selects item quantities for specific members.
5. The member moves stops without automatic time changes and privately updates the draft.
6. The member reviews and Saves through F6; valid content commits and is visible according to its mode.

## Contract

- [POST /schedules/manual-drafts](../contract/endpoints/f7-create-manual-draft.md)
- [GET /schedules/{scheduleId}/draft](../contract/endpoints/f5-get-draft.md)
- [PUT /schedules/{scheduleId}/draft](../contract/endpoints/f5-update-draft.md)
- [POST /schedules/{scheduleId}/save](../contract/endpoints/f6-save-schedule.md)

Each operation has one Request / Responses / Errors / Lists / Retries / Versions document. Shared or externally owned operations are referenced rather than redefined here. [Shared schemas and business rules](../contract/shared-schemas.md) apply.

## Data

Reuse schedule identity/revision with manual origin, null run association, owner,
bound trusted budget context and partial private JSON. Keep empty arrays/null
private values outside validated saved schedule rows. Source IDs, prices/hours,
motorbike matrix and weather policy are shared with agent mode, not a separate
simplified catalog. Persist planning correlation/system events for comparison;
client prices and model totals never become monetary authority. Store order as
edited and preserve times/items on moves. Incomplete, complete and validator-valid
are distinct; unknown prices are unavailable, not a zero-cost valid estimate.

These describe storage responsibility/invariants, not proof that the current schema already supports them. Migrations/dependencies require the repository approval process.

## Errors

| Condition | User-visible outcome | System behavior |
| --- | --- | --- |
| Incomplete private form | Resume work with blockers | Persist permitted incomplete drafts privately, never treat as Save-valid |
| New ineligible place/foreign allocation | Correct selection | Reject without replacing prior content/revision |
| Invalid order/opening/travel/cost/rain | Visible correction needed | No silent reschedule or final-validation bypass |
| Concurrent stale edit | Reload/reapply | 409 without lost accepted write |
| Missing price/reference data | Unavailable/not checked | Do not report free/valid; final Save fails closed |
| Store failure | Safe retry | Preserve committed content; no publication |

Exact bodies/headers/status/type or CLI exit semantics belong to the linked operation contracts. Do not invent a conflicting error policy here.

## Acceptance

Each criterion states an observable pass/fail condition. A failure means the feature is not yet accepted, not permission to waive a requirement. These are not claims of executed tests. Example labels/amounts are controlled examples rather than real-world venue verification.

### AC1 - Manual creates no fake agent run

A creates a one-day manual draft and gets 201, creationMode=manual, runId=null, revision 1 and an empty stop array. There is no model call or fabricated confirmation; group mode binds A active group, while individual mode stays personal.

### AC2 - Same catalog and eligibility

The same place/item uses the same source ID and 60000 VND price in both agent and manual catalogs. Directly adding a place missing hours is rejected without changing prior content/revision; an otherwise eligible one-item zero-entry place is selectable.

### AC3 - Moving does not reschedule

With A 09:00-10:00 and B 10:30-11:00, moving B before A and updating preserves B/A order and unchanged times/items. The UI reports the conflict rather than silently sorting it away; an invalid chronological schedule cannot be published.

### AC4 - Allocations belong to specific members

A 60000 VND item selected twice for A and once for B costs A=120000, B=60000, total=180000. Selecting it only once for A gives B=0,total=60000; no automatic item for B or duplicate admission charge.

### AC5 - Incomplete stays private and unsavable

A draft with null time or empty items can be updated/reloaded with the same content and incomplete status; another member cannot read it. Save of that incomplete content is rejected without a shared schedule; completion plus all validation rules is required.

### AC6 - No manual exemption from V1-V5

Identical content/trusted data produces the same agent/manual violations: closed hours V2, gap 5 where 20 is required V3, lowest-cap excess V4, outdoor rain 61% V5. Invalid content is never shared merely because its origin is manual.

### AC7 - No lost revision or duplicate plan

Two changed updates at one expectedRevision apply only one, with the other returning 409. Identical valid Save retries retain one scheduleId/shared schedule; after Save, private updates are refused and F8 is the edit path.

### AC8 - Unavailable does not mean free/valid

If a selected price cannot be read, summary is unavailable, not 0 or valid. Persistence failure leaves the prior revision intact; neither loses committed work nor shares content without final validation.

### AC9 - Wall time includes waiting, failures and resume

A request opened at 10:00, rejected Save at 10:01:30, refresh at 10:02 and first successful Save at 10:03 has elapsed 180 seconds. Save retries do not create another completion; a session without Save is incomplete, not duration 0.

## Constraints

Use existing stack/layers and fixed test data/clocks/failures without live providers. Production uses accepted shared data. Do not invent times/free items to enable Save, reset measurement on refresh or present partial estimates as complete. Measurement hooks are not evidence of a completed ten-request experiment.

Do not assert compatibility with the current database without checking it. Do not weaken assertions or validator rules for green checks. Behavior changes require contract review before tests/code. No automatic commit, push, PR, protection change, migration execution or deployment is authorized by this documentation revision.

## Dependencies / Integration

| Dependency | Responsibility and boundary |
| --- | --- |
| F1 | Same source eligibility/menu/hours/matrix, minimum one item and no double ticket charge. |
| F2/F3 | Session/current active membership/caps. Not-ready groups may prepare privately but cannot pass final budget validation. |
| F5/F6 | Shared owner/private lifecycle with manual partial schema distinct from complete Save input; unchanged V1-V5. |
| F8/F9 | Saved-only collaboration; server session correlation/wall time/edit events for later comparison. |

## Decisions / Open Questions

| State | Decision or unresolved item |
| --- | --- |
| Selected | Individual/group mode, move without rescheduling, explicit per-member allocations, incomplete private persistence. |
| Integration review | Mode-aware private schema and F6 origin/content/window/order guards; manual exemption applies to agent confirmation only. |
| Open | Owner draft discovery after a lost creation response; departure-leg validation is not yet defined by F6. |
| Wire proposals | isPartial cost label, exact blocker schema and final context-validation error mappings remain review items. |

Proposals are not completed implementation or automatically approved changes to another feature. Resolve pending items before relying on them in executable contracts.
