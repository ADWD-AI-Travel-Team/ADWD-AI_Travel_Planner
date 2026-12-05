# Feature contract review index

Status: draft for continued review | Owner: Nhan

## Scope and authority

This working set carries the Vietnamese review structure into English: one HTTP operation per contract, with Request / Responses / Errors / Lists / Retries / Versions. CLI commands use the same headings but explicitly explain HTTP-only items as not applicable.

This is not a claim that the new endpoints exist or that the current PA2 app already follows them. The existing [PA2 GET /places contract](get-places.md), code and executable tests remain unchanged. [Places migration decisions](places-api-migration.md) identify the deliberate future transition. Preserve the pa2 tag/history.

F4 candidate confirmation and F6 Save are referenced dependencies. Their operation drafts record proposed type/handoff/lifecycle details for joint review, not silent edits to those feature specifications. Shared schemas avoid multiple competing definitions.

## Shared references

- [Resource schemas, HTTP conventions and business rules](shared-schemas.md)
- [Logs, metrics, SLO and alert rules](observability-rules.md)
- [CLI/evaluation integration rules](evaluation-rules.md)
- [PA2-to-F1 migration record](places-api-migration.md)

## HTTP operations

| Feature ownership | Operation |
| --- | --- |
| F1 | [GET /places](endpoints/f1-get-places.md) |
| F1 | [GET /places/filters](endpoints/f1-get-place-filters.md) |
| F1 | [GET /places/{placeId}](endpoints/f1-get-place-detail.md) |
| F3 | [POST /groups](endpoints/f3-create-group.md) |
| F3 | [GET /groups](endpoints/f3-list-groups.md) |
| F3 | [GET /groups/{groupId}](endpoints/f3-group-detail.md) |
| F3 | [PUT /groups/{groupId}/budget](endpoints/f3-update-group-budget.md) |
| F3 | [PUT /groups/{groupId}/members/{memberId}/cap](endpoints/f3-update-own-cap.md) |
| F3 | [POST /groups/{groupId}/invitations](endpoints/f3-create-invitation.md) |
| F3 | [DELETE /groups/{groupId}/invitations/current](endpoints/f3-revoke-invitation.md) |
| F3 | [POST /group-invitations/accept](endpoints/f3-accept-invitation.md) |
| F3 | [GET /me/active-group](endpoints/f3-get-active-group.md) |
| F3 | [PUT /me/active-group](endpoints/f3-set-active-group.md) |
| F5/F7 shared | [GET /schedules/{scheduleId}/draft](endpoints/f5-get-draft.md) |
| F5/F7 shared | [PUT /schedules/{scheduleId}/draft](endpoints/f5-update-draft.md) |
| F4 reused by F5 | [POST /agent/runs/{runId}/candidate-confirmations](endpoints/f4-confirm-candidates.md) |
| F6 reused by F5/F7/F8 | [POST /schedules/{scheduleId}/save](endpoints/f6-save-schedule.md) |
| F7 | [POST /schedules/manual-drafts](endpoints/f7-create-manual-draft.md) |
| F9 | [POST /schedules/{scheduleId}/problem-reports](endpoints/f9-create-problem-report.md) |
| F9 | [GET /problem-reports/{reportId}](endpoints/f9-get-problem-report.md) |
| F9 | [GET /schedules/{scheduleId}/problem-reports](endpoints/f9-list-problem-reports.md) |
| F9 | [GET /planning-sessions/{id}/events](endpoints/f9-session-events.md) |
| F9 | [GET /agent/runs/{runId}/events](endpoints/f9-run-events.md) |
| F9 | [POST /planning-sessions](endpoints/f9-open-planning-session.md) |

## CLI operations

- [Agent command](endpoints/f11-run-agent.md)
- [Evaluation command](endpoints/f11-run-eval.md)

## Feature specs

- [F1](../Specs/feature-1-places-search-and-details.md)
- [F3](../Specs/feature-3-groups-invitations-and-budgets.md)
- [F5](../Specs/feature-5-human-confirmations-and-private-drafts.md)
- [F7](../Specs/feature-7-manual-planning.md)
- [F9](../Specs/feature-9-problem-reports-and-observability.md)
- [F11](../Specs/feature-11-agent-cli-and-evaluation-gate.md)

## Decisions still open

- Exact Photo fields, priceLevels object representation, manual cost isPartial and origin discriminator are wire proposals completing earlier semantic requirements.
- Complete event-specific payload, warning/blocker/cost schemas and F4 schedule identity/revision handoff need joint review.
- Detailed new F4/F6 problem-type mappings and draft-store read failures are proposed contracts, not current implementation facts.
- Unsupported Accept/406 behavior and maximum members per group are not finalized; do not invent server behavior to fill them.
- F4 universal 3-8 menu wording still needs the PO attraction minimum-one exception. F6 origin/content/window/order guards and starting-place departure-leg policy need reconciliation.
- F4/F7 planning-session linkage and F9 24-hour abandonment/operations provisioning require review before implementation.
- Official evaluator/dev schemas/weather, batch confirmation protocol, native report mapping, runtimes, paid CI approval and live evidence remain pending for F11.

## Review and implementation boundary

These draft decisions can be edited during continued review. Once behavior changes are adopted, update the appropriate contract first, then tests and code in traceable changes. Do not weaken existing assertions, validators or official evaluator/data for green checks. No dependency, migration, workflow, branch-protection, provider call or deployment change is authorized by these documents.
