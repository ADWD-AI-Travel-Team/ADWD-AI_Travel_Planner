# F10.3 Companion discovery opt-in

Status: draft · Owner: team · Feature of: AI Travel Planner

Implementation note (2026-12-23): core opt-in settings (`GET`/`PUT /me/companion-discovery`)
and limited companion discovery (`GET /me/companions`) are implemented in this branch
with mutual-block filtering (F10.5), AI match scoring (F10.4), and response-time
recheck of both parties' opt-in and block state. The separately approved mutual-match
and F3 travel-group invitation flow is specified in
[F10.6](./feature-10-6-companion-matches-and-group-invites.md) and never creates
connections automatically from a discovery read or match score.
See [the companions & match scores contract](../contract/feature-10/companions-and-match-scores.md).

## Goal

Make a member discoverable as a potential travel companion only after that member explicitly opts in, and remove them from discovery when they opt out.

## Scope

### In

- Per-member companion discovery preference, defaulting to off.
- Explicit opt-in and opt-out through an authenticated endpoint.
- Discovery eligibility checks for both the requesting member and each candidate.
- Limited companion cards only; no public member profile pages.
- Respect mutual block exclusions from [F10.5](./feature-10-5-blocking-and-reporting.md).
- Match-score generation and its AI data boundary are specified separately in [F10.4](./feature-10-4-ai-companion-match-scores.md).

### Out

- Friend/follow/connection requests, direct contact, messaging, travel-group invitations, or automatic group membership.
- Discovering members who are opted out, suspended, deleted, or blocked in either direction.
- Exact location, real-time location, current itinerary, email, phone, or public profile browsing.
- Using a score or an opt-in to change any other account preference.

## Flow

1. A new member's discovery setting is `false`.
2. The member opens companion privacy settings and explicitly enables discoverability.
3. An opted-in member requests companion discovery. The backend checks the caller's current opt-in and selects only other currently opted-in, eligible members.
4. The result contains limited cards and scores according to F10.4, never full profile pages.
5. If either member opts out, subsequent results exclude them. An opt-out request does not delete blocks or reports.

## Contract

All endpoints require an authenticated session. The server derives the account identity from the session; clients cannot specify whose setting to change or whose data to retrieve. Mutations use the F2 CSRF and Origin checks.

### `GET /me/companion-discovery`

Returns only the caller's preference:

```json
{
  "optedIn": false
}
```

Response: `200`; `401` without a valid session. A missing preference row is treated as `false`, never as opted in.

### `PUT /me/companion-discovery`

Request:

```json
{
  "optedIn": true
}
```

`optedIn` is required and must be a JSON boolean. Unknown properties are rejected. Repeating the current value is idempotent.

Responses: `200` with the stored value; `400` malformed body, missing/invalid boolean, or unknown field; `401` no session; `503` unable to persist the preference.

Setting `false` removes the caller from new discovery results immediately and invalidates cached candidate results. Setting `true` permits discoverability, but does not guarantee any candidate or score.

### `GET /me/companions?cursor={cursor}&limit={limit}`

The requester must be opted in. The candidate query must require all of:

- candidate is a different active member;
- candidate currently has `optedIn: true`;
- requester and candidate are not blocked in either direction under F10.5.

Only a limited card may be returned: opaque `memberId`, display name, declared interest labels, and the score field defined in F10.4. No email, phone, exact location, group membership, schedule, private posts, or report data is returned. F10.3 defines no public profile endpoint.

The default page size is 20 and the maximum is 20 candidates per AI scoring request. Invalid cursors or limits return `400`. Responses: `200`; `400` invalid query; `401` no session; `409` caller is not opted in; `429` more than 10 discovery requests per member per minute; `503` score service unavailable.

The backend rechecks both parties' opt-in and block state immediately before returning a result. If the caller opted out while the request was in progress, return `409` with no candidate data. If a candidate opted out during scoring, exclude that candidate before response.

Opening a card does not create a connection or grant access to any other member data. Opt-in is not consent to messaging, location sharing, or automatic inclusion in a group.

## Data

- `companion_discovery_settings`: member account ID, explicit boolean, updated timestamp; default `false`.
- The preference is one-to-one with an individual member account. It is not a group or business setting.
- Match scores are not authoritative profile data and are not persisted by this feature.
- Existing block and report rows remain unchanged when a member opts out.

## Errors

| Condition | What the user sees | System behavior |
| --- | --- | --- |
| No session | "Please sign in to manage companion discovery." | Return `401`; do not read or change a preference. |
| Requester is opted out | "Opt in before viewing companion suggestions." | Return `409`; return no candidate data. |
| Candidate is opted out | No candidate is shown | Filter candidate before the response; do not reveal their existence. |
| Caller attempts to select another account's preference | "Invalid request." | Return `400`; ignore no identity fields and change no setting. |
| Invalid preference body | "Choose whether to opt in or out." | Return `400`; leave the previous preference unchanged. |
| Opt-in update cannot be persisted | "We could not update this setting. Try again." | Return `503`; retain the previous state. |
| Rate limit exceeded | "Please wait before trying again." | Return `429`; do not start a new discovery request. |

## Acceptance

### AC1 - New account is not discoverable

Given a newly created account with no preference row,
when its owner requests `GET /me/companion-discovery`,
then the response is `{"optedIn": false}`,
and the account is absent from every other member's candidate query.

### AC2 - Explicit opt-in required

Given a member whose setting is false,
when the member requests companion discovery,
then the response is `409` and contains no candidate identity.

Given a member explicitly sets `optedIn` to true,
then the setting is persisted for only that session account.

### AC3 - Both parties must opt in

Given two active, unblocked members,
when only one has opted in,
then neither party receives the non-opted-in account as a candidate.

When both opt in,
then each may be eligible for a limited card, subject to F10.4 scoring and F10.5 block rules.

### AC4 - Opt-out takes effect

Given two members are eligible for discovery,
when either member opts out,
then the next discovery response excludes that member and any cached candidate result is invalidated.

### AC5 - No profile or connection side effects

Given an opted-in candidate card is displayed,
then no full profile endpoint, contact data, connection, follow, message, invite, or group membership is created or exposed.

### AC6 - Concurrent preference change

Given opt-out commits while a discovery request is scoring candidates,
when the response is prepared,
then the opted-out account is absent from the result; if the requester opted out, the endpoint returns `409` with no candidates.

### AC7 - Block filtering

Given either member has blocked the other,
then neither is returned to the other, even if both remain opted in.

## Constraints

- Opt-in is explicit, member-controlled, and defaults false. No signup/import/admin process enables it on a member's behalf.
- Use the existing ASP.NET Core, EF Core, and PostgreSQL stack; add no discovery preference dependency.
- Recheck opt-in and block state at response time to prevent stale cached identities from leaking.
- Tests use seeded accounts and deterministic preferences; no AI provider call is needed to test opt-in filtering.
- Keep the candidate card limited to the exact fields listed in this contract. Do not treat opt-in as consent to unrelated processing.
