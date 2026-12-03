# Agent CLI and evaluation gate

Status: proposed for team review after design approval · Official format verification pending · Owner: team · Feature: F11, AI Travel Planner

## Goal

Run the real planning agent from a data directory and request file, produce honest
plan/tool-call artifacts, and evaluate freshly generated results in CI. The same
application logic must serve CLI and WebApi. Evaluation must detect regressions
and block merge once the separately configured check is required.

## Scope

### In

- A documented root-level CLI wrapper accepting data, request and output paths.
- Shared agent/use cases, tool validation, code-only costs and backend validator.
- Supplied-file weather/reference data, with no live forecast during evaluation.
- Fresh plans.jsonl and tool-log.jsonl in the published evaluator's exact format.
- An independent real-model evaluation job alongside four existing quality jobs.
- Published-file integrity, additional team requests, real run artifacts, repeated
  runs, measured costs and a future red-to-green required-check demonstration.

### Out

- Implementing a substitute scorer or guessing the official request/output schema.
- Changing published evaluator/data to obtain better scores or hiding failures.
- Fake/cached/committed plans as proof of current live-agent evaluation.
- Publishing group schedules or bypassing the web human gates during batch runs.
- New provider selection, dependency installation, spending approval or branch
  protection changes merely because this specification describes future behavior.

## Flow

1. Validate arguments, configuration, output location, request/data schemas and
   published-file hashes before spending money on a model call.
2. Load the caller-supplied dataset, weather and requests. Establish isolated
   batch context through a reviewed adapter; no browser session/production DB
   is required for the evaluation process.
3. Execute the shared agent against each request, enforcing F4 limits and tools.
   Record actual tool calls when they occur, not by reconstructing model claims.
4. Write fresh official-format plans/tool logs and separate execution provenance.
   Preserve failures/partial artifacts honestly; never fill gaps with old plans.
5. Run the unchanged official evaluator over current outputs, then fail the gate
   for execution errors or outcomes outside the documented acceptance policy.
6. Retain sanitized artifacts, commit/data/model metadata and costs. Required
   status configuration and evidence collection are later human-reviewed steps.

## Contract

### Sources, approved decisions and current limits

Brief section 6, final F11 and PA3 criterion 5 require the CLI and reproducible
outputs. PA4 criterion 1 requires real generation inside CI, an evaluation gate,
additional requests, three runs at one commit and actual blocked-merge evidence.
PA4 criterion 2 describes the unseen-request/container assessment.

The user approved shared Application logic, a separate evaluation job, fixed
supplied-data inputs and truthful artifacts/failures. Commands/flags, packaging
and acceptance policy below are proposed team choices.

The inspected workspace has the four existing scripts/jobs and PO places/menu/
travel matrix, but no located travel-eval package, eval.mjs, dev requests or
official request/output schema. The supplied folder has no weather file. These
are local observations, not a claim that the lecturer has not published them.

**Before declaring compatibility or implementing serialization**, obtain and read
the complete official travel-eval/README.md, evaluator, data/schema and examples.
Verify file naming, request IDs, weather/holiday semantics, output/failure records,
tool log timestamps, seconds/toolCalls interpretation and scorer invocation.
Keep these pending until verified; do not replace them with invented fields.

### Proposed command interface

One proposed agent command from the repository root:

```bash
bash scripts/run-agent.sh --data-dir <data-directory> --requests <request-file> --output-dir <new-output-directory>
```

One proposed local/CI gate command:

```bash
bash scripts/run-eval.sh --data-dir <data-directory> --dev-requests <dev-request-file> --team-requests <team-request-file> --output-dir <new-output-directory>
```

These are specification examples: neither script exists or was run for this
task. The official README may require adapting flags/packaging; record that
reviewed change before implementation. README and CI must ultimately invoke the
same documented gate command, with only input/output locations changing.

- Paths are explicit; spaces/non-ASCII characters must work. Reject unknown,
  repeated, missing or empty options with a clear usage error before model calls.
- Resolve inputs read-only. Output must not equal, contain or sit within source
  dataset/evaluator directories, or overwrite the request files. Reject a nonempty output directory; do not delete,
  overwrite or silently resume an earlier run. Use a new output path on retry.
- A successful agent run writes plans.jsonl and tool-log.jsonl. The gate uses
  separate dev/team output subdirectories and evaluates both; do not merge files
  in ways that duplicate/relabel request IDs or violate the official schema.
- Use a .NET CLI entry project and shared Application/Domain use cases with
  file/provider adapters. Wrappers locate the repo and propagate failures. Do not
  require React, a running web server, database migrations or production records.
- Required SDK/runtime and evaluator Node version follow existing pins plus
  verified official requirements. Document any incompatibility; do not silently
  upgrade packages or assume an untested container image works.
- Configuration/secrets are backend environment input, not CLI arguments or
  committed files. Document variable names after the provider adapter is approved.
  No model key, token or secret value is printed on usage/startup/error paths.

### Context, confirmations and shared rules

CLI is an isolated evaluation host, not an anonymous web endpoint. Request-file
member/cap context is validated according to the official schema and bound by
the harness adapter, never accepted as identity arguments from the model.
Do not turn that adapter into a production authorization shortcut.

Reuse F4's seven tools, schema/reference checks, limits (2 repairs, 12 tool calls,
90 active seconds), and F6's deterministic validation/cost policy. Dataset IDs
must remain source IDs; currency uses integer VND and the lowest-cap interpretation
required by the official evaluator. Do not implement a separate relaxed validator.

The exact batch confirmation/selection protocol is **pending official guidance**.
The CLI must be noninteractive for held-out execution, but this spec does not
assert that silently confirming all candidates complies with the official harness.
Read its protocol and document the evaluation-only selection policy before coding.
There is no production auto-confirm flag, synthetic human click or group Save.
Web F5 gates and draft privacy remain enforced regardless of CLI execution.

Batch output is assessment output, not a published group schedule. If the scorer
requires final-validation results, call the same backend validation use case in
isolated context without generating production notifications/shared rows.

### Data and request policy

- Use the supplied data directory, including its weather snapshot. No live weather,
  places or routing API calls during CLI evaluation. Only the approved model host
  may require network; do not fetch missing dataset files implicitly.
- Missing/invalid required data fails preflight. Do not infer weather as dry,
  fabricate zero travel times or fall back to PA2 fixtures/empty catalogs.
- Holidays, forecast coverage and missing-data outcomes follow verified official
  data/schema plus shared validator rules. Never invent a file format to claim
  the currently incomplete PO folder is an evaluation-ready data bundle.
- Preserve published evaluator, dev requests and datasets byte-for-byte. Record
  source/version/checksums and verify against a reviewed baseline; regenerating a
  checksum from modified files is not proof of integrity. Team requests are separate.
- PA3 uses the dev set when available, otherwise at least five team requests on
  shared data, including differing group caps, a closed day and outdoor places.
  Without a usable official evaluator/schema, do not claim a scored PA3 run.
- PA4 adds at least ten team requests, including injection cases. Commit each
  case before the implementation intended to handle it; do not manufacture or
  rewrite history. Do not alter a failing request merely to make the agent pass.
- No hardcoded answer by request ID; accept unseen same-format requests and
  derive plans from the supplied context/tools. Do not claim held-out access.

### Outputs, measurements and failure handling

- plans.jsonl/tool-log.jsonl follow the verified official schema exactly. Keep
  extra provenance in a separate run manifest, not invented official extensions.
  Do not assign a guessed shape to partial/failure records before reading it.
- Log real invocation order/arguments/results, tool count, repair rounds and
  measured durations as prescribed. Sanitization follows F4/R5; logs never contain
  credentials, names/emails or raw account/group identifiers. Invalid arguments
  produce safe field/code diagnostics, not unfiltered secret-bearing text.
- Execution counters come from backend instrumentation, not model output. Verify
  toolCalls/seconds against the official scorer's interpretation; no fabricated
  values, missing call records or timers reset between repair phases.
- Record commit SHA, dirty status, input/evaluator hashes, model/provider/version,
  approved runtime options, start/end times, output hashes and artifact provenance.
  A seed/temperature is configuration, not a promise of deterministic model output.
- Record known token/cost usage with rate/currency provenance, including known
  chargeable retries/failures. Unknown usage/cost is explicitly unavailable, not 0.
- Agent exit 0 means complete schema-valid batch artifacts were generated, not
  that all plans passed eval. Usage/config/schema failure or an operationally
  incomplete batch returns nonzero and preserves available sanitized diagnostics.
  Exact numeric failure codes are an implementation contract to document later.
- A structurally usable but rule-violating/limit draft may reach the evaluator in
  its official format; evaluation determines its result. Never label it valid,
  publish it or swap in an earlier successful answer.
- On cancellation/time/provider failure, keep the run visibly incomplete unless
  official failure records allow a complete batch. Do not silently omit requests.
  Document evaluator handling of incomplete outputs after format verification.

### Evaluation acceptance policy

Run the unchanged scorer with its documented arguments and default cap policy.
Propagate a nonzero evaluator exit. If the official scorer exits zero while
reporting unacceptable results, the wrapper must inspect its documented report
and fail explicitly; no assumed pass based only on process completion.

Proposed gate baseline: every selected request produces an output; there are no
officially reported fixed-rule violations or tool-count/log mismatches. Finalize
the report fields and complete pass/fail mapping after reading the scorer; do not
invent an alternate scoring formula or change thresholds to rescue a failing PR.

PA4's tool-structure >=80% and p90 <60 seconds are grading targets, not lecturer-
mandated universal pass thresholds. Report them accurately. Any additional team
gate thresholds require explicit documented review; do not claim those two alone
constitute official acceptance. Gate policy and inputs must remain reviewable.

### CI and required-check plan

- Preserve the four existing lint/format/typecheck/test commands and their
  network-free test behavior. Add a distinct proposed eval job/check only after
  approval to modify workflows; do not add live model calls to check-tests.sh.
- Every relevant PR gets a visible evaluation result. The job generates outputs
  fresh from that checked-out commit, invokes the same local gate command, and
  retains sanitized plans/tool logs/reports/manifest even on failure where possible.
- No continue-on-error, `|| true`, success fallback, stale output replay or automatic
  retries until a green stochastic sample appears. Artifact handling must not
  mask the original failure or turn an incomplete job into success.
- Prefer full dev plus team suites. If cost requires a PR subset, document exact
  cases/rationale in PA4.md, ensure it exercises the changed agent and run the full
  suite on the submission-tag commit as the rubric permits. No path filter may
  leave a required evaluation silently absent. Final workflow triggers are reviewed.
- Real model credentials come from protected repository/environment secrets.
  Missing credentials/configuration fails visibly, never skips to a green result.
  Fork PRs require a separately authorized trusted evaluation flow; do not run
  untrusted code with secrets via pull_request_target or expose secrets to forks.
- Approve/document per-run and period spending limits before enabling model CI.
  Exhausted budget means an explicit failed/blocked evaluation, not free fake results.
- Workflow presence does not make a check Required. A human configures the actual
  emitted status name/source on main and captures the blocked-merge evidence.
- For PA4, run three independent evaluations at the same immutable commit with
  the same dataset/configuration. Record request pass/fail flips, min/max tool-
  structure rate and p90, plus cost per CI run. Do not cherry-pick the best sample.

### Held-out packaging

Document the exact command, runtime prerequisites and model host for a clean
container. It must accept the grader's data/request paths without editing code,
avoid stdin prompts and require no network except the allowed model proxy.
PA4's external time allowance is two minutes per request plus five minutes;
this does not replace F4's stricter active-execution limits.

The rubric's marking.env is a human-prepared separate Classroom attachment,
outside both Git and the repository ZIP. Never generate/copy real credentials
into evidence, command output or archives. No marking credential is supplied or
verified by this spec, and no public model endpoint is assumed available.

## Data

- Read-only published evaluator/data/dev files and separately maintained team
  request fixtures, with reviewed integrity baseline and provenance.
- Per-run new output directory: official JSONL artifacts, scorer report in its
  native verified format and separate metadata/cost/failure records.
- Evaluation-host context is isolated from production accounts/memberships and
  schedule publication. Source prices/reference data still use shared policy.
- Only sanitized, deliberately selected real-run evidence is committed later.
  Raw credential/config files stay out of Git and submission archives. This spec
  authorizes no deletion, tag rewrite, secret setup or database migration.

## Errors

CLI failures use nonzero process status and concise stderr; they are not HTTP
Problem Details. Official output/error record schemas remain pending verification.
The gate must distinguish these outcomes without misrepresenting a result:

| Condition | Required behavior |
| --- | --- |
| Bad/duplicate/missing flags or unwritable/nonempty output location | Fail preflight without model calls or overwriting evidence. |
| Missing/invalid data, requests, evaluator, integrity baseline or credentials | Fail visibly; no fixtures, live-data fallback or fake evaluation. |
| Invalid model output or rule violations | Shared bounded repair/validation; expose the actual official evaluation outcome. |
| Provider timeout/failure or run limit | Preserve actual counters/warnings and official failure/partial handling; never hide missing requests. |
| Scorer nonzero or unacceptable documented report | Fail gate with report/diagnostics retained. |
| Artifact/export failure | Show evidence failure; do not claim complete reproducible success. |
| Unknown cost/usage | Mark unavailable explicitly; do not report a measured zero-cost live run. |
| Missing CI secret or exhausted authorized spending | Fail/blocked result, not successful skip. |

## Acceptance

### AC1 — Documented clean invocation

After official format verification, a clean checkout follows README and executes
the exact command on arbitrary valid data/request paths, including spaces.
Outputs match official schemas and evaluate without file edits. Record actual
SDK/runtime/container verification, not just the proposed command string.

### AC2 — Shared rules and no production effects

Fake-provider tests prove the CLI invokes shared agent/tools/validator, uses
supplied caps/weather, never live forecast, and makes no group publication writes.
Web confirmation gates remain enforced; the reviewed batch policy is isolated.

### AC3 — Input, identity and data integrity

Test unknown flags, missing data/weather, bad schema, changed published hashes,
unseen IDs and unsafe output paths. Fail before spending on preflight errors.
Model identity/budget override attempts cannot alter trusted harness context.

### AC4 — Honest call logs and bounded execution

Controlled model/clock tests assert actual call records/counters/timing and shared
2/12/90 limits. Check official log/count interpretation once available. Invalid
output, missing requests, retries and cancellations cannot produce fabricated
success, calls or costs. Secrets/names/emails never appear in exported artifacts.

### AC5 — Gate evaluates fresh results and fails

With controlled fixtures, make a generated plan violate a fixed rule and prove
the wrapper/scorer fail. Committed successful plans cannot satisfy that run.
Test nonzero scorer and an unacceptable report even when scorer exits zero,
using the verified report schema. Do not edit assertions/evaluator/data for green.

### AC6 — Separate fake tests and live evidence

The four quality checks remain network-free with respect to models. A later live
evaluation calls the approved real model and retains fresh output/report and cost
provenance. Fake runs are labeled test evidence, not PA3/PA4 live-agent completion.

### AC7 — Required check red-to-green proof

After workflow/protection approval, capture actual PR/commit, failing eval run,
Required check and blocked merge, then fix the agent with inputs/scorer unchanged
and capture the successful run. CI red alone is not proof of blocked merge.
No deliberate breaking commit or protection change occurs just to write this spec.

### AC8 — Repeated runs and container readiness

Record three real same-commit runs including all fluctuations/costs. Verify the
clean noninteractive command with the allowed model host; a real held-out run
remains the grader's action, not a claim derived from dev tests. Confirm no keys
or marking.env appear in Git, artifacts or the submission ZIP.

## Constraints

- Follow repository architecture/commands and the existing pinned stack. New
  CLI/eval scripts are proposals, not alternatives already installed or executed.
- Ask before dependencies or workflow edits; production model costs/credentials
  and required-check settings need explicit human handling/authorization.
- Do not change official scorer/data, lower assertions or rewrite Git history.
  Commit team cases before their fixes and preserve published submission tags.
- Official formats/scorer invocation, weather bundle, batch confirmation policy,
  runtime compatibility and complete gate mapping remain pending verification.
  Resolve these before claiming implementation-ready evaluator compatibility.
- This is proposed spec work only: no code, workflow, executable test, real-model
  run, CI/protection result, cost measurement or submission credential is verified.
