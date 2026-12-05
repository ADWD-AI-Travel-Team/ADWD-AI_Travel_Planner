# Shared CLI and evaluation rules

Status: draft · Owner: Nhan · Feature: F11

Integration rules for the two command contracts, not an HTTP endpoint. Exact
official formats remain pending verification; this document does not implement
scripts or prove provider/container compatibility.

## Official inputs and pending verification

Read the complete published travel-eval README, evaluator, schemas, data and
examples before claiming compatibility. Verify request IDs, required weather/
holiday files, plans/tool-log/failure records, timestamps, seconds/toolCalls and
the scorer command/report/exit semantics. The inspected workspace supplies PO
places/menu/matrix but has no located official evaluator/dev schema/weather bundle;
that observation does not claim the lecturer has not published them elsewhere.

Preserve evaluator, official data and dev requests byte-for-byte. Compare hashes
with a reviewed published baseline, not a newly generated baseline over edited
files. Keep team requests separate and do not hardcode answers by request ID.
Use supplied weather, not live forecasts, missing-data guesses, zero travel or
PA2 fixtures. Only the approved model host may need network access.

PA3 uses dev requests when available, otherwise at least five own requests on
shared data, including differing caps, closed days and outdoor stops. PA4 needs
at least ten own requests, including injection cases, each committed before its
intended handling change. Do not rewrite history or alter failing input for green.

## Shared execution and human-gate boundary

Use a .NET CLI host with shared Application/Domain agent/tools/cost/validation
logic and file/provider adapters. No browser, web server, migrations or production
database is required. Validate isolated file-context identities/budgets; never
accept model-supplied identity or turn the harness adapter into a web bypass.
Preserve F4's shared 2-repair/12-tool/90-active-second limits and F6's rules.

The exact noninteractive batch selection/confirmation protocol is pending the
official guide. Do not silently assume automatic confirmation is valid. Document
the evaluation-only policy before coding; no production auto-confirm flag,
synthetic human click, group Save or notification is authorized. Final batch
validation can use shared rules without publishing group schedules.

## Output and provenance

Produce fresh official-format plans.jsonl/tool-log.jsonl. Keep extra metadata in
a separate manifest rather than guessed official fields. Log actual attempted
calls/order/validated arguments/results/counters/repairs/durations, with F4/R5
sanitization. No keys, tokens, names/emails or raw account/group IDs in exports.
Never derive counters from model claims or reset timers between repair phases.

Record commit SHA/dirty state, input/evaluator/output hashes, provider/model/version,
runtime options, start/end and known usage/cost with currency/rate provenance.
Unknown usage/cost is unavailable, not 0; include known chargeable retries/failures.
Seed/temperature is configuration, not a promise of deterministic model output.

Agent exit 0 means a complete schema-valid batch artifact set, not eval success.
Operationally incomplete execution is nonzero with retained sanitized diagnostics.
Usable rule-invalid/limit drafts may be scored only in the official format, never
presented as validated/published or replaced with an old good plan. Exact partial/
failure record handling remains pending official schema review.

## Gate and CI

Run the unchanged official scorer with its documented arguments/default cap
interpretation. Propagate nonzero exits. If it exits 0 with an unacceptable report,
inspect its documented report and fail explicitly. Proposed baseline requires
request coverage and no official fixed-rule/count-log violations. Final field/policy
mapping remains open; do not invent a replacement formula or lower thresholds.
Structure >=80% and p90 <60s are grading targets, not automatically official
universal pass thresholds. Additional team thresholds require review.

Preserve the four existing quality scripts with fake, model-network-free tests.
Add a separate real-model eval job only after workflow approval. It generates
fresh artifacts at the checked-out commit and invokes the same local command.
No continue-on-error, `|| true`, cached-plan replay, green skip or stochastic retry
until success. Artifact handling must retain failures without hiding the exit.

Prefer full dev/team suites. A cost-driven PR subset needs exact cases/rationale
in PA4.md and full evaluation on the submission-tag commit as permitted. Avoid
triggers/path filters that leave a required result absent. Workflow presence
does not configure Required; a human selects the actual emitted name/source.
Red CI alone is not proof that merge is blocked.

Approve per-run/period spend before enabling paid model CI. Use protected backend
secrets; absent/exhausted credentials/budget fail visibly, not fake success. Forks
need a separately authorized trusted flow, not untrusted code with secrets via
pull_request_target. No credential setup or protection change occurs in this task.

For PA4 record three independent real runs at the same immutable commit/data/config,
all request pass/fail flips, min/max structure rate and p90, and cost per run.
Retain unfavorable runs rather than cherry-pick.

## Held-out packaging

Document exact command, pinned runtimes and model host for a clean noninteractive
container accepting grader paths without code edits. Only the allowed model proxy
is reachable. External allowance of two minutes/request plus five minutes does
not replace F4's stricter active limit. Verify compatibility rather than infer it.

marking.env is a human-prepared separate Classroom attachment outside Git and
the repository ZIP. Do not generate/copy real credentials into evidence/output/
archives. Held-out execution and credentials are not claimed verified here.
