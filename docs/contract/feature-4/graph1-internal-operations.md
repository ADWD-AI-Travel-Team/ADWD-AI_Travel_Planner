# Graph 1 internal operations - working contract

Status: **draft**. These operations are a target design, not implemented
endpoints. Request/response schemas, service authentication headers, capability
format, error mappings and counter/time accounting must be completed and
reviewed before dependent contract tests or implementation.

The base path is `/internal/agent/runs/{runId}`. These are service-to-service
operations and are not additional model-callable MCP tools.

| Method and suffix | Approved responsibility |
| --- | --- |
| `POST /claims` | Accept `commandId`; verify the pending command and atomically issue a lease, fencing token and time-limited run capability. |
| `POST /lease-renewals` | Renew a valid lease/capability without resetting run counters. |
| `GET /context` | Return the minimum run dates and daily window; member profile hints remain in `get_profile`. |
| `POST /proposal` | Accept the model proposal; Core independently validates and persists it and returns a Core-generated UUID `proposalVersion`. |
| `POST /candidate-completions` | Accept `proposalVersion`; Core validates context and trusted staging and atomically commits snapshots and ready state. Worker-supplied menu/price values are not authoritative. |
| `POST /failures` | Record an allowed safe failure code when the worker still has a valid lease. |

The initial claim requires authenticated worker role and a valid pending
command, not a pre-existing run capability. Command ID is not a secret or
proof of message delivery. All other operations require service authentication
and a run-scoped capability; writes also require the current lease and fencing
token. Core resolves owner/group from trusted data and checks authorization and
membership; it does not trust worker-supplied identity. Capability material
must not enter broker messages, prompts, logs or browser responses.

Core stages trusted menu and catalog data during the single `get_menu` call,
associated with the run, proposal and lease. A completion must match that
staging and must fail if relevant catalog data has changed. No second
`get_menu` call or worker-provided prices may substitute for staging.

Core atomically reserves up to 12 tool-call slots per run after service/run
authorization and before argument validation or execution; malformed
authorized calls consume a slot. Once the limit is reached, reject and audit
further attempts without incrementing the reserved counter beyond 12.
Unauthorized requests do not change counters.

Core also reserves each repair round before the model repair call. The initial
generation is not a repair; a reserved round remains consumed on provider
failure or worker crash. At most two rounds are available across the run.
Reservations require appropriate current lease/fencing and must be atomic;
retries and duplicate messages must not reset counters. The repair-reservation
wire operation remains to be specified.

The 90-second active budget includes Core/worker run processing, validation,
persistence, tool calls, provider wait and repair. It excludes time waiting in
outbox/queue, for user confirmation, and for client GET/replay. Record active
segments durably and accumulate without double-counting overlaps. Core must
enforce the remaining budget before work starts and prevent results completing
after the deadline from committing. Do not trust model/client timing or reset
the budget on lease renewal, retries or redelivery. A worker crash mid-segment
fails the run rather than resuming with missing accounting. Clock
synchronization and the exact durable accounting protocol remain to be designed
and tested.

See [Graph 1 decisions](../../implementation/feature-4-graph1-decisions.md)
and the [candidate contract](graph1-candidates.md).
