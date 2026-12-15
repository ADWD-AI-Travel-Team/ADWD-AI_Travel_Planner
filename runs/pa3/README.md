# PA3 committed run

One real run of the agent CLI over the shared place data, with its `eval.mjs` report.

## Command

From the repository root (PowerShell or Bash, Python 3.12 with the PlannerAgent dependencies installed):

```bash
cd src/PlannerAgent
python -m app.cli.main --data ../../runs/pa3/data --requests ../../runs/pa3/requests.jsonl --out ../../runs/pa3/dev-run
```

Then score it with the published checker (kept here byte for byte):

```bash
node runs/pa3/eval.mjs --data runs/pa3/data --requests runs/pa3/requests.jsonl \
  --plans runs/pa3/dev-run/plans.jsonl --tools runs/pa3/dev-run/tool-log.jsonl
```

## What is in this folder

| File | What it is |
| --- | --- |
| `data/places.json`, `data/menu_items.json`, `data/travel_time_matrix.json` | The product owners' published data (150 places, 602 menu items, the motorbike matrix). |
| `data/weather.json` | The dev set's frozen Open-Meteo forecast, copied into the data folder so the agent reads weather from the file, never from the live service. |
| `requests.jsonl` | The published dev set, 12 requests `d01`-`d12`. |
| `dev-run/plans.jsonl`, `dev-run/tool-log.jsonl` | The CLI's output: one plan per request, with each tool call as it was made. |
| `dev-run/eval-report.json` | The eval's machine-readable summary of the same run. |
| `eval.mjs` | The published checker, copied unchanged. |

## Result

`node runs/pa3/eval.mjs ...` prints `PASS`: 12 of 12 plans, no violations, every tool call well
formed, p90 time per plan far below 60 s, at most 12 tool calls per plan.

The run is not a live-model run: the CLI's planner is a deterministic builder over the supplied data
(it does not call Gemini), so the result says nothing about model quality. It shows that the command,
the planner files, the tool log and the limits work end to end.

The dev set's forecast has no hour above 60% rain, so this run does not exercise the rain refusal;
the unit tests in `src/PlannerAgent/tests/test_cli.py` cover it with a fixed weather file.
