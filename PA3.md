# PA3.md - Prototype with the LLM feature running

Class 23KTPM1 · AI Travel Planner · PA#3 submission notes.

## 1. Deployment

- WebApi: <https://ai-travel-planner-api-bc2w.onrender.com> (`GET /health`
  answered 200 "Healthy" on 2026-12-15).
- WebFrontend: <https://ai-travel-planner-web-lkul.onrender.com> (the origin
  the API allows, from `src/WebApi/appsettings.json`).

The deployment serves `main`, not this PA3 branch: on 2026-12-15
`GET /schedules/{id}/draft` returned 404 there, so the Save and draft
endpoints are not yet deployed. The migration has not been applied to the
deployed database either. Everything else in this document was checked in
tests on a containerised PostgreSQL, not on the deployment.

Test accounts for one group, with no real data:

| Member      | Email                      | Password     |
| ----------- | -------------------------- | ------------ |
| Group owner | nhantm2401@gmail.com       | nhan12345678 |
| Member 2    | tptnhan23@clc.fitus.edu.vn | nhan12345678 |

public in this repository, so the caps must stay small.

## 2. Place data version

The product owners' published data at commit `50d277c` (December 9, 2026):
150 places in `places.json`, 602 items in `menu_items.json`, the motorbike
`travel_time_matrix.json`, and the dev set's frozen Open-Meteo
`weather.json`. The copy used by the committed run is in
[`runs/pa3/data`](runs/pa3/data); its `places.json`, `menu_items.json` and
`travel_time_matrix.json` are the published files, and `weather.json` is the
dev set's frozen forecast.

## 3. The agent command and the committed run

```bash
cd src/PlannerAgent
python -m app.cli.main --data ../../runs/pa3/data --requests ../../runs/pa3/requests.jsonl --out ../../runs/pa3/dev-run
node ../../runs/pa3/eval.mjs --data ../../runs/pa3/data --requests ../../runs/pa3/requests.jsonl \
  --plans ../../runs/pa3/dev-run/plans.jsonl --tools ../../runs/pa3/dev-run/tool-log.jsonl
```

The committed run is [`runs/pa3/dev-run`](runs/pa3/dev-run): `plans.jsonl`,
`tool-log.jsonl` and `eval-report.json`. Re-scored with the published
`eval.mjs` (copied unchanged to `runs/pa3/eval.mjs`), it prints **PASS**: 12 of
12 plans, no violations, every tool call well formed, p90 far below 60 s and at
most 12 tool calls per plan. See [runs/pa3/README.md](runs/pa3/README.md).

Honest limit: the CLI's planner is a deterministic builder over the supplied
data, not a Gemini call. The run proves the command, the file weather, the
limits and the log format; it says nothing about model quality. The dev set has
no hour above 60% rain, so the rain refusal is covered by the CLI's unit tests
with a fixed weather file, not by this run.

## 4. The agent through the seven tools

The Graph 2 planning loop in `src/PlannerAgent/app/agent/SchedulingGraph/`
reaches data only through the Core MCP tools (`get_profile`, `search_places`,
`get_menu`, `get_travel_time`, `get_weather`, `compute_cost`, `validate_plan`).
Money is computed only by `compute_cost`. The user and group come from the
run context, never from the model's arguments. The limits are constants in
`contracts.py`: 2 repair rounds, 12 tool calls, 90 seconds of active time, and
each has a test with a fake model and no network
(`src/PlannerAgent/tests/test_graph.py`).

## 5. The two confirmations

- Candidate confirmation: `POST /agent/runs/{runId}/candidate-confirmations`
  in `Graph1RunsController`; the owner retains/pins places in the AI planning
  page and nothing is generated before it.
- Review and Save: the Review your plan page shows the private draft, the
  owner can edit stop times, and Save (`POST /schedules/{scheduleId}/save`)
  re-runs the backend validator on the exact persisted revision before the plan
  becomes group-visible. Edits are persisted through
  `PUT /schedules/{scheduleId}/draft`, which is owner-only. Before Save,
  another member gets nothing from the draft endpoints.

## 6. The validator in the backend

`ScheduleValidator` (V1-V5) runs inside Save, not in the browser. It uses the
same rule codes as the MCP `validate_plan` tool: places and items, opening
hours with carry-over, motorbike travel gaps, member cap / lowest cap / group
total, and outdoor rain above 60% within the 7-day forecast. The migration
that adds the schedule tables exists but has not been applied to any database.

## 7. Tests first, one part per commit

- `ad05998` `feat(f11)`: the CLI and `tests/test_cli.py` in the same commit.
- `26eba0c` `chore(f11)`: the committed run and its report.
- `1d4c259` `feat(f6)`: Save, draft and handoff with
  `ScheduleValidatorTests` and `ScheduleSaveHttpContractTests` in the same
  commit.

## 8. AI-LOG.md

See [docs/AI_LOG/AI_LOG_PA3.md](docs/AI_LOG/AI_LOG_PA3.md), which also records
the entries for this work.

## What is not done

- The PA3 branch is not merged into `main`, so the deployment does not serve
  the Save and draft endpoints yet (checked 2026-12-15).
- The committed run is not a live-model run.
- Group invitation by link and cap editing on the deployment were not
  re-verified here.
- The schedule migration has not been applied to a database (approval
  required), so Save works in tests against a containerised PostgreSQL but not
  yet on a deployed database.
