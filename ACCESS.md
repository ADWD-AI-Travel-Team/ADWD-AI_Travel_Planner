# Read-only assessment access

Status: pending provisioning, 2026-12-24. No access has been provisioned or
verified by this documentation change. Do not treat this checklist as working
access or as evidence of deployment.

## F9 / PA5 surfaces

| Surface | URL / entry point | Access / state |
| --- | --- | --- |
| Running member build and stop-report list | Not supplied | Read-only review access pending; live plan/report actions use a separate member demo account |
| Cross-service run logs | Not supplied | Exact `runId` filter; read-only role pending |
| Trace explorer | Not supplied | Tool/model/repair steps and linked F6 validator; read-only role pending |
| Production dashboard | Not supplied | All F9 panels; read-only role pending |
| SLO definition / rule | Not supplied | Rule inspection only; pending |
| Alert evaluation/delivery history | Not supplied | History inspection only; pending |

## Provisioning requirements

- Provide actual URLs, reviewer sign-in/invitation instructions, expiry, and the
  UTC period containing retained walkthrough evidence before submission.
- Provision a dedicated assessor viewer identity with explicit diagnostic
  read permission. Do not reuse an administrator or business account as the
  read-only diagnostic identity. Server-side authorization must prevent writes,
  role changes, alert editing, deletion and access to unrelated private content.
- Deliver any passwords/one-time invitations through an agreed private channel;
  do not commit passwords, bearer links, API keys or session cookies here.
  Document the non-secret access method and contact, not a secret in a URL.
- Keep normal plan creation/report submission under a separate member session;
  possessing a report/run ID never grants diagnostic permission.
- Verify access from a fresh viewer session; check denied mutations and access
  to permitted run logs, traces, dashboard and alert history. Record verification
  time and evidence in [PA5.md](PA5.md) after it actually occurs.

No vendor selection is required: hosted free-tier, self-hosted and first-party
pages are acceptable if these read-only access and evidence requirements hold.
