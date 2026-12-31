# Read-only assessment access

Status: 2026-12-24. Two member accounts below were **created and verified** against the public HTTPS API (`POST /auth/sessions` → HTTP 200 and `GET /me/profile` → HTTP 200). The assessor diagnostic viewer identity and alert history are still pending; no access is claimed for them.

## F9 / PA5 surfaces

| Surface | URL / entry point | Access / state |
| --- | --- | --- |
| Running member build and stop-report list | Web: https://ai-travel-planner-web-lkul.onrender.com · API: https://ai-travel-planner-api-bc2w.onrender.com · Agent: https://ai-travel-planner-agent-l0o4.onrender.com | Public HTTPS deployment (tag `pa5`, commit `bb73c3b`); verified member accounts below |
| Public production dashboard | https://glowingmantis777.grafana.net/public-dashboards/04a110896fea4d11ad4f6f2cb88d17ae | Public Grafana Cloud dashboard link (read-only, no sign-in) |
| Cross-service run logs (Loki Explore) | Not supplied | Exact `runId` filter; read-only viewer pending |
| Trace explorer (Tempo Explore) | Not supplied | Tool/model/repair steps and linked F6 validator; read-only viewer pending |
| SLO definition / rule | Defined in `PA5.md` | Deployed rule inspection pending |
| Alert evaluation/delivery history | Not supplied | History inspection pending |

## Provisioning requirements (still open)

- Provide a dedicated assessor viewer identity with explicit diagnostic read permission for Loki/Tempo Explore and alert history. Do not reuse an administrator or business account as the read-only diagnostic identity.
- Deliver any further passwords/one-time invitations through an agreed private channel; do not commit passwords, bearer links, API keys or session cookies.
- Verify access from a fresh viewer session; check denied mutations and access to permitted run logs, traces, dashboard and alert history. Record verification time and evidence in `PA5.md` after it actually occurs.

## Demo member accounts (zip only — never commit to Git)

These are dedicated assessment accounts, not personal passwords. `member1` is the group creator/owner; `member2` joined group `64e59aac-8608-45fd-88cb-ac8c5be91e72` for the manual-vs-agent paired runs.

| Role | Email | Password |
| --- | --- | --- |
| Member 1 (group owner) | `pa5.eval.member1@example.com` | `Pa5Eval2026!Pass` |
| Member 2 | `pa5.eval.member2@example.com` | `Pa5Eval2026!Pass` |

Earlier placeholder credentials listed in this file (`nhantm2401@gmail.com` / `nhan12345678`, `tptnhan23@clc.fitus.edu.vn` / `nhan12345678`) were **verified to fail** `POST /auth/sessions` with HTTP 401 on both public and local deployments and are removed.
