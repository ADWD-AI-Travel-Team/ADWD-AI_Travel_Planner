# Manual vs Agent Comparison (10 Requests)

Status: **executed 2026-12-24 (22:32–22:42 UTC+7), honest partial result**. Ten dev-set requests were run in both modes with alternating mode order on the `pa5` build (`bb73c3b`), against the shared PostgreSQL database. All timings below are **server-derived** from `planning_sessions.opened_at`, `schedule_revisions.saved_at`, `agent_runs.started_at` and `agent_runs.worker_started_at` (UTC), never a stopwatch.

**Outcome: the ≤ 0.5 target was NOT met.** All 10 manual runs reached first Save in 1.30–1.74 s. In the same window, agent runs reached Graph 1 candidate confirmation after 22.9–27.2 s of dispatch latency, and **0 of 10 agent runs reached first Save** because Graph 2 draft binding / Save failed and later RabbitMQ dispatch stalled. No agent-vs-manual Save ratio is claimed; the table reports the observed lower bound and the exact failure reason per pair.

## Method and limitations (disclosed honestly)

- **Environment:** local `pa5` build (`bb73c3b`, WebApi `https://localhost:7204`, PlannerAgent `http://127.0.0.1:8001`) using the same Supabase PostgreSQL database, published catalog/matrix/weather fixture, and Groq model configuration as the public deployment. The public deployment (`https://ai-travel-planner-api-bc2w.onrender.com`) was used to register the assessment accounts and create the shared group; production agent dispatch left new runs in `collecting_candidates` during the measurement window, so the paired runs were executed on the local `pa5` build sharing the same database.
- **Participant / execution:** executed by an automated HTTP harness written by the AI assistant under evaluation account `pa5.eval.member1@example.com` (student owner), not by a human using the UI. Both modes used the same published data and backend validator. This measures API/workflow time, not human stopwatch time, and is recorded as a limitation rather than a human timing claim.
- **Requests:** 10 requests from `knowledge/travel-eval/dev-set/requests.jsonl` with dates inside the frozen weather coverage 14–22/12/2026 (`d01`–`d06`, `d08`–`d11`; `d07` uses 2026-12-24 which has no weather coverage and fails V5 by design).
- **Group/budget:** group `64e59aac-8608-45fd-88cb-ac8c5be91e72`, total 2,000,000 VND, member cap 1,000,000 VND each.
- **Order alternation:** odd IDs Agent first → Manual second; even IDs Manual first → Agent second.
- **Manual planning:** greedy catalog/matrix/rain planner constructed valid days and submitted `POST /schedules/manual-drafts` → `PUT /schedules/{id}/draft` → `POST /schedules/{id}/save` (1 draft edit per request, 0 validator blocks).
- **Agent planning:** `POST /agent/runs` → candidate confirmation (`POST /agent/runs/{id}/candidate-confirmations`) → `GET /agent/runs/{id}/itinerary-draft` → `POST /agent/runs/{id}/draft` → `POST /schedules/{id}/save`. On `POST /agent/runs/{id}/draft`, the enriched Graph 2 review payload was stripped to the closed `BindDraftRequest` shape; the corrected harness was then interrupted by RabbitMQ dispatch stall (`candidate-dispatch-timeout`), so no agent schedule was bound/saved in these pairs.

## Raw event lines (server-derived, UTC)

Each line is rendered directly from database rows (`planning_sessions`, `schedule_revisions`, `agent_runs`).

- **R01 agent:** `run_id=06b082cb-87c6-46db-9c77-bbef8ccdb073 started_at=2026-12-24T15:32:29.037Z worker_started_at=2026-12-24T15:32:56.969Z tool_call_count=7 status=candidates_confirmed first_saved_at=NULL`
- **R01 manual:** `planning_session_id=850cadd5-13a5-441d-b020-53ab9da3f73b opened_at=2026-12-24T15:33:17.368Z saved_at=2026-12-24T15:33:19.112Z`
- **R02 manual:** `planning_session_id=8725c21a-0eb5-493b-8cc1-f70e34dd1645 opened_at=2026-12-24T15:33:20.022Z saved_at=2026-12-24T15:33:21.364Z`
- **R02 agent:** `run_id=89544d3b-0eb7-44f3-9505-b9708267d89e started_at=2026-12-24T15:33:22.480Z worker_started_at=2026-12-24T15:33:42.020Z tool_call_count=6 status=candidates_confirmed first_saved_at=NULL`
- **R03 agent:** `run_id=347d1617-e1dc-4977-a170-8d21b86d41a2 started_at=2026-12-24T15:33:59.004Z worker_started_at=2026-12-24T15:34:21.903Z tool_call_count=6 status=candidates_confirmed first_saved_at=NULL`
- **R03 manual:** `planning_session_id=bf2adf3a-e939-4a2b-87b5-f5d9b1105a9a opened_at=2026-12-24T15:34:36.089Z saved_at=2026-12-24T15:34:37.389Z`
- **R04 manual:** `planning_session_id=fc68c1c2-df7a-4bfe-bc01-48030b5e7f34 opened_at=2026-12-24T15:34:38.224Z saved_at=2026-12-24T15:34:39.730Z`
- **R04 agent:** `run_id=5c57c561-31be-4bc3-8c34-b2df7da06a80 started_at=2026-12-24T15:34:40.748Z worker_started_at=2026-12-24T15:35:07.101Z tool_call_count=9 status=candidates_confirmed first_saved_at=NULL`
- **R05 agent:** `run_id=8558eedf-f677-4821-bca7-f793a782c813 started_at=2026-12-24T15:35:33.041Z worker_started_at=2026-12-24T15:35:51.738Z tool_call_count=6 status=candidates_confirmed; worker log Graph 2 finished status=draft_ready active_execution_ms=10058; first_saved_at=NULL`
- **R05 manual:** `planning_session_id=37252d7a-d26a-4f11-be7e-000721764a8d opened_at=2026-12-24T15:36:04.728Z saved_at=2026-12-24T15:36:06.305Z`
- **R06 manual:** `planning_session_id=b05c6368-d5f2-4f5d-98b2-f787ffa27312 opened_at=2026-12-24T15:36:07.175Z saved_at=2026-12-24T15:36:08.855Z`
- **R06 agent:** `run_id=2789499c-a910-4cf7-b869-567320d91eff started_at=2026-12-24T15:36:09.853Z status=failed failure_code=candidate-dispatch-timeout first_saved_at=NULL`
- **R07 agent:** `run_id=5e29a4ac-4ffa-413b-ba2c-91613e9ece04 started_at=2026-12-24T15:38:09.117Z worker_started_at=2026-12-24T15:38:31.891Z tool_call_count=6 status=candidates_confirmed; bind 400 invalid-draft-request first_saved_at=NULL`
- **R07 manual:** `planning_session_id=13032764-90b2-4457-8c90-9bf84cbca9e9 opened_at=2026-12-24T15:38:47.352Z saved_at=2026-12-24T15:38:48.904Z`
- **R08 manual:** `planning_session_id=f546a1da-dd1d-475e-9cad-fe01d2d44950 opened_at=2026-12-24T15:38:49.855Z saved_at=2026-12-24T15:38:51.409Z`
- **R08 agent:** `run_id=05f64d8f-9d1b-4229-b7c5-0dc8c9e856e9 started_at=2026-12-24T15:38:52.521Z worker_started_at=2026-12-24T15:39:11.922Z tool_call_count=6 status=candidates_confirmed first_saved_at=NULL`
- **R09 agent:** `run_id=6294b1a5-c4ec-4842-9d96-5d38784bf594 started_at=2026-12-24T15:39:27.307Z worker_started_at=2026-12-24T15:39:51.840Z tool_call_count=7 status=candidates_confirmed first_saved_at=NULL`
- **R09 manual:** `planning_session_id=ef574434-bb58-438b-8e46-7af1924d5196 opened_at=2026-12-24T15:40:12.156Z saved_at=2026-12-24T15:40:13.551Z`
- **R10 manual:** `planning_session_id=aab7277b-d631-4804-86f9-944d821b674f opened_at=2026-12-24T15:40:14.421Z saved_at=2026-12-24T15:40:15.878Z`
- **R10 agent:** `run_id=f851f9a9-227f-4ab3-a53c-2a8d329dc322 started_at=2026-12-24T15:40:17.445Z worker_started_at=2026-12-24T15:40:41.912Z tool_call_count=6 status=candidates_confirmed first_saved_at=NULL`

## Results

`Agent time (s)` below is the **dispatch-to-worker-start lower bound** for Graph 1 only (no agent run reached Save). `Manual time (s)` is `opened_at` → first `saved_at`. `Ratio` is therefore a lower bound on agent/manual, not the criterion-4 Save-to-Save ratio.

| ID | Dev ID | Order | Date / hours / start / budget | Agent time (s, ≥) | Manual time (s) | Ratio (≥) | Validator blocks | User edits before Save | Raw event / runId |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| R01 | d01 | Agent → Manual | 14/12, 08:00–18:00, p014, group 2M/1M | 27.93 (no Save) | 1.74 | 16.05 | 0 | Agent: confirm + bind attempted (1); Manual: 1 draft write | `06b082cb…`; `850cadd5…` |
| R02 | d02 | Manual → Agent | 19/12, 09:00–21:00, p079, group 2M/1M | 19.54 (no Save) | 1.34 | 14.58 | 0 | Manual: 1 draft write; Agent: confirm | `8725c21a…`; `89544d3b…` |
| R03 | d03 | Agent → Manual | 15/12, 09:00–20:00, p017, group 2M/1M | 22.90 (no Save) | 1.30 | 17.62 | 0 | Agent: confirm; Manual: 1 draft write | `347d1617…`; `bf2adf3a…` |
| R04 | d04 | Manual → Agent | 19–20/12, 08:30–21:00, p013, group 2M/1M | 26.35 (no Save) | 1.51 | 17.45 | 0 | Manual: 1 draft write; Agent: confirm | `fc68c1c2…`; `5c57c561…` |
| R05 | d05 | Agent → Manual | 18/12, 17:00–23:30, p017, group 2M/1M | 18.70 (no Save) | 1.58 | 11.84 | 0 | Agent: confirm + Graph 2 `draft_ready`; Manual: 1 draft write | `8558eedf…`; `37252d7a…` |
| R06 | d06 | Manual → Agent | 16/12, 07:00–12:00, p020, group 2M/1M | dispatch timeout (no Save) | 1.68 | n/a | 0 | Manual: 1 draft write; Agent: none | `b05c6368…`; `2789499c…` |
| R07 | d01 | Agent → Manual | 14/12, 08:00–18:00, p014, group 2M/1M | 22.77 (no Save) | 1.55 | 14.69 | 1 (`400 invalid-draft-request` on bind) | Agent: confirm + bind attempt; Manual: 1 draft write | `5e29a4ac…`; `13032764…` |
| R08 | d02 | Manual → Agent | 19/12, 09:00–21:00, p079, group 2M/1M | 19.40 (no Save) | 1.55 | 12.52 | 0 | Manual: 1 draft write; Agent: confirm | `f546a1da…`; `05f64d8f…` |
| R09 | d03 | Agent → Manual | 15/12, 09:00–20:00, p017, group 2M/1M | 24.53 (no Save) | 1.40 | 17.52 | 0 | Agent: confirm; Manual: 1 draft write | `6294b1a5…`; `ef574434…` |
| R10 | d04 | Manual → Agent | 19–20/12, 08:30–21:00, p013, group 2M/1M | 24.47 (no Save) | 1.46 | 16.76 | 0 | Manual: 1 draft write; Agent: confirm | `aab7277b…`; `f851f9a9…` |

## Summary

- **Median manual time (opened → first Save):** 1.53 s (10/10 saved).
- **Median agent dispatch-to-worker-start:** 23.7 s; **agent runs reaching first Save: 0/10**.
- **Median (Agent time / Manual time) for criterion 4:** **not defined** — no agent run reached Save, so the required ≤ 0.5 target is **not met**. Even the partial lower bound is ≈ 15.5× slower than manual.

## Case Where Agent Was Slower or Needed More Edits

- **Request ID:** R06 (`d06`, 16/12/2026, 07:00–12:00, start `p020`).
- **Observation & explanation:** Manual saved in 1.68 s with one draft write and zero validator blocks. Agent run `2789499c-a910-4cf7-b869-567320d91eff` never claimed a worker lease and failed with `candidate-dispatch-timeout` because the RabbitMQ dispatch/outbox path stopped delivering `places-confirmed`/dispatch events after 15:53 UTC. Separately, R07 (`5e29a4ac…`) shows an integration mismatch: `GET /agent/runs/{id}/itinerary-draft` returns enriched review fields (`name`, `category`, `costVnd`, item `unitPriceVnd`), while `POST /agent/runs/{id}/draft` rejects unmapped properties with `400 invalid-draft-request` until the client strips them to the closed `BindDraftRequest` shape.
