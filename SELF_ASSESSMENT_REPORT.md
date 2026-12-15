# Self-assessment — PA#3: Prototype with the LLM feature running

Submitted by:
- 23127325 — Lê Gia Bảo
- 23127443 — Trần Phạm Trọng Nhân

Total I claim: **70 / 100**

| Criterion | Max | I claim | Evidence |
|---|---:|---:|---|
| 1 Search and groups, on your deployment | 20 | 14 | Search by type, district, time, price level and the detail page exist in [PlaceController](src/WebApi/Controllers/PlaceController.cs) and the Places pages; groups with a total and a per-member cap exist in [GroupsController](src/WebApi/Controllers/GroupsController.cs), where another member's cap is refused. The deployment was not re-checked for this report, so this is not a full-credit claim. |
| 2 The agent, through the seven tools | 25 | 17 | The Graph 2 loop reaches data only through the seven MCP tools and money only through `compute_cost` ([SchedulingGraph](src/PlannerAgent/app/agent/SchedulingGraph/)); the user and group come from the run context. The 2/12/90 limits are in [contracts.py](src/PlannerAgent/app/agent/SchedulingGraph/contracts.py) with fake-model tests in [test_graph.py](src/PlannerAgent/tests/test_graph.py). The run was not re-verified on the deployment. |
| 3 The two confirmations | 15 | 10 | Candidate confirmation in [Graph1RunsController](src/WebApi/Controllers/Graph1RunsController.cs) and the owner's Review page with edits and Save ([ReviewPlanPage](src/WebFrontend/src/pages/ReviewPlanPage.tsx)). Before Save, draft endpoints are owner-only ([ScheduleDraftStore](src/Infrastructure/Schedules/ScheduleDraftStore.cs)). The second-member check through direct requests was not run on the deployment. |
| 4 The validator in the backend | 20 | 16 | [ScheduleValidator](src/Application/Schedules/ScheduleValidator.cs) runs in Save for V1–V5; [ScheduleSaveHttpContractTests](tests/AITravelPlanner.ContractTests/ScheduleSaveHttpContractTests.cs) and [ScheduleValidatorTests](tests/AITravelPlanner.ContractTests/ScheduleValidatorTests.cs) cover each rule, 403/409/422/400 and the 201/200 retry on PostgreSQL. The migration is written but not applied to any database, so it is not shown on the deployment. |
| 5 The agent command and a first eval | 10 | 7 | [PA3.md](PA3.md) gives one command; the committed run [runs/pa3/dev-run](runs/pa3/dev-run) prints PASS with the unchanged [eval.mjs](runs/pa3/eval.mjs). The planner is deterministic, not a live model, so this is not a full-credit claim. |
| 6 Tests first, one part per commit | 5 | 4 | The CLI tests and the code share commit `ad05998`; the validator and Save tests share commit `1d4c259`. Earlier parts came from merged branches with mixed commits. |
| 7 AI-LOG.md | 5 | 5 | [AI_LOG_PA3.md](docs/AI_LOG/AI_LOG_PA3.md) names the tool, the part and the branch, with real Changed and Rejected entries (for example the rejected validation of the client body and the rejected Gemini run). |

## What we did not manage

- The public deployment, its four test accounts, the recording and the live
  second-member check are not verified in this report; PA3.md marks them as
  to fill in.
- The committed run is deterministic, not a live Gemini run, because a live run
  spends money and needs approval.
- The schedule migration has not been run against any database (approval
  required), so Save is proven in tests but not on the deployment.
- Group invitation by link and cap editing were not re-tested on the
  deployment for this report.
- Tests for some earlier parts landed in commits that mix several parts, so
  criterion 6 is not claimed in full.
