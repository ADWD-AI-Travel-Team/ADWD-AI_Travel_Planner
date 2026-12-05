# CLI run-agent.sh

Status: draft | Owner: Nhan | Feature: F11

One-command contract, not an HTTP API. [Evaluation rules](../evaluation-rules.md) apply. Official schemas/protocol remain pending; these flags are proposed, not installed scripts.

## Request

- HTTP method/path/headers/body: Not applicable; this is a process command from the repository root.
- Proposed command: `bash scripts/run-agent.sh --data-dir <data-dir> --requests <requests> --output-dir <output-dir>`.
- Backend environment holds approved model configuration/secrets; final variable names depend on the approved adapter. Never put keys in arguments/tracked files/logs.

| Flag | Type, presence and rules |
| --- | --- |
| --data-dir | Required readonly official data directory including verified weather/reference files. |
| --requests | Required official-format request-file path, including unseen requests. |
| --output-dir | Required new/empty output directory, isolated from inputs/evaluator; no overwrite/delete/implicit resume. |

Reject missing/empty/repeated/unknown flags before model calls. Support spaces/non-ASCII paths. No browser, production DB or network except the approved model host. Pin/verify runtimes rather than claim untested compatibility.

## Responses

Fresh plans.jsonl/tool-log.jsonl in the verified official schema; separate manifest/cost diagnostics. Exit 0 means complete schema-valid artifacts, not eval success.

There are no HTTP status codes/body/headers. stdout/stderr contain no secrets; do not add guessed fields to native official artifacts.

## Errors

Usage/config/input/schema errors or an operationally incomplete batch return nonzero; exact numeric exit codes remain a review task. Preserve available sanitized diagnostics. Rule-invalid usable drafts reach the scorer only in its verified format.

Missing evaluator/schema/weather/verified baseline/credentials fails visibly. No fixture/live-data fallback. Cancellation/timeout retain honest counters/partial diagnostics; do not omit requests and call the batch successful. Official failure record shape remains pending.

## Lists

Not applicable to HTTP pagination. Process a request-file batch with ID coverage/order/chunking according to the verified official protocol; do not invent partial-batch semantics. The official schema determines plan/log/count/seconds representations.

## Retries

Explicit reruns use a new output directory and may charge the model again. Never retry until a favorable stochastic result, mutate/replay old artifacts as a new run, or reset shared 2/12/90 limits. Preserve all three same-commit repeated samples and costs.

## Versions

Published evaluator/input/output versions remain byte-identical to their reviewed bundle. Breaking command flags/output/gate policy needs review and matching README/CI/grader instructions. Do not edit scorer/data to accommodate a model or rescue a check. Announce actual replacement/retirement instructions before changing a used command; HTTP Deprecation/Sunset is not applicable to CLI.
