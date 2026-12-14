# Graph 1 internal operations - target contract

These are approved target behaviors. The initial claim, lease renewal, context
read, proposal write, failure and repair reservations, candidate completion and
basic fail-closed recovery are implemented. The full active-time ledger below
is not implemented.
The wire details below can be used for focused contract tests.
Remaining details identified below must be resolved before tests or
implementation depend on them.

The context and claim endpoints read their dedicated credential from `Graph1:WorkerSecret`
(`Graph1__WorkerSecret` as an environment variable), requires HTTPS, and fails
closed if it is missing or matches `MCP:SecretKey`. Configure it using a secret
store; never commit a credential. Reverse-proxy deployments must make the
original HTTPS scheme available to ASP.NET Core.

The base path is `/internal/agent/runs/{runId}`. These are service-to-service
operations, not additional model-callable MCP tools. Requests use TLS and JSON;
request objects are closed and responses use `Cache-Control: no-store`.

## Authentication and lease

Use `X-MCP-Secret-Key` with a dedicated credential authorized for the worker
role. The existing MCP secret alone is not evidence that role separation has
been implemented. An authenticated worker may claim a pending command without
a run capability; knowing a command ID is neither a secret nor proof that the
worker received the message from RabbitMQ.

All other operations require the service credential and `X-Run-Capability`.
Writes, including lease renewal and counter reservations, additionally require
`X-Lease-Id` and `X-Fencing-Token`. Core resolves the owner and group from
trusted storage and checks the run, capability, context, current lease and
fence as appropriate. A capability for one run or lease cannot authorize
another. The capability is not a replacement for user authorization.

The capability is a cryptographically strong opaque token; Core stores only its
hash and binds it to the run and lease. Its server-side validity does not
outlive the lease. Renewing a valid lease extends the same capability's
server-side validity without rotating the token. Neither service credentials
nor capability headers or token-bearing response bodies may enter logs, traces,
prompts, broker messages or browser responses.

### Claim and renewal

`POST /claims` accepts the closed body `{"commandId": "<uuid>"}`. Core
validates the pending command and context and atomically issues one lease,
fencing token and capability. Success is `200` with:

```json
{
  "leaseId": "00000000-0000-4000-8000-000000000001",
  "fencingToken": "1",
  "expiresAt": "2026-12-20T09:00:30Z",
  "capability": "<opaque-token>"
}
```

`leaseId` is a UUID, `fencingToken` is a positive integer represented as a
string, and `expiresAt` is UTC. The initial lease lasts 30 seconds; heartbeat
approximately every 10 seconds, including while awaiting the model. The Core
database clock decides whether the lease remains valid.

`POST /lease-renewals` accepts `{}` and on success returns `200` with
`{"expiresAt": "<UTC timestamp>"}`. It requires the capability, current lease
and fencing token. An expired or revoked lease cannot be renewed, and renewal
does not reset limits. A stale worker cannot commit even if a previously sent
provider request later finishes. On expired claimed-worker lease, recovery
fails the run with `worker-interrupted` rather than rerunning the graph. The
worker lease is capped at 90 seconds after claim; expiry at that deadline is
recorded as `candidate-time-limit`. This wall-clock bound is not the complete
active-time ledger specified below.

## Operations and payloads

| Method and suffix | Request | Successful response and effect |
| --- | --- | --- |
| `GET /context` | No body | `200`, closed object containing `dates` and `dailyWindow` from the run snapshot. Member hints remain in `get_profile`. |
| `POST /proposal` | The closed model proposal itself, containing `candidates` and `dayFramework`. | Core independently validates and persists it; `200` with `{"proposalVersion": "<uuid>"}`. |
| `POST /candidate-completions` | `{"proposalVersion": "<uuid>"}` | Core checks trusted staging and commits both snapshots and ready state atomically; `200` with `{"status": "awaiting_candidate_confirmation"}`. |
| `POST /failures` | `{"code": "<allowed-code>"}` | Record a safe failure code under the current lease; return `204`. Raw exceptions, prompts and profiles are not accepted. |
| `POST /repair-reservations` | `{"attemptId": "<uuid>"}` generated before the provider call. | Core atomically reserves a repair round and returns `{"repairRound": 1}` or `{"repairRound": 2}`; repeat IDs are idempotent. |

`proposalVersion` identifies a particular stored proposal, not its schema
version. Schema version is separate Core-managed metadata and is not added to
the closed model proposal. A completion cannot substitute worker-supplied
menu, prices or catalog values for Core's staged data. Core checks that the
proposal, staging, owner, member set, lease and fence still match and that
relevant catalog data has not changed. A relevant change fails the run with
`candidate-catalog-changed`; there is no second `get_menu` call.

The worker failure allowlist is `insufficient-candidates`,
`candidate-repair-limit`, `candidate-time-limit`, `candidate-tool-limit`,
`provider-unavailable`, `model-input-too-large`, `worker-interrupted` and
`synthetic-fixture-required`. Catalog changes and dispatch timeouts are recorded
by Core, not accepted from workers. An exhausted reservation returns `409
repair-limit-reached`.

The recovery job runs approximately every five seconds. It fails expired leases
and dispatches older than five minutes without retrying model calls. PostgreSQL
`track_commit_timestamp=on` is required for new runs and claim deadlines; if it
is disabled or an intent's timestamp is unavailable, recovery fails unclaimed
runs closed. Do not enable this setting or apply migrations to shared databases
without separate approval.

## Internal errors and duplicates

Use safe `application/problem+json` with `type`, `title`, `status`, `detail`,
`instance`, and `code`; the HTTP and body status agree. The public MCP-style
problem URI convention uses the `.example` placeholder. Internal errors must
not expose credentials, capability, raw output, profile or exception details.
An internal `401` includes an authentication challenge appropriate to the
actual service authentication scheme.

| HTTP | Code | Condition |
| --- | --- | --- |
| `400` | `invalid-internal-request` | Invalid JSON, header or body format. |
| `401` | `service-unauthenticated` | Invalid worker credential. |
| `403` | `run-capability-invalid` | Missing, invalid or revoked capability. |
| `404` | `internal-run-not-found` | Run or command not found for an authorized caller. |
| `409` | `command-not-claimable` | Command already claimed, terminal or past its deadline. |
| `409` | `lease-not-current` | Lease expired or fencing token is stale. |
| `409` | `proposal-not-current` | Proposal or staging version no longer matches. |
| `422` | `invalid-candidate-proposal` | Proposal violates schema, limits or references. |
| `500` | `internal-error` | Unexpected internal or storage failure. |
| `503` | `internal-dependency-unavailable` | A known dependency is unavailable. |

Unexpected storage failures use a safe `500`, not a success-shaped response.
Mapping to public errors depends on phase: for example, one invalid proposal
does not become `candidate-repair-limit` until the available repairs are
exhausted. Do not expose run existence or context to an unauthenticated caller.
When a recognizable capability is bound to an expired lease, the stale-lease
condition is `409 lease-not-current`; missing, invalid or revoked capability
is `403`. Exact precedence for other simultaneous errors remains open.

A duplicate command cannot obtain a second active lease. The worker ACKs
`command-not-claimable` without running the graph again: Core returns it only
when the command is already claimed, terminal, or durably failed at its
dispatch deadline. An active lease that later expires is handled by recovery.
The response does not distinguish these cases.
When an authorized caller with a still-valid capability, lease and fence repeats
completion for the same already-committed proposal, return the same success
without writing snapshots again. An expired or stale lease never gets to write;
redelivery after expiry must use the safe terminal outcome instead. Test the
commit/expiry and duplicate-delivery races.

## Reservations and active time

Core atomically reserves up to 12 tool-call slots per run after service/run
authorization and before argument validation or execution. Malformed authorized
calls consume a slot. Once the limit is reached, reject and audit further
attempts without incrementing the reserved counter beyond 12. Unauthorized
requests do not change counters.

Core reserves each repair before its provider call, with at most two rounds
across the run; initial generation is not a repair. A unique
`(runId, attemptId)` identifies each worker-generated attempt UUID. First
reservation increments atomically; repeating that attempt returns the existing
reservation without another increment. A reservation remains consumed if the
provider fails or the worker crashes. It does not authorize another model
call: no automatic provider retry, and crash recovery fails closed. Network
failure cannot prove whether the provider received a call; exactly-once
external model execution is not guaranteed.

Core owns the durable active-time ledger. Record segment start, end and kind,
serialize ledger updates per run and union overlapping intervals before
charging them. Count Core/worker work, validation, persistence, tools, provider
wait and repair, including Core work before and after the queue; exclude
outbox/queue, user-confirmation and client GET/replay waits. Start the provider
wait before sending its request and end it on response or timeout. Enforce the
remaining 90-second budget before work or repair and before ready commit.

Use the database clock for cross-process decisions and a process-monotonic clock
for local timeouts; do not trust model/client timing. A watchdog must prevent
late commits when an open segment exceeds the budget. A crash mid-segment fails
the run rather than resuming with missing accounting. Database time is a wall
clock, not inherently monotonic: detect and test clock anomalies and fail
safely if elapsed time cannot be established. Exact segment start/end
transactions, overlap algorithm, watchdog authority and anomaly handling
remain to be specified and verified; the ledger is not implemented.

Logs and traces may include safe error codes, correlation IDs and durations.
They must not contain credentials, capabilities, profiles, prompts, raw model
output or exception details that expose them. Staging and outbox retention
after a terminal run remains to be specified; cleanup must not remove data
still needed by a run or change the approved idempotency-key lifetime.

See [Graph 1 decisions](../../implementation/feature-4-graph1-decisions.md)
and the [candidate contract](graph1-candidates.md).
