# Feature 3 API contracts — groups, invitations, and budgets

Status: reviewed contract target; implementation, migration, and tests are
pending. These contracts are normative for F3. If implementation differs, the
implementation is wrong; amend a contract in a separately reviewed change
before changing behavior.

The matching product specification is
[`docs/Specs/feature-3-groups-invitations-and-budgets.md`](../../Specs/feature-3-groups-invitations-and-budgets.md).
The local Vietnamese copy is under `knowledge/Specs/` and is Git-ignored.

## 1. Operations

| Method and path | Contract |
| --- | --- |
| `POST /groups` | [Create group](post-groups.md) |
| `GET /groups` | [List my groups](get-groups.md) |
| `GET /groups/{groupId}` | [Get group detail](get-groups-groupId.md) |
| `PUT /groups/{groupId}/budget` | [Update group total](put-groups-groupId-budget.md) |
| `PUT /groups/{groupId}/members/me/cap` | [Update my cap](put-groups-groupId-members-me-cap.md) |
| `POST /group-invitations/preview` | [Preview an invitation](post-group-invitations-preview.md) |
| `POST /groups/{groupId}/invitations` | [Create or rotate an invitation](post-groups-groupId-invitations.md) |
| `DELETE /groups/{groupId}/invitations/current` | [Revoke the current invitation](delete-groups-groupId-invitations-current.md) |
| `POST /group-invitations/accept` | [Accept an invitation](post-group-invitations-accept.md) |
| `GET /me/active-group` | [Get active group](get-me-active-group.md) |
| `PUT /me/active-group` | [Set or clear active group](put-me-active-group.md) |

## 2. Shared request and response conventions

- Paths are unversioned. JSON is UTF-8; JSON property names are case-sensitive.
- All successful responses use `application/json`, except `204`, which has no
  body. Every response sets `Cache-Control: no-store`.
- All endpoints reject unknown query parameters. Endpoints with JSON bodies
  reject malformed JSON and unknown properties with `400`.
- Unknown response fields may be ignored by clients.
- Every endpoint except invitation preview requires a valid authenticated
  session. The account ID comes only from that session; clients cannot provide
  an account ID or select a member to mutate.
- A disabled account is unauthenticated for F3 and receives `401`. Existing
  membership is retained and still counts toward the eight-member maximum.
- On a protected request, if the session's active group is no longer a current
  membership, clear only that session selection before continuing; it never
  grants authorization.
- Every state-changing request requires `X-CSRF-TOKEN`; when `Origin` is
  present it must exactly match the configured frontend origin. A missing or
  invalid token or disallowed origin returns `403` with no state change.
- Every mutation other than invitation preview requires a canonical UUID
  `Idempotency-Key`. Missing or malformed keys return `400`.
- Invitation preview is read-only, may be called before sign-in, and does not
  require CSRF or an idempotency key. It returns no member list or private
  budget data.
- Group detail and group mutations do not disclose whether a group exists to a
  nonmember: unknown and nonmember group IDs return the same `404`. The
  active-group setter returns `403` if the requested non-null group is unknown
  or the caller is not its member, as specified by AC7.

## 3. Resources

### `GroupSummary`

| Property | JSON type | Rule |
| --- | --- | --- |
| `groupId` | UUID string | Opaque public group identifier. |
| `name` | string | Trimmed display name. |
| `role` | string | `creator` or `member`, derived by the server. |
| `totalBudgetVnd` | integer or null | VND; null is possible only for legacy/unconfigured data. |
| `currentMemberCapVnd` | integer or null | Cap of the authenticated member. |
| `revision` | positive integer | Current membership/budget-context revision. |
| `memberCount` | integer | Current membership count, including creator. |
| `budgetReady` | boolean | True iff total is configured and every current member cap is configured. |
| `isActive` | boolean | Whether this group is selected in this session. |

### `GroupDetail`

Contains all `GroupSummary` properties except `isActive`, plus:

| Property | JSON type | Rule |
| --- | --- | --- |
| `createdAt` | UTC timestamp | Server-generated. |
| `lowestMemberCapVnd` | integer or null | Null if any current member cap is unset; otherwise the minimum, including zero. |
| `members` | `GroupMember[]` | All current group members, maximum 8. |

Each `GroupMember` has `displayName` (string), `role` (`creator` or `member`),
`capVnd` (integer or null), and `isCurrentMember` (boolean). Exactly one row
has `isCurrentMember: true`. Responses never include email, account ID,
membership ID, or joined time.

`budgetReady` is computed by the server; clients cannot set it. A member cap is
configured when it is a number, including `0`; null means unset. Total and caps
are integer VND values from `0` through `1,000,000,000`.

### Invitation resources

`InvitationPreview` has `groupName`, `memberCount`, `maxMembers` (always 8),
`expiresAt`, and `joinAvailable`. It contains no token, group ID, member list,
email, or budget.

An `InvitationCreated` response has `invitationId` (opaque UUID),
`invitationUrl` (absolute frontend URL), and `expiresAt`. The secret is a
32-byte cryptographically random base64url token without padding (43 characters).
The URL is `<configured-frontend-origin>/group-invitations#token=<token>`,
where the configured origin includes its scheme (for example
`https://app.example`).
The token is in the fragment, so it is not sent in the page request or HTTP
Referer. The frontend reads the fragment and sends the token only in JSON to
preview/accept endpoints after user action. The database invitation row stores
only the SHA-256 token hash. Redact invitation URLs/bodies from logs, traces,
analytics, and evidence.

## 4. Problem Details and error precedence

All application errors use RFC 9457 `application/problem+json` with `type`,
`title`, `status`, `detail`, and `instance`. `status` equals the HTTP status;
`instance` contains the API path only and never a token. A `code` extension
contains the stable machine-readable code. Validation errors may include an
`errors` object keyed by canonical property names. Never return exception
details, SQL, stack traces, secrets, or rejected token values.

| Problem `type` | Status | Applicable codes |
| --- | ---: | --- |
| `https://ai-travel.example/problems/validation` | 400 | `invalid-json`, `unknown-property`, `unknown-query`, `invalid-id`, `invalid-idempotency-key` |
| `https://ai-travel.example/problems/validation` | 422 | `invalid-name`, `invalid-amount`, `invalid-token-format`, `invalid-input` |
| `https://ai-travel.example/problems/unauthenticated` | 401 | `authentication-required` |
| `https://ai-travel.example/problems/csrf` | 403 | `security-validation-failed` |
| `https://ai-travel.example/problems/forbidden` | 403 | `creator-required`, `active-group-membership-required` |
| `https://ai-travel.example/problems/not-found` | 404 | `not-found`, `invitation-unavailable` |
| `https://ai-travel.example/problems/conflict` | 409 | `stale-revision`, `idempotency-key-reused`, `group-full` |
| `https://ai-travel.example/problems/internal` | 500 | `internal-error` |

Error precedence is:

1. Authenticate and reject disabled/expired sessions (`401`).
2. For mutations, validate Origin and CSRF (`403`).
3. Validate route/header/body syntax and known properties (`400`).
4. Resolve group membership and role; group detail/mutation hides unknown and
   nonmember groups as `404`. A creator-only action by a current noncreator is
   `403`.
5. For a mutation with a stored receipt, compare its request fingerprint.
   Matching retries return the stored result; a different request with the
   same key returns `409 idempotency-key-reused`.
6. Apply operation-specific validation and concurrency rules, including
   `expectedRevision`, then commit atomically.

For budget mutations, matching idempotency receipt replay occurs before
`expectedRevision` comparison. A stale revision returns `409 stale-revision`
with `currentRevision`; it never changes data. A same-value update at the
current revision returns `200` and does not increment revision. A stale
`expectedRevision` conflicts even if the submitted value happens to equal the
current value.

## 5. Idempotency and concurrency

- Key scope is authenticated account + HTTP method + canonical route/resource
  scope + `Idempotency-Key`. The key is a UUID. The fingerprint is computed
  from the canonical semantic JSON body; whitespace and object-property order
  do not matter, while array order and typed values do.
- Record a successful mutation response atomically with the mutation. A
  matching request within 24 hours replays its original status and body after
  the caller is re-authenticated and re-authorized. A different fingerprint
  for a key with a live receipt returns `409`; callers use a new key after
  changing the request. Rejected/uncommitted requests do not create receipts.
- Receipts expire exactly 24 hours after creation. An expired key may be used
  for a new operation. Budget concurrency is separately protected by
  `expectedRevision`.
- Receipt bodies are authenticated-encrypted at rest using a key held outside
  the database. This allows safe replay of a newly created invitation URL
  without storing its plaintext token. The invitation table itself stores only
  the token hash. Purge expired receipts.
- Group creation plus creator membership, invitation rotation, invitation
  acceptance plus membership/revision, budget/cap updates plus revision, and
  active-group changes are atomic. Concurrent invitation acceptance serializes
  capacity checks and membership insertion.
- Group revision begins at 1. It increments exactly once for a new member,
  changed cap, or changed total. Invitation operations, active-group
  selection, same-value updates, rejected writes, and existing-member
  invitation replay do not increment it.

## 6. Shared acceptance checks

1. Every mutation rejects missing/invalid CSRF or disallowed Origin without
   state changes.
2. Unknown properties/queries and malformed JSON return 400; invalid semantic
   field values return 422 with safe field errors.
3. No endpoint accepts caller-supplied account identity. Cap updates always
   target the authenticated member.
4. A nonmember cannot read group details, members, or budgets. Member responses
   contain only display name, role, and cap per member.
5. Null cap differs from zero; readiness and lowest cap are derived server-side.
6. Concurrent accept requests cannot create a ninth member or increment
   revision more than once for one new membership.
7. Every mutation can be retried with the same key/body and does not apply
   twice; different bodies under a live key conflict.
8. Invitation preview/open never joins. Expired/revoked/unknown tokens are
   nondisclosing 404s; a full group is a 409 on accept.
9. Invitation secrets never appear in plaintext database fields or logs.
10. A disabled creator is not replaced; an active member can use a ready group.
11. Group and active-group actions never retarget an existing planning session
    or publish a private draft.

## 7. Versions

Adding response fields is compatible. Renaming/removing fields, changing
identity/authorization, invitation-token delivery, revision, retry, capacity,
privacy, or planning-context semantics requires a reviewed contract revision
before implementation.
