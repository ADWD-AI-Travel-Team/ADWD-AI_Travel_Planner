# Manual vs Agent Comparison (10 Requests)

Status: **template ready — awaiting live deployment run data**.

Per PA5 criterion 4, the team must run **10 requests** in **both modes** (Manual and Agent) on the deployed `pa5` build, alternating which mode runs first so the second mode does not always benefit from familiarity. Times must come from server-derived event logs (`request_opened` to first successful `Save`), not a stopwatch.

## Method

- **Environment:** Deployed public HTTPS `pa5` build
- **Participant:** TODO (name / student ID, state whether requests were seen before)
- **Order alternation:** Odd IDs (R01, R03, R05, R07, R09) run **Agent first → Manual second**; even IDs (R02, R04, R06, R08, R10) run **Manual first → Agent second**
- **Timing source:** Server log / Grafana Cloud `runId` / session events (`openedAt` → `firstSavedAt`)

## Results Table

| ID | Mode order | Request summary (date, hours, start, budget/group) | Agent time (s) | Manual time (s) | Ratio (Agent/Manual) | Validator blocks | User edits before Save | Raw event / runId reference |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| R01 | Agent → Manual | TODO | TODO | TODO | TODO | TODO | TODO | TODO |
| R02 | Manual → Agent | TODO | TODO | TODO | TODO | TODO | TODO | TODO |
| R03 | Agent → Manual | TODO | TODO | TODO | TODO | TODO | TODO | TODO |
| R04 | Manual → Agent | TODO | TODO | TODO | TODO | TODO | TODO | TODO |
| R05 | Agent → Manual | TODO | TODO | TODO | TODO | TODO | TODO | TODO |
| R06 | Manual → Agent | TODO | TODO | TODO | TODO | TODO | TODO | TODO |
| R07 | Agent → Manual | TODO | TODO | TODO | TODO | TODO | TODO | TODO |
| R08 | Manual → Agent | TODO | TODO | TODO | TODO | TODO | TODO | TODO |
| R09 | Agent → Manual | TODO | TODO | TODO | TODO | TODO | TODO | TODO |
| R10 | Manual → Agent | TODO | TODO | TODO | TODO | TODO | TODO | TODO |

## Summary

- **Median (Agent time / Manual time):** TODO
- **Meets ≤ 0.5 target?** TODO (report honestly)

## Case Where Agent Was Slower or Needed More Edits

- **Request ID:** TODO
- **Observation & explanation:** TODO
