# F11 - Agent CLI and evaluation gate

Status: draft for continued review · Owner: Nhan · Feature of: AI Travel Planner

This revision carries the reviewed Vietnamese structure and concise acceptance wording into English. It does not claim implementation or completed tests; wire/integration proposals remain identified in Decisions / Open Questions.

## Goal

Run the shared agent from supplied data/request files and evaluate fresh CI artifacts to expose regressions and provide truthful merge-gate evidence.

## Out of scope

A substitute scorer/guessed official schema, edited grading data, committed-plan replay as a live run, production auto-confirm/publication, automatic secret/spend/required-check setup or deployment.

## Flow

Happy path:

1. The operator prepares the verified official bundle and approved model configuration.
2. The documented command receives explicit input/output paths and performs preflight before model calls.
3. The CLI uses shared Application agent/tools and records actual calls.
4. It writes fresh official-format plans/tool logs with separate provenance.
5. The evaluation command runs the unchanged scorer and applies the reviewed report policy.
6. CI exposes success/failure/artifacts/costs; a human configures the actual status as Required after approval.

## Contract

- [CLI run-agent](../contract/endpoints/f11-run-agent.md)
- [CLI run-eval](../contract/endpoints/f11-run-eval.md)

Each operation has one Request / Responses / Errors / Lists / Retries / Versions document. Shared or externally owned operations are referenced rather than redefined here. These are CLI contracts: HTTP-only concepts are explicitly not applicable. [Evaluation rules](../contract/evaluation-rules.md) apply.

## Data

Read-only published evaluator/data/dev bundle with a reviewed baseline; team
requests kept separately. Each run gets fresh official JSONL, native report and
manifest/cost/failure artifacts. Context is isolated from production accounts,
memberships and schedule publication. Only selected sanitized real-run evidence
is committed later; secrets and marking.env remain outside Git and the ZIP.
Do not claim exact official formats, failure records or scorer interoperability
before reading the actual bundle.

These describe storage responsibility/invariants, not proof that the current schema already supports them. Migrations/dependencies require the repository approval process.

## Errors

| Condition | User-visible outcome | System behavior |
| --- | --- | --- |
| Invalid flags/input/schema/key | Safe stderr | Preflight nonzero before spending where possible |
| Provider failure/limit/cancellation or incomplete batch | Actual partial/failure diagnostics | Keep counters/output honestly, do not omit requests and claim success |
| Scorer failure/unacceptable report | Failed gate and retained report | Nonzero, no error hiding or committed-plan replay |
| Unknown cost | Unavailable usage/cost | Do not claim measured zero |
| Missing official evaluator | Pending verification | Do not claim schema compatibility or a scored run |

Exact bodies/headers/status/type or CLI exit semantics belong to the linked operation contracts. Do not invent a conflicting error policy here.

## Acceptance

Each criterion states an observable pass/fail condition. A failure means the feature is not yet accepted, not permission to waive a requirement. These are not claims of executed tests. Example labels/amounts are controlled examples rather than real-world venue verification.

Official-schema/scorer/batch-protocol criteria remain pending until the published bundle is read; do not guess formats to claim success.

### AC1 - Clean command and immutable inputs

After official-schema verification, a clean command accepts data/request paths with spaces and non-ASCII text, writes valid plans.jsonl/tool-log.jsonl to a new output directory without browser/stdin, preserves evaluator/data/request hashes and covers every request according to the official protocol.

### AC2 - File data and no production publication

If supplied forecast says 80% rain for an outdoor visit, the CLI uses it to detect V5 rather than call live weather. Batch output creates no group-visible schedule, notification or simulated human Save; web confirmation gates remain effective.

### AC3 - Preflight spends no model call

Missing required flags/data/weather, invalid input schema or an already populated output directory return nonzero before a model call. Inputs/old output remain intact, without automatic deletion/overwrite or fixture fallback.

### AC4 - Shared limits cannot be reset or self-reported

A run cannot execute tool call 13 or request repair 3 and stops at 90 active seconds, excluding human wait. A model claim toolCalls=1 cannot replace the actual count of 12 recorded calls.

### AC5 - Old good plans cannot rescue new bad output

With an old passing plan present, fresh output violating a fixed rule still makes the gate nonzero, without replaying that plan. Scorer nonzero or exit 0 with an unacceptable native report both fail the gate; final report mapping follows actual official documentation.

### AC6 - Fake checks are not real evaluation evidence

The four quality checks make no live model calls. Evaluation missing required credentials fails/blocks rather than passes using a fake agent. Real evaluation evidence needs fresh approved-model outputs/log/report with measured or explicitly unknown costs; unit-test pass is not a live run.

### AC7 - A failed Required check actually blocks merge

After human workflow/protection setup, an agent-regression PR is blocked by the Required eval check. Fixing the agent with scorer/data/cases unchanged makes the same gate green; red CI with merge still allowed does not meet this criterion.

### AC8 - All repeated runs and secret-free artifacts

Report all three evaluations at the same commit/data/config, including pass/fail/pass fluctuations; do not omit the failed run or rewrite history. Git/artifacts/submission ZIP contain no model key or marking.env; unexecuted held-out work is not reported as passed.

## Constraints

Keep current architecture/pins/check commands. Proposed new scripts are not installed by this spec. Workflow/dependency edits need approval; paid model configuration/spend and Required settings remain human-controlled. Preserve evaluator/data/tests/history/tags. Official schema/scorer/weather/batch-selection/runtime/gate mapping remain pending; no live run/CI/cost/credential evidence is claimed.

Do not assert compatibility with the current database without checking it. Do not weaken assertions or validator rules for green checks. Behavior changes require contract review before tests/code. No automatic commit, push, PR, protection change, migration execution or deployment is authorized by this documentation revision.

## Dependencies / Integration

| Dependency | Responsibility and boundary |
| --- | --- |
| F4/F6 | Same agent/tools/schema/reference data/code costs/2-12-90/final validation, no production publication. |
| Official travel-eval | Exact request/output/log/scorer/weather rules and verified hashes; bundle reading remains pending. |
| Four checks/CI | Fake unit/HTTP tests stay model-network-free; separate real eval uses the same local/CI command after workflow approval. |
| Provider/human | Backend secrets/spend caps, trusted fork evaluation, actual Required status and authorized red-to-green evidence. |

## Decisions / Open Questions

| State | Decision or unresolved item |
| --- | --- |
| Selected | Shared use cases, separate fresh-output live-model eval, fixed inputs and no fake-green evidence or live forecast. |
| Pending verification | Official formats/scorer/failure records/batch confirmation/weather/runtime/container. |
| Review needed | Exact CLI failure exit codes, native report pass/fail policy, full/subset PR suites and spending limits. |
| No evidence yet | Real run/three same-commit samples/costs/Required blocked PR/held-out remain future verified work. |

Proposals are not completed implementation or automatically approved changes to another feature. Resolve pending items before relying on them in executable contracts.
