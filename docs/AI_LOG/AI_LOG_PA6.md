# AI log - PA#6: final build and oral preparation

This file records the assistant's work for PA#6. Entries are appended in order;
each one names the tool and model, the part of the rubric, the branch, what
changed and what was rejected. The PA#5 log is in
[`AI_LOG_PA5.md`](AI_LOG_PA5.md).

---

## 2026-12-31 - Extend frozen weather snapshot for future trip dates

- **Tool / model:** Cursor / Claude Opus 4.6 (Agent mode).
- **Part of the work:** PA5 feedback on C2/F4-F5 (agent returned no itinerary for trip dates outside the 9-day weather snapshot); PA6 B2 (11 working features).
- **Branch:** `fix/pa6-completion`.
- **Task given:** Propose and implement a method to fix empty itineraries for future dates (01/01/2027, 05/01/2027), choosing between an external weather API plus DB import and an alternative; preserve PO data, validator rules and PA5 evidence.
- **Sources read:** `atp-data-export/weather_forecast.json`, `atp-data-export/README.md`, `src/Infrastructure/Mcp/McpToolService.cs`, `src/Infrastructure/Schedules/ScheduleSave.cs`, `src/Application/Schedules/ScheduleValidator.cs`, `src/PlannerAgent/app/cli/data_source.py`, `src/WebApi/appsettings.json`, `docs/contract/feature-4/post-mcp-tools.md`, `docs/Specs/feature-4-agent-through-seven-tools.md`, `knowledge/project/ai-travel-planner-brief.vi.md`, `scripts/run-eval.sh`.
- **Diagnosis:** Weather is stored only in the frozen JSON file `atp-data-export/weather_forecast.json` (9 days, 14-22/12/2026, Open-Meteo downloaded 2026-12-09); there is no weather table in the EF model or migrations. `McpToolService.GetWeatherCoreAsync` throws `503 tool-data-unavailable` when any requested day is missing, so Graph 1 terminates without candidates; `ScheduleValidator.ValidateRain` fails V5 closed for outdoor stops on uncovered days.
- **What the assistant produced:**
  - `scripts/fetch-weather.py`: stdlib Python script fetching `hourly.precipitation_probability` from the Open-Meteo forecast API for central HCMC (`10.7769, 106.7009`, `Asia/Ho_Chi_Minh`, CC BY 4.0), converting to the existing `days` map with 24 integer values per date, recording `extendedOn` and the source attribution, and adding Vietnamese public holidays (`2027-01-01: New Year's Day`). Re-running only appends missing dates and never overwrites frozen days.
  - `atp-data-export/weather_forecast.json`: preserved the 9 frozen PO days unchanged (verified value-by-value against `HEAD`) and appended 16 real forecast days, 31/12/2026..15/01/2027 (25 days total). No validator rule, tool contract, Core reader or `knowledge/travel-eval/dev-set/weather.json` was changed.
  - `atp-data-export/README.md`: documented the extended coverage and the reproduction script.
- **Rejected through human review / design review:** Adding a PostgreSQL weather table plus EF migration (no brief requirement, risks DB/file drift and needs approval for migrations); live Open-Meteo fetch inside `get_weather` (runtime network dependency and non-reproducible demo/eval); widening V5 or treating missing rain as 0.
- **Validation:** Agent CLI (`deterministic`, `--data atp-data-export`) produced 6 stops for `2027-01-01` and 12 stops for `2027-01-05`; published `travel-eval/eval.mjs` reported **PASS, 0 violations, 0 structural tool errors** on those two requests with valid PO data and the extended weather file. `bash scripts/check-tests.sh`: **460 passed, 0 failed, 2 skipped** (exit 0). `bash scripts/check-types.sh`: build succeeded, 0 warnings / 0 errors.
- **Limitations:** Forecast coverage ends at 15/01/2027 (Open-Meteo 16-day horizon); run `scripts/fetch-weather.py` again closer to the demo to extend it. Only the deterministic CLI path and the published eval were exercised; a full Core API + Graph 1 RabbitMQ run on the deployed stack was not executed in this change.
- **Evidence:** [fetch-weather.py](../../scripts/fetch-weather.py), [weather_forecast.json](../../atp-data-export/weather_forecast.json), [README.md](../../atp-data-export/README.md), [McpToolService.cs](../../src/Infrastructure/Mcp/McpToolService.cs), [ScheduleValidator.cs](../../src/Application/Schedules/ScheduleValidator.cs).
