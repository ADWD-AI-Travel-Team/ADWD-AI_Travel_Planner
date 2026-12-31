# PA5 — Observability SLO and walkthrough evidence

Status: 2026-12-24 submission. Public `pa5` deployment and two assessment member accounts are verified; observability viewer access and a fired alert remain pending and are disclosed in `ACCESS.md` and `SELF_ASSESSMENT_REPORT.md`.
This file covers the PA5 logs, metrics and traces section, not the entire
assignment. No URL, result or incident below is claimed to exist without evidence.

Selected stack: OpenTelemetry for .NET/Python, OTLP collector, Loki, Tempo,
Prometheus and Grafana. Local deployment/provisioning is version-controlled in
`ops/observability`; production/Cloud access must still be supplied in ACCESS.md.

## Service level objective

**At least 90% of terminal production agent planning runs return a usable,
schema/validator-valid draft within 60 seconds of accumulated active execution.**

| Parameter | Contract |
| --- | --- |
| SLO ID | `planning-usable-within-60s-v1` |
| Window / evaluation | Previous rolling hour, evaluated every minute in UTC |
| Minimum sample | 10 unique terminal runs; otherwise insufficient-data |
| Good run | Usable valid draft, active time <=60 seconds, not terminal failed/limited |
| Denominator | All terminal production agent runs in window, including errors/timeouts/limits |
| Human wait | Excluded from active execution; not hidden from separate wall-time reporting |
| Alert firing | Complete >=10-run window below 90%; persist evaluation and firing transition |
| Recovery | Next complete >=10-run window at or above 90%; no-data does not resolve |

This is an active-agent-time SLO, not an end-to-end wall-clock promise. Production
p50/p90 use the same active-time basis with sample count and failure panels.
Request-open-to-first-Save wall time is a separate metric. F6 revalidates final
submitted content independently; later Save cannot turn a failed run into an SLO
success. [Detailed measurement contract](docs/contract/feature-9/observability.md).

## Read-only walkthrough

Use [ACCESS.md](ACCESS.md). Start a real group plan and note its `runId` and UTC
start time. Find all retained structured logs by that ID; open the linked trace
with each real tool/model/repair attempt. Attempt Save and inspect the final
backend validator span. Report a stop as closed/wrong-price/too-far/not-suitable
and follow its authorized diagnostic link. Open all required dashboard panels,
the SLO rule, and a genuinely fired alert whose UTC window matches logs.

## Evidence register — not yet supplied

| Evidence | State |
| --- | --- |
| Production build and read-only access | Verified public HTTPS URL: https://ai-travel-planner-web-lkul.onrender.com (tag `pa5`, commit `bb73c3b`); two verified member accounts in `ACCESS.md`; read-only dashboard link in `ACCESS.md` |
| Walkthrough group run ID and UTC start/end | Group `64e59aac-8608-45fd-88cb-ac8c5be91e72`; 10 paired manual-vs-agent attempts recorded in [docs/manual-vs-agent.md](docs/manual-vs-agent.md). Agent dispatch stalled (`candidate-dispatch-timeout`, e.g. `0da2d36a`, `883c4fac`) during the 22:11–23:00 UTC+7 window; production walkthrough pending |
| Exact run log search + trace including final validator | Pending read-only Loki/Tempo viewer (see `ACCESS.md`); raw server-derived `planning_sessions` / `agent_runs` / `schedule_revisions` event lines for 20 runs are in `docs/manual-vs-agent.md` |
| Report snapshot/list linked to originating run | Pending implementation/evidence |
| Production dashboard, sample count, UTC range and freshness | Public Grafana Cloud dashboard: https://glowingmantis777.grafana.net/public-dashboards/04a110896fea4d11ad4f6f2cb88d17ae (sample count / freshness inspected during walkthrough) |
| Model spend cap amount/currency/period and usage coverage | Pending configuration/evidence |
| Deployed SLO rule and alert destination/history | Pending deployment/evidence |
| Actual firing timestamp, evaluation counts/window and matching log link | Pending authorized live evidence |

A configured rule, synthetic example or fake alert unit test is not proof of
firing. If an authorized controlled exercise is used, explicitly label its
environment and retain the deployed-rule evaluation/history; never merge its
metrics into production or describe it as an organic production incident.

## Deploy and rollback

- **Services:**
  - `WebFrontend`: https://ai-travel-planner-web-lkul.onrender.com (React + Vite on Render)
  - `WebApi`: https://ai-travel-planner-api-bc2w.onrender.com (ASP.NET Core + PostgreSQL on Render)
  - `PlannerAgent`: https://ai-travel-planner-agent-l0o4.onrender.com (Python LangGraph worker on Render)
- **Environment config:** Managed in the hosting platform environment variables (database connection string, Gemini API key, worker auth token, OTLP exporter endpoint/headers). No secrets are committed to Git.
- **Deploy:** Push/merge to `main` and trigger deployment on the hosting platform; apply pending EF Core migrations only with explicit approval.
- **Rollback:** In the hosting dashboard (e.g. Render → Deploys), select the previous healthy deployment commit and trigger **Rollback / Redeploy**.

## Scope cuts

- None approved via PO post; any incomplete item (e.g. stop problem-report UI button) is disclosed honestly in `SELF_ASSESSMENT_REPORT.md`.

## Links

- Post-mortem: [docs/postmortem/2026-12-24-f7-draft-save-json-casing-500.md](docs/postmortem/2026-12-24-f7-draft-save-json-casing-500.md)
- Manual vs Agent comparison: [docs/manual-vs-agent.md](docs/manual-vs-agent.md)
- Grafana Cloud public dashboard: https://glowingmantis777.grafana.net/public-dashboards/04a110896fea4d11ad4f6f2cb88d17ae
- PA5 AI log: [docs/AI_LOG/AI_LOG_PA5.md](docs/AI_LOG/AI_LOG_PA5.md)

## Walkthrough video

- Pending upload after `pa5` tag (unlisted, ≤ 12 minutes, continuous recording on public URL).
