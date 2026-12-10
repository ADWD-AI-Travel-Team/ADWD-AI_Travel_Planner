# Feature 3 — Groups, Invitations, and Budgets Implementation Plan

Status: proposed implementation sequence | Contract target: F3 reviewed API
contracts | Implementation, migration, and tests are pending.

This plan follows the F3 specification and endpoint contracts. It does not
authorize applying migrations to a database. Resolve the review gates below
before implementing any behavior that depends on an assistant-derived contract
detail.

## 1. Scope and invariants

Implement the 11 operations in
[`docs/contract/feature-3/README.md`](../contract/feature-3/README.md):

- Group create, list, and detail.
- Creator-only group-total updates and self-only member-cap updates.
- Invitation preview, create/rotate, revoke, and explicit accept.
- Session-scoped active-group read, set, and clear.
- F4/F7 readiness integration and F6 current-context validation.
- Replace the existing sample-only F3 screens with API-backed behavior.

Keep these invariants:

- The authenticated session supplies account identity. Never accept caller
  identity or a target member ID in a request.
- A group has 1–8 members including creator. Creator membership is created
  atomically with the group; an invitation acceptance cannot add a ninth
  member, including during concurrent accepts.
- Only the creator changes group total or manages invitation links. Each
  member, including the creator, changes only their own cap.
- `null` is unset; zero is configured. Readiness and lowest cap are derived
  from current trusted data.
- Group revision begins at 1 and increments exactly once for a new member or a
  real cap/total change. No-op and rejected requests do not increment it.
- Budget writes require `expectedRevision`. Mutations use scoped
  `Idempotency-Key` receipts with a 24-hour lifetime; replay requires current
  authentication and authorization.
- Invitation secrets are cryptographically random, stored only as a hash in
  `group_invitations`, delivered in a URL fragment, and never written to logs.
  Any response receipt containing a secret is encrypted at rest with its key
  held outside the database.
- Active group is session selection, not authorization. It never retargets an
  existing planning session.
- Unready groups cannot start F4/F7 planning. A membership change after
  planning starts makes F6 return `409 planning-context-changed`; cap/total
  changes are evaluated against current values.
- Do not add transfer, leave, kick, delete, email/SMS delivery, chat, shared
  drafts, or collaborative editing.
- Do not weaken existing tests, add a new framework/database, commit secrets,
  run a live migration, deploy, commit, or push as part of this plan.

## 2. Current repository baseline

| Area | Observed state | Implementation consequence |
| --- | --- | --- |
| Web API | `MeController` resolves the session cookie through `IAuthService`, validates CSRF/Origin on writes, and maps errors to Problem Details. `ApiExceptionHandler` returns a safe 500. `Program.cs` rejects unknown JSON properties and wires controllers/MediatR. | Reuse the session/security/error patterns; keep F3 business logic out of controllers. Add explicit stable F3 error-code mapping rather than broad catches. |
| Authentication | `AuthService.GetAccountIdForSessionAsync` verifies session hash, expiry/revocation, and `User.Status == "active"`. | Reuse this boundary for disabled-account behavior; do not derive identity from F3 body/path fields. |
| Application | Application uses MediatR handlers and a FluentValidation pipeline. Existing repository ports live under `Application/Abstractions/Repositories`. | Add F3 commands/queries, validators, DTOs, and ports following these patterns. |
| Persistence | PostgreSQL + EF Core are registered in Infrastructure. `AppDbContext` has no F3 DbSets/configurations. `Session.ActiveGroupId`, its configuration, and the initial migration's `sessions.active_group_id` column already exist. No F3 group tables/entities were found. | Reuse the existing active-group field. Add its relationship to the new group table only after reviewing the current migration/model snapshot. Add one reviewed F3 migration; do not auto-apply it. |
| Tests | `AITravelPlanner.ContractTests` uses xUnit 2 and `WebApplicationFactory`; the auth tests replace `IAuthService` with a fake. There are no F3 tests or database integration-test packages in the test project. | Add F3 HTTP contract tests using the existing host pattern. Investigate an isolated PostgreSQL test environment for locking/transaction tests; do not silently add a database or test dependency. |
| Frontend | `GroupsPage`, `GroupDetailPage`, and `GroupInvitationPage` are explicitly sample-only. `apiClient` uses `/api` (rewritten by Vite) and injects CSRF on non-GET requests. The current invitation route is protected and embeds `:token` in the path. | Replace sample state with typed API calls. Change invitation routing to `/group-invitations#token=...`; preview must be accessible before sign-in, while accept requires authentication. Add correct idempotency-key lifecycle and safe error states. |
| Contracts/schema | F3 contracts define 11 operations. The F3 schema documents a new `group_mutation_receipts` table for encrypted 24-hour replay. | Keep code, tests, migration, and schema aligned; implementation must not claim a migration has run merely because one is generated. |

Primary references:

- [F3 specification](../Specs/feature-3-groups-invitations-and-budgets.md)
- [F3 contracts](../contract/feature-3/README.md)
- [Consolidated database schema](../database/schema.md)
- [F3 UI preview](../../src/WebFrontend/src/pages/GroupsPage.tsx)
- [F3 persistence baseline](../../src/Infrastructure/Persistence/Contexts/AppDbContext.cs)
- [F3 contract-test baseline](../../tests/AITravelPlanner.ContractTests/AuthHttpContractTests.cs)

## 3. Review gates before implementation

1. **Approve assistant-derived contract details.** Confirm the group-name
   length (1–80), allowing a member to clear their own cap with `null`,
   blocking invitation creation/rotation when the group is full, an
   unpaginated `GET /groups`, unauthenticated read-only invitation preview,
   and nondisclosing `404` for nonmember group reads. These were written as
   contract defaults, not separately selected product decisions.
2. **Confirm scope alignment.** Group-only planning is narrower than the
   course brief's individual-or-group budget scope. Obtain the instructor/PO
   decision before claiming full brief compliance or extending F4/F7 around
   this assumption.
3. **Approve the receipt-encryption key lifecycle.** The encrypted receipt
   response may contain an invitation URL. Select a durable key source outside
   the database, define rotation/recovery across deployments, and ensure the
   key is not delivered to React, committed, or written to logs. Do not store
   the plaintext invitation token in a database column to simplify retries.
4. **Approve the isolated PostgreSQL test approach.** Capacity, uniqueness,
   transaction rollback, and concurrent revision behavior require PostgreSQL
   semantics. Identify an isolated test database or approve test infrastructure
   before adding packages or credentials.
5. **Review the generated migration against the checked-in model/schema.**
   Production or shared-database application requires explicit approval; this
   plan does not run it.

If a gate changes a wire behavior, update the F3 spec and contract first, then
update tests and implementation. Do not silently diverge from the reviewed
contract.

## 4. Delivery sequence

### Phase 0 — Baseline and contract review

1. Work on a dedicated F3 implementation branch after the documentation is
   reviewed; keep implementation separate from this plan.
2. Run the repository checks before code changes and record pre-existing
   failures without weakening tests.
3. Review the F3 decisions, including the five gates above. Confirm the
   frontend origin and receipt-key configuration source for each environment.
4. Inspect the active `AppDbContext` migration/snapshot and target schema.
   Verify whether `sessions.active_group_id` currently has an FK; do not infer
   database state from the entity property.
5. Confirm the available isolated PostgreSQL test setup. Do not point tests at
   a shared or production database.

**Gate:** Team/PO decisions, security configuration, and test-database scope
are recorded; no migration has been applied.

### Phase 1 — Write contract and application tests first

Add focused coverage in `tests/AITravelPlanner.ContractTests` using
`WebApplicationFactory` and the established fake-auth/CSRF helper pattern.
Keep business-rule tests in the existing test project unless the repository
introduces an approved separate unit-test project.

Cover:

1. **Session and request security**
   - Missing, expired, revoked, or disabled account returns `401`.
   - Missing/invalid CSRF or disallowed Origin returns `403` with no writes.
   - Identity fields in JSON are rejected; account identity comes from session.
   - Unknown properties/query keys, malformed JSON, and invalid ID/key shapes
     return the documented Problem Details response.
2. **Groups and authorization**
   - Create returns one creator membership, revision 1, total, and null cap;
     no active-group selection is silently changed.
   - List is scoped to the current account and active selection to the current
     session.
   - Nonmembers cannot read group details; a member without creator role
     cannot change total or manage invitations.
   - Member detail exposes display name/role/cap but no email, account ID,
     membership ID, or joined time.
3. **Budget rules and revisions**
   - Totals/caps accept integer VND 0–1,000,000,000; null differs from zero.
   - Only creator changes total; `members/me/cap` changes only caller cap.
   - `budgetReady` and lowest cap are derived, including one-member groups.
   - No-op, rejected, and stale-revision requests preserve the correct state;
     stale requests return `currentRevision`.
   - Clearing an own cap to null, if approved, makes the group not ready and
     increments revision only on a real change.
4. **Invitations**
   - Preview does not create membership and returns no budgets/member list.
   - Token fragment is passed in JSON only; hash storage, rotation, seven-day
     expiry, revoke, existing-member replay, and full-group behavior match the
     contract.
   - Capacity under concurrent accept cannot reach 9; only a new membership
     increments revision.
   - Token and invitation URL are absent from logs and plaintext persisted
     receipt fields.
5. **Idempotency and atomicity**
   - Matching same-key/body retry returns the original status/body without a
     second write; different body under a live key returns 409.
   - Authorization is rechecked before replay; replay is resolved before
     expected-revision comparison.
   - A failed group create/rotation/accept/update leaves no partial group,
     membership, revision, invitation, or receipt.
   - Receipt encryption/decryption works across the supported application
     lifetime and expired receipts can be purged after 24 hours.
6. **Active selection and planning boundaries**
   - Set/clear is scoped to one session; invalid membership selection leaves
     the previous value unchanged; an invalid stored selection is cleared.
   - F4/F7 return `422 budget-not-configured` before run/draft creation.
   - F6 returns `409 planning-context-changed` after a membership change since
     planning start; cap/total changes use current values and existing V4
     validation.

For PostgreSQL-only concurrency behavior, add integration tests only after the
isolated test database is approved. A fake repository is not evidence that
database locks, uniqueness, transactions, or EF migrations behave correctly.

**Gate:** Contract tests fail against the missing F3 implementation for the
expected reasons; tests remain deterministic and do not call production
services or databases.

### Phase 2 — Domain and EF persistence

1. Add domain entities/value rules for `Group`, `GroupMembership`,
   `GroupInvitation`, and the idempotency receipt boundary. Use the existing
   `Domain.Entities`/`BaseEntity` conventions where appropriate.
2. Preserve creator role as derived from `groups.creator_account_id`; do not
   duplicate it in membership rows. Enforce one membership per
   `(group_id, account_id)`.
3. Add EF configurations and DbSets for the four F3 persistence concerns.
   Map VND bounds, revision lower bound, unique token hash, one unrevoked
   invitation per group, and unique receipt scope/key. Keep expiry checks in
   acceptance logic, not a time-dependent partial index.
4. Add the nullable `sessions.active_group_id` relationship to `groups` with
   restrictive deletion semantics; preserve per-session selection.
5. Generate and review an additive migration for F3 tables/indexes/FKs. Compare
   the resulting model snapshot with `docs/database/schema.md` and
   `docs/database/feature-diagrams.md`.
6. Keep database transactions explicit for group + creator membership,
   invite rotation, accept + membership + revision, budget mutation + revision
   + receipt, and active-group update.
7. Store only SHA-256 invitation token hashes in `group_invitations`.
   Persist idempotency response bytes as authenticated ciphertext; keep the
   encryption key external to PostgreSQL and out of logs/test fixtures.

**Gate:** Entity/configuration tests, model snapshot, migration review, and
isolated PostgreSQL tests pass. No shared/live database migration is applied.

### Phase 3 — Application commands, queries, and idempotency

1. Add repository ports and handlers under the existing Application patterns
   for group create/list/detail, total/cap updates, invitation preview/create/
   revoke/accept, and active-group read/set.
2. Keep authorization checks and business rules in handlers/domain services,
   not controllers. Resolve caller ID through the authenticated session
   boundary and check the account is active for protected operations.
3. Build one trusted group-budget-context query used by F4/F7/F6. Derive
   readiness, current members, caps, lowest cap, and group total on the server.
4. Implement group locking/concurrency around capacity and revision changes.
   A successful new join, changed cap, or changed total increments the group
   revision once in the same transaction. Same-value updates and rejected
   writes do not.
5. Implement invitation token generation, hash lookup, expiry comparison
   (`now >= expiresAt` is expired), revocation, capacity validation, and
   explicit acceptance. Preview remains read-only.
6. Implement idempotency with canonical semantic request fingerprints, scoped
   keys, 24-hour receipts, authenticated response encryption, and replay only
   after current authentication/authorization. Handle duplicate concurrent
   key insertion explicitly; do not hide failures with broad catches.
7. Add explicit safe result/error types for `invalid-name`, `invalid-amount`,
   `group-full`, `stale-revision`, `idempotency-key-reused`,
   `invitation-unavailable`, and `budget-not-configured`.

**Gate:** Application tests cover permissions, no-op/revision semantics,
idempotency replay, token handling, readiness, and atomic outcomes.

### Phase 4 — Web API endpoints and Problem Details

1. Add request/response DTOs under `src/WebApi/Contracts/` and controllers
   following the existing MVC patterns; do not return EF entities.
2. Implement the exact routes/methods in the F3 contract. Keep session
   identity server-derived; cap updates target `/members/me/cap`.
3. Reuse CSRF/Origin validation and `Cache-Control: no-store`. Enforce
   `Idempotency-Key` on every mutating route except the read-only preview.
4. Map errors to the documented RFC 9457 types/status/code, including
   nondisclosing group/invitation `404`, role-based `403`, stale/idempotency
   `409`, and field-validation `400/422`.
5. Enforce safe error precedence and replay rules. Do not return membership,
   budget, token, or receipt data before authorization.
6. Keep invitation-preview `POST` safe/read-only and usable before sign-in;
   invitation accept requires an enabled session and explicit user action.
7. Use the existing exception boundary for unexpected failures. Log safe
   correlation/error identifiers only; never log tokens, invitation URLs,
   passwords, idempotency response plaintext, or SQL.

**Gate:** All F3 HTTP contract tests pass through the real WebApplication
pipeline and assert exact status, media type, no-store, and safe response
shape.

### Phase 5 — F4/F7/F6 integration

1. F4 run creation resolves the selected active group from the authenticated
   session, checks `budgetReady`, and persists the planning-session start
   member/budget context before any model/tool calls.
2. F7 manual draft creation uses the same server-side active-group/readiness
   query and creates no draft if the group is unready.
3. F6 compares current membership with the planning-session start membership.
   A membership difference returns `409 planning-context-changed` without
   publication. Cap/total-only changes are checked against current values and
   existing V4 errors.
4. Never accept group/user/member IDs or budget values from model output or
   request bodies as authority. Preserve the existing run-scoped traveler
   aliases and private-draft boundary.
5. Add cross-feature acceptance tests proving that an active-group change
   cannot retarget an existing planning session and group operations do not
   publish drafts.

**Gate:** F4/F7/F6 integration tests verify no run/draft on unready groups,
membership-change conflicts, and Save against current budget values.

### Phase 6 — Connect the F3 frontend preview to the API

1. Add typed functions under `src/WebFrontend/src/apis/` for every required
   F3 operation. Use the existing `/api` client/proxy and parse RFC 9457
   `code`/field errors without converting failures into empty success.
2. Add a mutation helper that creates one UUID idempotency key per user
   action and reuses it on transport retries; do not generate a new key for
   each retry attempt. Include `expectedRevision` on budget/cap updates.
3. Replace sample arrays, preview selectors, and local `useState` mutations in
   `GroupsPage`, `GroupDetailPage`, and `GroupInvitationPage` with API reads,
   writes, loading/retry/error states, and server response data.
4. Change the invitation route to the fragment form
   `/group-invitations#token=...`. Read the token without sending it in a path,
   query, analytics event, or log. Preview first; if signed out, preserve the
   invitation flow through sign-in; submit accept only after explicit Join.
5. Show creator/member permissions and budget readiness from server results.
   Never display email, joined time, private drafts, or pretend a failed API
   call succeeded.
6. Clear a stale active-group selection when the server reports it cleared;
   do not store account-wide active selection in browser local storage.
7. Ensure the invitation-preview request does not need CSRF or an idempotency
   key. If the existing interceptor makes that request obtain CSRF
   unnecessarily, add a typed opt-out rather than weakening CSRF for other
   mutations.

**Gate:** Browser verification uses a test backend and demonstrates group
create → own-cap setup → active selection → invitation preview → sign-in →
explicit join → detail update, including expiry/revoke/full-group/error states.

### Phase 7 — Full verification and completion

Run repository checks from the repository root:

```bash
bash scripts/check-lint.sh
bash scripts/check-format.sh
bash scripts/check-types.sh
bash scripts/check-tests.sh
```

Run frontend checks from `src/WebFrontend`:

```bash
npm run lint
npm run build
```

Then review the final diff and test evidence for: no raw token/log leakage,
correct membership/privacy errors, correct revision and retry behavior,
concurrent capacity protection, no unready planning start, no draft leakage,
no invented frontend state, no test weakening, no committed secrets, and no
migration applied to a shared/live database.

**Gate:** All checks pass, unresolved contract decisions are approved, and an
isolated PostgreSQL run verifies database-specific concurrency/rollback.
Document any unavailable infrastructure as unverified, not passed.

## 5. Suggested commit boundaries

1. `test(f3): add group and invitation contract coverage` — HTTP tests and
   application rule tests; preserve red results until implementation.
2. `feat(f3): add group persistence and budget context` — entities, EF config,
   repository, generated migration, readiness and revision rules.
3. `feat(f3): implement group and budget endpoints` — create/list/detail,
   active group, total and own-cap routes.
4. `feat(f3): implement secure invitation lifecycle` — preview/create/rotate/
   revoke/accept, token hashing, encrypted idempotency replay, capacity checks.
5. `feat(f3): enforce group context in planning` — F4/F7 readiness and F6
   membership/current-budget checks.
6. `feat(f3): connect group UI to API` — typed client, API-backed screens,
   fragment invitation flow and error handling.
7. `docs(f3): record implementation and verification results` — update
   completion status only after observing actual results.

Keep migrations and source behavior changes in focused commits. Do not apply a
migration to any database without explicit approval.

## 6. Completion checklist

- [ ] Contract-derived HTTP and application tests are written and pass without
  weakening assertions.
- [ ] Group/creator membership and invitation acceptance are atomic.
- [ ] Group capacity, idempotency, revision, and token secrecy are verified
  with isolated PostgreSQL tests.
- [ ] All eleven F3 operations match the contracts and enforce session-based
  authorization.
- [ ] Active group is session-scoped and never retargets an existing plan.
- [ ] F4/F7 block unready groups before creating runs/drafts.
- [ ] F6 detects changed membership and validates current cap/total values.
- [ ] F3 UI has no sample-only behavior and the invitation flow uses fragments.
- [ ] Repository and frontend checks pass; test/database limitations are
  reported accurately.
- [ ] Schema docs, generated migration, contracts, and implementation agree.
- [ ] No migration was applied to a shared/live database without approval.

## 7. Out of scope

This plan does not implement group transfer/deletion/leave/kick, notifications,
payments, email delivery, public discovery, group chat, collaborative schedule
editing, or a full approval of the course brief's individual-budget scope.
