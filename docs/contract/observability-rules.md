# Observability rules

Status: draft · Owner: Nhan · Feature: F9

Shared business/integration rules, not an additional endpoint contract. Deployment,
collector/vendor choice and a live alert exercise remain future work.

## Logs and traces

Structured events contain level, UTC time, service, eventName and correlation ID.
Record actual lifecycle, model/tool start/end, schema failures, repairs, execution
limits, final validation, report creation and failure events. Every model call,
tool attempt, repair and final backend validator has an identifiable step/span
with start/end, duration and outcome; tool attempts include name and structure
validity. Invalid inputs record safe field/code diagnostics rather than raw text.

F4 validated arguments/results contain permitted travel data and run-scoped aliases.
No keys, session/invitation tokens, names/emails or direct account/group identifiers
enter model/prompt exports. Sanitize before persistence/export, including exceptions;
do not log generic bodies or raw provider output. Report descriptions do not become
model input. Spans prove execution, not successful validation or Save.

Separate human pause from active time. Link phase traces and later Save/report roots
without keeping one HTTP request open for a human. Model steps include provider/model,
available token usage, retry/error outcomes and cost provenance (currency/rate source/
version, measured versus estimated). Unknown usage/cost is null with a reason, not 0;
include known chargeable retries/failures.

## Dashboard

Provide read-only operations access, documented in ACCESS.md without secrets.
Label production/test/exercise data. Do not use high-cardinality member/run/report
IDs as metric labels; keep them in logs/traces.

| Panel | Definition |
| --- | --- |
| Plans/hour | First successful Saves per mode/hour, excluding exact retries; show agent starts/completions/failures separately |
| Agent p50/p90 | Active seconds of ended runs with success/failure sample counts; show request-open-to-Save wall time separately |
| Tool structure rate | Schema-valid attempts/all attempts, with counts and explicit no-data when empty |
| Repairs | Actual repair-round counts/distribution and limit termination |
| Blocked violations | Blocked attempts by V1–V5, distinct from the number of violations |
| Execution stops | TOOL_CALL_LIMIT, TIME_LIMIT, REPAIR_LIMIT counts |
| Model failures | Error/timeout rates and retries with bounded provider/model labels |
| Spend | Known costs/unknown counts versus operational model cap for the same currency/period, never trip budgets |

Final percentile aggregation policy needs implementation review; do not compare
unlike sample populations. This feature does not itself introduce billing enforcement.

## SLO and alert

At least 90% of ended agent runs must yield a usable, schema-valid,
validator-passing draft within 60 active seconds. This measures agent service
completion, not human review or Save duration.

Evaluate each minute over the previous rolling hour by endedAt. Include all ended
production runs (successful, failed, limit-reached, abandoned) in the denominator.
Only successful validator-passing drafts within <=60 active seconds count as good;
limit-warning/failed results do not become good because of later manual correction.
Human confirmation wait is excluded from active duration.

Pending human confirmation is not a completed success. Proposed integration with
F4 marks abandonment after 24 hours without continuation; this lifecycle addition
needs joint review and must not reset limits. Fewer than 10 ended runs means
insufficient-data, not 100% healthy.

Fire below 90% with sufficient data; resolve at >=90% with sufficient data. A
subsequently insufficient window is unknown, preserving history rather than
inventing recovery. Persist window, good/total counts, ratio, state transitions
and notification/delivery outcome.

Before claiming PA5 evidence, an authorized controlled exercise must actually fire
the alert and retain matching log/history/notification timestamps. Label exercise
traffic/environment; do not fabricate a production incident, silently lower the
target or substitute unit-test output for live evidence. No public debug API is added.
