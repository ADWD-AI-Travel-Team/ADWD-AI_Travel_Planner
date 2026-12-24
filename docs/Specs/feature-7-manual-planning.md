# F7 - Manual itinerary planning

Status: draft for continued review · Owner: Nhan · Feature of: AI Travel Planner

This revision carries the reviewed Vietnamese structure and concise acceptance wording into English. It does not claim implementation or completed tests; wire/integration proposals remain identified in Decisions / Open Questions.

## Goal

Let a member build a group itinerary without a model while using the same catalog, backend costs and final validator as agent mode. A solo itinerary uses a one-member group.

## Out of scope

Model suggestions/automatic routes/repairs, invented IDs/prices, editing caps inside the itinerary editor, pre-Save collaboration, or performing the real comparison experiment in this specification task.

## Flow

Happy path:

1. The member opens **Plan a trip** and first picks a mode: **Agent** or **Manual**. Both modes then use the same group picker.
2. The member selects an active group they belong to. The group must have its total and every current member's cap configured. The member list, caps and group total are read from the group, not entered again in the planner: every member of the group takes part in the plan.
3. In **Manual** mode the member first sees what already exists: plans already saved to the group and the member's own private drafts. They can open one of those, or start a new plan.
4. Starting a new plan, the member chooses the trip dates (1-7 days), the daily window and the starting place. A solo trip uses a one-member group.
5. The backend creates a private context-bound draft with empty stop arrays and binds the selected group to this plan.
6. Only after the dates exist does the member add eligible F1 places to those days, set visit times and select item quantities for specific members.
7. The member moves stops without automatic time changes and privately updates the draft.
8. The member reviews and Saves through F6; valid content commits and is visible to the members of its bound group.

A group may be reused for multiple agent or manual plans. Each plan receives a distinct planning session and draft bound to the selected group.

## Contract

Detailed contracts are in [`docs/contract/feature-7/`](../contract/feature-7/README.md).

Operations:

- POST /schedules/manual-drafts
- GET /schedules/{scheduleId}/draft
- GET /schedules/{scheduleId}/context
- PUT /schedules/{scheduleId}/draft
- POST /schedules/{scheduleId}/save
- GET /planner (list) - the manual entry screen that shows saved plans and the member's own drafts before creating a new plan.

## Data

Reuse schedule identity/revision with manual origin, null run association, owner,
required bound-group context, and partial private JSON. Keep empty arrays/null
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
| Missing group total or member cap | Finish group budget setup | Return `422 budget-not-configured` before creating a draft; do not invent a budget |
| New ineligible place/foreign allocation | Correct selection | Reject without replacing prior content/revision |
| Invalid order/opening/travel/cost/rain | Visible correction needed | No silent reschedule or final-validation bypass |
| Concurrent stale edit | Reload/reapply | 409 without lost accepted write |
| Missing price/reference data | Unavailable/not checked | Do not report free/valid; final Save fails closed |
| Store failure | Safe retry | Preserve committed content; no publication |

Detailed request/response contracts and final error mappings are deferred. Existing behavioral requirements in this specification remain in force; do not invent conflicting semantics.

## Acceptance

Each criterion states an observable pass/fail condition. A failure means the feature is not yet accepted, not permission to waive a requirement. These are not claims of executed tests. Example labels/amounts are controlled examples rather than real-world venue verification.

### AC1 - Manual creates no fake agent run

A selects a ready 600000 VND one-member group with their cap configured and creates a one-day manual draft. They get 201, creationMode=manual, runId=null, revision 1 and an empty stop array. There is no model call or fabricated confirmation; the plan is bound to the selected group. They may use the same group for another distinct plan.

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

### AC10 - Unconfigured group is rejected before draft creation

Given the active group total is unset or any current member cap is null,
when the member requests a manual plan,
then the API returns `422 budget-not-configured` and creates no planning
session or private draft.

## Constraints

Use existing stack/layers and fixed test data/clocks/failures without live providers. Production uses accepted shared data. Do not invent times/free items to enable Save, reset measurement on refresh or present partial estimates as complete. Measurement hooks are not evidence of a completed ten-request experiment.

Do not assert compatibility with the current database without checking it. Do not weaken assertions or validator rules for green checks. Behavior changes require contract review before tests/code. No automatic commit, push, PR, protection change, migration execution or deployment is authorized by this documentation revision.

## Dependencies / Integration

| Dependency | Responsibility and boundary |
| --- | --- |
| F1 | Same source eligibility/menu/hours/matrix, minimum one item and no double ticket charge. |
| F2/F3 | Session/current group membership/caps. A one-member group is valid after its creator configures both total and cap; an unready group cannot start a plan. |
| F5/F6 | Shared owner/private lifecycle with manual partial schema distinct from complete Save input; unchanged V1-V5. |
| F8/F9 | Saved-only collaboration; server session correlation/wall time/edit events for later comparison. |

## Decisions / Open Questions

| State | Decision or unresolved item |
| --- | --- |
| Selected | Mode is chosen first on Plan a trip (Agent or Manual), then the group; group-only mode, group reuse across plans (including solo plans), move without rescheduling, explicit per-member allocations, incomplete private persistence. |
| Selected | Existing work is offered before creating: saved plans of the group and the member's own private drafts are listed with date, day count and revision, and one can be opened instead of starting new. |
| Selected | Days are chosen before places: the place picker is disabled until the trip dates exist, and every added place goes into one of those days. |
| Selected | Members are read from the group (names, caps, lowest cap); the planner does not add or remove members, because every group member takes part. A missing cap blocks starting (AC10). |
| Integration review | Group-bound private schema and F6 origin/content/window/order guards; manual exemption applies to agent confirmation only. |
| Open | Owner draft discovery after a lost creation response; departure-leg validation is not yet defined by F6. |
| Wire proposals | isPartial cost label, exact blocker schema and final context-validation error mappings remain review items. |

Proposals are not completed implementation or automatically approved changes to another feature. Resolve pending items before relying on them in executable contracts.
