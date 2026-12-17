#!/usr/bin/env bash
# Run the agent on one requests file, then score the fresh output with the
# unchanged published eval. The eval exit code is the gate: 0 = PASS,
# 1 = the bar is missed, 2 = invalid input. Nothing is deleted or reused.
#
#   bash scripts/run-eval.sh <run-name> <requests.jsonl> [deterministic|gemini] [request-delay-seconds]
#
# Output goes to runs/pa4/<run-name>/ (plans, tool log, eval report, eval text).
# A live model run needs GEMINI_API_KEY in the environment or .env; it is never
# written to a file by this script. The optional delay pauses between requests
# to stay under a per-minute token limit.
set -euo pipefail

cd -- "$(dirname -- "${BASH_SOURCE[0]}")/.."

run_name="${1:?usage: run-eval.sh <run-name> <requests.jsonl> [deterministic|gemini]}"
requests="${2:?usage: run-eval.sh <run-name> <requests.jsonl> [deterministic|gemini]}"
model="${3:-deterministic}"
request_delay="${4:-0}"

if [[ ! -f "$requests" ]]; then
  echo "error: the requests file does not exist: $requests" >&2
  exit 2
fi
case "$model" in
  deterministic | gemini | groq) ;;
  *)
    echo "error: the model must be deterministic, gemini or groq, got $model" >&2
    exit 2
    ;;
esac

out="runs/pa4/$run_name"
if [[ -e "$out" ]]; then
  echo "error: the output folder already exists: $out; choose a new run name" >&2
  exit 2
fi

python_bin="python"
if [[ -x src/PlannerAgent/.venv/Scripts/python.exe ]]; then
  python_bin="$PWD/src/PlannerAgent/.venv/Scripts/python.exe"
elif [[ -x src/PlannerAgent/.venv/bin/python ]]; then
  python_bin="$PWD/src/PlannerAgent/.venv/bin/python"
fi

(
  cd src/PlannerAgent
  "$python_bin" -m app.cli.main \
    --model "$model" \
    --data "../../runs/pa4/data" \
    --requests "../../$requests" \
    --out "../../$out" \
    --request-delay "$request_delay"
)

set +e
node travel-eval/eval.mjs \
  --data runs/pa4/data \
  --requests "$requests" \
  --plans "$out/plans.jsonl" \
  --tools "$out/tool-log.jsonl" \
  --json "$out/eval-report.json" | tee "$out/eval.txt"
status="${PIPESTATUS[0]}"
set -e

echo "eval exit code: $status (artifacts in $out)"
exit "$status"
