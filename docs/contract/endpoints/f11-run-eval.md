# CLI run-eval.sh

Status: draft | Owner: Nhan | Feature: F11

One-command contract, not an HTTP API. [Evaluation rules](../evaluation-rules.md) apply. Official schemas/protocol remain pending; these flags are proposed, not installed scripts.

## Request

- HTTP method/path/headers/body: Not applicable; this is a process command from the repository root.
- Proposed command: `bash scripts/run-eval.sh --data-dir <data-dir> --dev-requests <dev-requests> --team-requests <team-requests> --output-dir <output-dir>`.
- Backend environment holds approved model configuration/secrets; final variable names depend on the approved adapter. Never put keys in arguments/tracked files/logs.

| Flag | Type, presence and rules |
| --- | --- |
| --data-dir | Required readonly data directory, no live-weather fallback. |
| --dev-requests | Required dev request path for the proposed full gate. |
| --team-requests | Required team case file, separate from official files. |
| --output-dir | Required new/empty directory, separate dev/team outputs, no committed-plan replay. |

Reject missing/empty/repeated/unknown flags before model calls. Support spaces/non-ASCII paths. No browser, production DB or network except the approved model host. Pin/verify runtimes rather than claim untested compatibility.

## Responses

Generate fresh real-agent artifacts, evaluate each selected suite with the unchanged scorer, retain native reports/outputs/manifest/costs. Exit 0 only when generation completes and the verified report satisfies the reviewed policy.

There are no HTTP status codes/body/headers. stdout/stderr contain no secrets; do not add guessed fields to native official artifacts.

## Errors

Agent/scorer nonzero or an unacceptable native report makes the command nonzero; artifact collection must not hide that failure. Missing CI key/exhausted budget fails or blocks, never silently skips green. Exact numeric exit mapping remains open.

Missing evaluator/schema/weather/verified baseline/credentials fails visibly. No fixture/live-data fallback. Cancellation/timeout retain honest counters/partial diagnostics; do not omit requests and call the batch successful. Official failure record shape remains pending.

## Lists

Not applicable to HTTP pagination. Process a request-file batch with ID coverage/order/chunking according to the verified official protocol; do not invent partial-batch semantics. The official schema determines plan/log/count/seconds representations.

## Retries

Explicit reruns use a new output directory and may charge the model again. Never retry until a favorable stochastic result, mutate/replay old artifacts as a new run, or reset shared 2/12/90 limits. Preserve all three same-commit repeated samples and costs.

## Versions

Published evaluator/input/output versions remain byte-identical to their reviewed bundle. Breaking command flags/output/gate policy needs review and matching README/CI/grader instructions. Do not edit scorer/data to accommodate a model or rescue a check. Announce actual replacement/retirement instructions before changing a used command; HTTP Deprecation/Sunset is not applicable to CLI.
