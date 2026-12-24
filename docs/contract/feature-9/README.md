# F9 — Problem reports and observability contract

Status: proposed implementation contract, 2026-12-24. No endpoint or hosted
surface is claimed implemented by this documentation change.

Related: [F9 spec](../../Specs/feature-9-problem-reports-and-observability.md),
[PA5 SLO/evidence](../../../PA5.md), [read-only access](../../../ACCESS.md).

| Contract | Responsibility |
| --- | --- |
| [Problem reports](./problem-reports.md) | Immutable stop report, authorized list, session/run correlation |
| [Observability](./observability.md) | Structured logs, trace spans, dashboard metrics, SLO and alert evidence |

## Shared rules

- REST JSON, camelCase, UTC ISO-8601 timestamps; UUIDs are opaque identifiers,
  not authorization tokens. Unknown request properties are rejected.
- All application routes require a valid F2 session (`401` otherwise). Resource
  authorization precedes data reads. Use `404` for unknown/inaccessible private
  resources and `403` for authenticated callers lacking an operations privilege.
- F4's owner/current-original-group access checks still apply to run reads.
  Group creator/business/admin status alone does not grant raw diagnostics.
  An explicitly provisioned server-side diagnostics privilege is required for
  cross-owner operations access; an assessor login is read-only and separately
  provisioned. A run ID or report link cannot bypass these checks.
- JSON mutations require F2 CSRF/Origin checks and accept at most 16 KiB.
  Private responses use `Cache-Control: no-store`.
- Errors use `application/problem+json` with `status`, `title`, `type` and a
  safe `code`. Do not return stack traces, secrets or private content in errors.
- List queries accept `limit` (default 20, range 1–50) and an opaque `cursor`.
  Cursors bind resource/filter/order/last key and do not grant access; malformed
  or mismatched cursor/limit/time filters return `400 invalid-pagination`.
  Empty authorized collections return `200` with `items: []`, `nextCursor: null`.
  Every page rechecks authorization; unauthorized records never affect totals.
- `503 diagnostics-unavailable` means a failed source, not an empty successful
  result. Report creation/storage failure yields safe `500`/`503` with no partial
  commit. Collector downtime alone does not roll back a committed report/Save.
- No new packages, infrastructure, database migrations, deployments or real
  alert notifications are executed/authorized merely by these contracts.
