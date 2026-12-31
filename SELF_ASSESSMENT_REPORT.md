# PA5 Self-Assessment Report

- **Repository tag:** `pa5` (`bb73c3b`)
- **Date:** 2026-12-24
- **Total self-assessed score:** **66 / 100**

| # | Criterion | Max | Self score | Evidence |
| --- | --- | --- | --- | --- |
| 1 | Public deployment of `pa5` | 10 | 7 | Public Render HTTPS deployment (Web `https://ai-travel-planner-web-lkul.onrender.com`, API `https://ai-travel-planner-api-bc2w.onrender.com`, Agent `https://ai-travel-planner-agent-l0o4.onrender.com`, tag `pa5` commit `bb73c3b`). Two verified member accounts are in `ACCESS.md` (zip only); separate business/admin demo credentials and a rollback test log are still missing. Production agent dispatch left new runs in `collecting_candidates` during the 22:11–23:00 UTC+7 measurement window (`0da2d36a`, `883c4fac`). |
| 2 | Remaining scope (brief section 4) | 25 | 20 | Implemented F1 (`PlacesPage`, `PlaceDetailPage`), F2 (`ProfilePage`, `MyPlacesPage` wishlist/check-in/review), F3 (`GroupsPage`, `GroupDetailPage`), F4/F5/F6 (Agent + 2 confirmations + `ReviewPlanPage`), F7 (`ManualPlanningPage`, `PlanEntryPage`, `MyPlansPage`, PR #80), F8 (`SharedScheduleEditor` working copy + conflict handling, PR #82), F10 (`FeedPage`, `PromotionsPage`, `CompanionsPage`). Missing stop problem-report UI button. |
| 3 | Logs, metrics, and traces | 20 | 12 | OpenTelemetry integration, Grafana Cloud dashboard config (`ops/observability/.../dashboards/planning-observability.json`, PR #83), SLO `planning-usable-within-60s-v1` in `PA5.md`, public Grafana Cloud dashboard link. Missing read-only Loki/Tempo Explore viewer account and a documented fired-alert timestamp/history. |
| 4 | Agent vs manual on 10 requests | 15 | 4 | `docs/manual-vs-agent.md` records 10 dev-set requests (14–20/12/2026) run in both modes with alternating order, server-derived UTC `opened_at` → `saved_at` / `started_at` → `worker_started_at` raw event lines. Manual: 10/10 saved (median 1.53 s). Agent: 0/10 reached first Save (Graph 1 confirmed 8/10 with 6–9 tool calls; later RabbitMQ dispatch stalled with `candidate-dispatch-timeout`). Target ≤ 0.5 is **not met**; partial credit only for executed paired runs, alternation and raw server evidence. |
| 5 | One incident post-mortem | 20 | 16 | `docs/postmortem/2026-12-24-f7-draft-save-json-casing-500.md` covers all 7 sections for the real F7 `POST /save` HTTP 500 JSON casing bug fixed in commit `2907dc1` (PR #80). |
| 6 | AI-LOG.md | 10 | 7 | `docs/AI_LOG/AI_LOG_PA5.md` records PA5 entries for F7, F8, F10, header/hero unification and Grafana Cloud dashboard alignment, including real bugs and rejected options. Production cost from live metrics is not yet recorded. |
| **Total** | | **100** | **66** | **Matches zip filename suffix `_66.zip`** |

## What we did not finish

- Agent-to-Save timing comparison: 10 manual plans saved with server-derived timestamps, but no agent run reached first Save during the measurement window; the ≤ 0.5 target is not claimed.
- Stop problem-report button on the schedule UI (F9 UI reporting).
- Grafana Cloud Viewer account (Loki/Tempo Explore), a fired SLO alert history timestamp, and separate business/admin demo credentials in `ACCESS.md`.
- Walkthrough video (optional fallback when the public deployment stays healthy).
