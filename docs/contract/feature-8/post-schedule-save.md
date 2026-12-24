# Contract Feature 8 - `POST /schedules/{scheduleId}/save` under collaboration

> Shared conventions: [`README.md`](README.md).
> Base Save contract (wire shape, V1–V5, idempotency): [`../feature-7/post-schedule-save.md`](../feature-7/post-schedule-save.md).
> Source rules: [`docs/Specs/feature-6-backend-validator.md`](../../Specs/feature-6-backend-validator.md).

Status: existing F6 endpoint; the F8 coordination rules below are a proposal
for team review. This file does **not** redefine the Save request/response shape
or weaken V1–V5.

## F8 rules on the existing Save endpoint

1. **Owner-only publication.** Only the schedule owner, still a current member
   of the bound group, may publish. A collaborator calling Save gets
   `403 not-schedule-owner` without changing saved or working state. A leader
   has no special Save privilege; owner removal does not transfer ownership
   (AC15).
2. **Exact persisted revision.** Save submits the exact persisted latest working
   revision and content; it is not an alternative draft-update operation. A
   stale `revision` gets `409 revision-conflict`; content differing from the
   persisted current revision gets `409 draft-changed` with the current
   revision. Working edits that committed while Save was validating make the
   older Save conflict (AC16).
3. **Publication gate.** F6 validates that exact revision against trusted
   catalog/menu/hours/matrix/weather/budget/membership data and V1–V5, plus the
   persisted origin/context/selection and owner pin-removal acknowledgment
   rules. A violation returns `422 invalid-schedule` with the rule-specific
   issues; the previous `savedRevision` stays group-visible and the accepted
   working copy remains available for correction (AC9).
4. **Monotonic revision.** Saving advances `savedRevision` to the validated
   `currentRevision` only. It never increments or resets the content revision:
   save at 4, working edit to 5, save at 5, next edit becomes 6 (AC11). If a
   working edit commits after Save, the saved version stays visible and the
   later revision remains unsaved (AC16).
5. **Status codes.** First successful Save of a schedule returns `201`; a later
   changed F8 revision returns `200`; an exact `Idempotency-Key` replay returns
   the original recorded result without another publication or completion event.
6. **Failure isolation.** A failed Save leaves both the last group-visible
   saved content and the working copy/receipts unchanged. Ordinary group views
   never show an invalid working copy as the saved schedule.

## Errors specific to F8 coordination

All other errors are listed in
[`../feature-7/post-schedule-save.md`](../feature-7/post-schedule-save.md).

| `code` | Status | Condition |
| --- | --- | --- |
| `not-schedule-owner` | 403 | Caller is a current member but not the schedule owner |
| `working-copy-conflict` | 409 | Optional F8 alias when a newer working revision exists while the owner reviews; if used, must carry `currentRevision` and the latest authorized working snapshot |
| `draft-changed` | 409 | Submitted body is not the persisted working revision (existing in `ScheduleSave`) |
| `invalid-schedule` | 422 | V1–V5 or context/pin guard failure; prior saved version remains visible |

> Review item: whether to keep F6's existing `revision-conflict` / `draft-changed`
> codes for Save or add `working-copy-conflict` as the single conflict code for
> both PUT and Save. Do not ship two conflicting codes for the same condition.

## Related acceptance criteria

- AC9 (H3): F6 remains the sole publication gate and revalidates the latest working revision.
- AC11, AC16: serial order of edit and Save decides the outcome; no partial publication.
- AC15: nonowner publication and unacknowledged pin removal are rejected.
