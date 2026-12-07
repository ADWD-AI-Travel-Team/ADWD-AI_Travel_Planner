# Accounts, profile, and your places

Status: draft · Owner: team · Feature of: AI Travel Planner

## Goal

Let a signed-in member maintain interests and a personal place history: want-to-go entries, check-ins, a visited map, and reviews that are allowed only after a check-in.

## Scope

### In

- Sign-in and sign-out by email and password.
- Sign up for a new account with a display name, email address, and password.
- A session-backed profile for the signed-in member.
- Create and replace the member's interest list.
- Add and remove places from the member's want-to-go list.
- Check in at a catalog place.
- View the member's visited-place map data.
- Create or update a 1–5 star review for a catalog place only after that member has checked in.

### Out

- Email verification provider setup, password reset delivery, and account recovery.
- Third-party authentication, OAuth, and social login.
- Public profiles or profile pages belonging to another member.
- Reviews from anonymous users or before a check-in.
- Review moderation, helpful votes, editing another member's review, or deleting review history.
- Reverse geocoding, GPS verification, route generation, and turn-by-turn directions.
- Writing or changing a member's location from map interactions; the map is read-only and uses catalog coordinates.
- Group, post, companion, booking, and payment features.
- Changing or deleting check-in history outside the self-service account flow.

## Flow

1. A visitor chooses **Sign up** or **Sign in** in the authentication UI.
   - Sign up submits a display name, normalized email address, and password to `POST /auth/accounts`.
   - Sign in submits an email address and password to `POST /auth/sessions`.
2. The backend creates an HTTP-only, secure session for the authenticated account.
3. The member opens **Profile** and sees interests. A new account sees an empty interest list.
4. The member saves interests. Later, interests may be replaced completely.
5. The member opens a place detail and adds or removes it from want-to-go.
6. The member presses **Check in** for a place. The backend records the member, place, and check-in time.
7. The member opens **My places** and sees want-to-go entries and visited places on the map.
8. After at least one successful check-in, the member may submit or update one 1–5 star review for that place.

## Contract

### Conventions

- `POST /auth/accounts` and `POST /auth/sessions` are public endpoints.
- `DELETE /auth/session` is anonymous-safe and idempotent.
- All profile and personal-place endpoints require an authenticated session. A missing or expired session returns `401 application/problem+json`.
- The session identity is taken only from the authenticated session; request bodies and query parameters must not accept a user ID.
- The session is persisted in the `sessions` table. The cookie stores only an opaque
  session ID and is `HttpOnly`, `Secure`, and `SameSite=Lax` or stricter; JavaScript cannot read it.
- Registration and sign-in persist the session before setting the success cookie.
- Sign-out revokes the database session identified by the cookie and clears the cookie.
- All state-changing requests require a valid anti-forgery request token in `X-CSRF-TOKEN`, including registration and sign-in; the backend also rejects a disallowed `Origin` when the header is present. `SameSite` alone is not sufficient.
- Passwords are accepted only by registration and sign-in, are never persisted or logged in plaintext, and are not returned to the browser.
- JSON request and response properties are case-sensitive. Unknown request properties are rejected with `400`.
- Application errors use RFC 9457 Problem Details with `type`, `title`, `status`, `detail`, and `instance`.
- Catalog place IDs are opaque string identifiers. The API must not expose internal database keys.
- A place is eligible for personal-place actions when it is published, active, and visible in the application's public place catalog. Unknown, unpublished, or removed places return `404`.
- When an `Origin` header is present on a state-changing request, it must exactly match the configured frontend origin; otherwise reject the request. Requests without `Origin` still require a valid anti-forgery token.

### Authentication

#### `GET /auth/csrf`

Public endpoint used before registration, sign-in, sign-out, or other state-changing
requests.

- `200`: returns a short-lived anti-forgery request token:

```json
{
  "requestToken": "opaque-short-lived-token"
}
```

The browser sends this value in `X-CSRF-TOKEN`. It is not an authentication
credential and must not be accepted as a session token.

#### `POST /auth/accounts`

Creates an account using email and password.

Request:

```json
{
  "displayName": "Member",
  "email": "member@example.com",
  "password": "A-strong-example-password"
}
```

Rules:

- `displayName` is 1–100 Unicode characters after trimming.
- `email` is 3–254 characters and must match the application's valid-email syntax.
- Email is trimmed and lowercased before lookup and storage.
- `password` is 12–128 characters and is never returned or persisted in plaintext.
- The password must contain at least one Unicode letter and one digit.
- The implementation must use the authentication system and password-hashing mechanism selected for this application; do not implement a password-hashing algorithm in feature code.

Responses:

- `201`: account created and a session cookie is set.
- `400`: malformed JSON or unknown request properties.
- `422`: display name, email, or password violates the rules.
- `409`: an account already exists for the normalized email.
- `500`: account or session could not be created safely.

Account creation and session creation are committed together. A registration that
creates the account but fails to create the session returns `500` without setting
a session cookie.

Success returns:

```json
{
  "accountId": "opaque-account-id",
  "displayName": "Member",
  "email": "member@example.com",
  "sessionExpiresAt": "2026-12-03T12:00:00Z"
}
```

#### `POST /auth/sessions`

Creates a session by email and password:

Request:

```json
{
  "email": "member@example.com",
  "password": "A-strong-example-password"
}
```

Rules:

- `email` is trimmed and lowercased before lookup.
- `password` is required and is never logged or returned.
- Authentication failures reveal neither whether the email exists nor whether the password is wrong.

Responses:

- `200`: credentials accepted and a session cookie is set.
- `400`: malformed JSON or unknown request properties.
- `401`: email or password is invalid.
- `422`: email or password has an invalid shape.

A successful sign-in returns `200` with no JSON response body. The response sets
the opaque `session_id` cookie for the persisted database session.

#### `DELETE /auth/session`

Anonymous-safe, idempotent sign-out. It revokes the current server-side session when present and clears the session cookie.

- `204`: session removed or already absent.

### Profile

#### `GET /me/profile`

- `200`:

```json
{
  "displayName": "Member",
  "interests": ["coffee", "history", "street-food"]
}
```

- `401`: no valid session.

#### `PUT /me/profile/interests`

Request:

```json
{
  "interests": ["coffee", "history", "street-food"]
}
```

Rules:

- Replaces the complete interest list.
- Maximum 20 interests.
- Each interest is 1–64 Unicode characters after trimming.
- The server normalizes interest keys by trimming and invariant lowercase; duplicate normalized keys are rejected.
- Display values preserve the trimmed user-entered casing and order.
- An empty array clears interests.

Responses:

- `200`: updated profile.
- `400`: unknown properties or malformed JSON.
- `422`: interests violate length, count, or duplicate rules.
- `401`: no valid session.

### Want-to-go

#### `POST /me/want-to-go`

- Request: `{"placeId": "place-123"}`.
- `201`: place added to the member's list.
- `400`: malformed place ID.
- `404`: place ID is not in the eligible catalog.
- `409`: the place is already in the member's list.
- `401`: no valid session.

#### `DELETE /me/want-to-go/{placeId}`

- `204`: existing entry removed.
- `400`: malformed place ID.
- `404`: place ID is unknown, ineligible, or is not in the member's list.
- `401`: no valid session.

#### `GET /me/want-to-go?page=1&pageSize=20`

Returns want-to-go entries for the session member.

- Page numbers are 1-based; default page: `1`.
- Default page size: `20`; minimum: `1`; maximum: `50`.
- Stable order: `savedAt` descending, then `placeId` ascending.
- `200`:

```json
{
  "items": [
    {
      "placeId": "place-123",
      "name": "Place name",
      "district": "q1",
      "category": "cafe",
      "savedAt": "2026-12-03T10:30:00Z"
    }
  ],
  "pageNumber": 1,
  "pageSize": 20,
  "totalCount": 1,
  "totalPages": 1,
  "hasNextPage": false,
  "hasPreviousPage": false
}
```

- `400`: invalid page or page size.
- `401`: no valid session.

### Check-ins

#### `POST /place/check-ins`

Request:

```json
{
  "placeId": "place-123"
}
```

The server always sets the check-in time. Clients cannot supply or override it.
For this HCMC-only product, the local calendar day is calculated in the
`Asia/Ho_Chi_Minh` time zone.

- `201`: check-in created.
- `200`: a check-in already exists for this member, place, and HCMC local date; the existing check-in is returned.
- `400`: malformed JSON, unknown properties, or invalid place ID format.
- `404`: place ID does not identify an active, eligible catalog place.
- `401`: no valid session.

Response:

```json
{
  "id": "opaque-check-in-id",
  "placeId": "place-123",
  "checkedInAt": "2026-12-03T04:30:00Z"
}
```

A member may have at most one check-in for a given place per HCMC local
calendar day. Any subsequent request for that member, place, and local day
returns the existing check-in with `200`, regardless of how much time has
passed since the first request. Check-ins are created only for the current
server time; backdated check-ins are not supported. The database enforces
uniqueness for `(accountId, placeId, localDate)`.

### Visited places

#### `GET /place/visited-places`

Uses the same 1-based `page` and `pageSize` pagination as
`GET /me/want-to-go`; default page is `1`, default page size is `20`, and
maximum page size is `50`.
Stable order: `lastCheckedInAt` descending, then `placeId` ascending.

- `200`:

```json
{
  "items": [
    {
      "placeId": "place-123",
      "name": "Place name",
      "district": "q1",
      "category": "cafe",
      "latitude": 10.7769,
      "longitude": 106.7009,
      "firstCheckedInAt": "2026-12-03T11:30:00Z",
      "lastCheckedInAt": "2026-12-03T11:30:00Z",
      "review": {
        "rating": 5,
        "updatedAt": "2026-12-03T11:35:00Z"
      }
    }
  ],
  "pageNumber": 1,
  "pageSize": 20,
  "totalCount": 1,
  "totalPages": 1,
  "hasNextPage": false,
  "hasPreviousPage": false
}
```

The review field is omitted when no review exists.

- `200` with an empty `items` array for a member with no check-ins.
- `400`: invalid page or page size.
- `401`: no valid session.

The frontend renders returned places with valid coordinates as map markers,
using an OpenStreetMap-based map and visible OpenStreetMap attribution.
Selecting a marker shows the place name and a link to its detail page.

### Reviews

#### `PUT /place/reviews/{placeId}`

Request:

```json
{
  "rating": 5
}
```

One integer rating is required. Valid values are exactly 1, 2, 3, 4, or 5.

- `200`: existing review updated.
- `201`: new review created.
- `400`: malformed JSON or unknown properties.
- `422`: rating is not an integer from 1–5.
- `403`: the member has no check-in at the place.
- `404`: place ID is not in the eligible catalog.
- `401`: no valid session.

The endpoint is idempotent by `(accountId, placeId)`: repeated identical requests do not create duplicates.

## Data

### Tables and fields

- `accounts`
  - Stable opaque account ID.
  - Normalized unique email address.
  - Password credential stored only as a one-way hash by the application's configured authentication system; plaintext passwords are never stored.
  - Display name and account status.
  - Created and updated timestamps.
- `sessions`
  - Stable opaque session ID and account ID.
  - Hash of the session token; the raw token exists only in the `HttpOnly` cookie.
  - Created, expiry, and revoked timestamps.
  - A unique session-token hash.
- `profiles`
  - Account ID, unique primary/foreign key.
  - Updated timestamp.
- `profile_interests`
  - Account ID, normalized interest value, display value, and zero-based position.
  - Unique `(accountId, normalizedInterest)`.
- `want_to_go`
  - Account ID and place ID.
  - Saved timestamp.
  - Unique `(accountId, placeId)`; a duplicate add returns `409` rather than succeeding as a replay.
- `check_ins`
  - Stable opaque check-in ID.
  - Account ID and place ID.
  - UTC check-in timestamp.
  - HCMC local calendar date derived by the server from the UTC timestamp.
  - Unique `(accountId, placeId, localDate)`.
- `reviews`
  - Stable opaque review ID.
  - Account ID and place ID.
  - Rating integer 1–5.
  - Created and updated timestamps.
  - Unique `(accountId, placeId)`.

### Derived data

- Visited places are derived from successful check-ins. They are not stored as a separate authoritative list.
- The visited map uses catalog place coordinates.
- Review data is included in the visited-place response only when a review belongs to the session account.

### Invariants

- A session account may read or change only its own profile, want-to-go, check-ins, visited places, and reviews.
- A review is persisted only if at least one successful check-in exists for the same account and place.
- A review and want-to-go entry for a removed catalog place are not returned as eligible personal items.
- The latest repeated check-in or review request must not overwrite a different concurrent client's data with stale content.
- Account names and identities must never be sent to the LLM in this feature.

### Partial failure

- Registration that creates an account but fails to create the session returns `500` without setting a session cookie. The account remains registered and the member can sign in; retrying registration must not duplicate it.
- If adding a want-to-go entry succeeds but the response is lost, a retry returns `409`; the member can read the list to confirm the saved entry.
- If a check-in commit succeeds, then the response is lost, a repeated request returns `200` for the existing check-in.
- If a review commit succeeds but the response is lost, a repeated identical request returns `200` or `201` as the existing review state.
- No operation may partially create a visited-place row; visited places are derived only after committed check-in data.

## Errors

| Condition | What the user sees | System behavior |
| --- | --- | --- |
| No session or expired session | “Please sign in to continue.” | Return `401`; do not return personal data. |
| Email or password is invalid | “Email or password is incorrect.” | Return `401`; do not reveal whether the email exists. |
| Email format or password shape is invalid | “Check the email and password fields.” | Return `422`; no sign-in or account session is created. |
| Registration email already exists | “An account already exists for this email.” | Return `409`; do not overwrite or merge the existing account. |
| Too many sign-in or registration attempts | “Too many attempts. Please try again later.” | Return `429`; apply a short temporary rate limit. |
| Password omitted or has an invalid shape | “Check the email and password fields.” | Return `422`; never log the submitted password. |
| Request changes another user's data | “You do not have permission.” | Return `403`; reject server-side. |
| A `userId` field is supplied by a caller | “Invalid request.” | Return `400`; never use caller-supplied identity to select personal data. |
| Interest list exceeds limits or has duplicates | “Check your interests and try again.” | Return `422`; retain the previously saved list. |
| Place not found, removed, or not eligible | “This place is no longer available.” | Return `404`; do not change personal data. |
| Want-to-go entry already exists | “This place is already on your list.” | Return `409`; do not create a duplicate row. |
| Want-to-go entry does not exist when removal is requested | “This place is not on your list.” | Return `404`; leave the list unchanged. |
| Repeated check-in for the same place on the same HCMC local day | No error | Return `200` with the existing check-in; create no duplicate. |
| Review submitted without check-in | “Check in at this place before leaving a review.” | Return `403`; create no review. |
| Invalid rating | “Rating must be a whole number from 1 to 5.” | Return `422`; preserve the existing review. |
| Want-to-go page or page size is invalid | “This page could not be loaded.” | Return `400`; correct the page or page size. |
| Visited-place page or page size is invalid | “This page could not be loaded.” | Return `400`; correct the page or page size. |
| Concurrent interest replacement | No user-facing conflict by default | Last committed replace wins; only interests are changed. |
| Concurrent review update | “The latest review was saved.” | Apply an optimistic update or return the latest committed state; no stale response may claim a lower revision. |
| Unexpected database failure | “We could not save that change. Try again.” | Return `500`; roll back the affected transaction. |

## Acceptance

### AC0 — Email/password registration and sign-in

Given an anonymous visitor and no account exists for `member@example.com`,
when `POST /auth/accounts` is called with a valid display name, normalized email, and password,
then it returns `201`,
sets an authenticated HTTP-only secure session,
stores only a secure password hash,
and returns no password.

Given an anonymous visitor and the account exists,
when `POST /auth/sessions` is called with `member@example.com` and the correct password,
then it returns `200` and creates or renews the session.

Given the account exists,
when sign-in uses the wrong password,
then it returns `401` with an email/password-neutral error
and creates no session.

When two registration requests race for the same normalized email,
only one account is created
and the other request returns `409`.

### AC1 — First-run profile

Given a newly authenticated account,
when `GET /me/profile` is called,
then it returns `200` with an empty interest list.

### AC2 — Interest replacement

Given a saved interest list,
when `PUT /me/profile/interests` replaces it,
then the response contains only the new list
and a later `GET` returns the same new list.

### AC3 — Invalid interests

Given a list containing more than 20 interests or a duplicate,
when the profile endpoint is called,
then it returns `422`
and the previously saved list remains unchanged.

### AC4 — Want-to-go duplicate handling

Given an eligible catalog place,
when the member adds it with `POST /me/want-to-go`,
then the first request returns `201` and a repeated add returns `409`,
and the want-to-go collection contains one entry.

Given a place that is not in the member's want-to-go list,
when the member requests its removal,
then the API returns `404`.

### AC5 — Access isolation

Given two authenticated accounts,
when account A attempts to read or change account B's profile or place data,
then the request is refused by the backend with `401` or `403`
and no account B data is returned.

### AC6 — Check-in and first-run visited state

Given an account with no check-ins,
when `GET /place/visited-places` is called,
then it returns `200` with an empty `items` array.

Given the account then checks in at an eligible place,
when visited places is fetched again,
then the place appears once with first and last check-in timestamps.

### AC7 — Duplicate check-in

Given one successful check-in for a member, place, and HCMC local day,
when another check-in request uses the same member, place, and local day,
then it returns `200` with the existing check-in
and no duplicate check-in row is created.

### AC8 — Review without check-in

Given a member who has never checked in at a place,
when the member submits a 1–5 review,
then it returns `403`
and no review is stored.

### AC9 — Review after check-in

Given a successful check-in,
when the member submits rating 5,
then it returns `201`
and the visited-place response includes rating 5.

### AC10 — Invalid and duplicate review updates

Given an existing review,
when a rating outside 1–5 or a fractional integer value is sent,
then the request returns `422`
and the existing rating is unchanged.

Repeating the same valid review request must not create a duplicate or change timestamps unexpectedly beyond normal update semantics.

### AC11 — Pagination and limits

Given more than 50 want-to-go entries,
the endpoint returns the requested 1-based page with no more than `pageSize`
items, accepts page sizes from 1 to 50, and rejects `pageSize=51` with `400`.

Given more than 50 visited places,
the endpoint returns the requested 1-based page with no more than `pageSize`
items, accepts page sizes from 1 to 50, and rejects `pageSize=51` with `400`.

### AC12 — Sign-out and session expiry

Given an active session,
when the user signs out,
then later personal-place requests return `401`
and public place data remains accessible.

### AC14 — Concurrent want-to-go additions

Given two concurrent `POST /me/want-to-go` requests for the same account and place,
then exactly one returns `201`, the other returns `409`,
and the final collection contains one entry.


### AC16 — Visited places map

Given a member has checked in to places with valid coordinates,
when they open **My places**,
then the map displays a marker for each returned visited place,
shows OpenStreetMap attribution,
and selecting a marker displays the place name and a link to its detail page.

### AC17 — Sign-out revokes session

Given a member has an active session,
when they call `DELETE /auth/session`,
then the response is `204`, the session cookie is cleared, and the server-side session is revoked.
Subsequent profile and personal-place requests with that session return `401`.

### AC18 — Check-in rejects unknown places

Given a place ID that is unknown, unpublished, or removed,
when a member submits a check-in for it,
then the API returns `404`
and no check-in is stored.

### AC19 — Concurrent check-ins

Given two concurrent check-in requests for the same account and place,
when both reach the PostgreSQL-backed endpoint under a fixed server clock within the same HCMC local day,
then exactly one check-in row exists,
both requests return the same committed check-in (`201` for the creator and `200` for the duplicate),
and the test runs against PostgreSQL rather than an in-memory substitute.

### AC20 — Review update uniqueness

Given an account has already reviewed a place after checking in,
when two concurrent valid review updates reach the PostgreSQL-backed endpoint,
then exactly one review row exists for the account and place,
the final rating equals one of the submitted valid ratings,
and the test runs against PostgreSQL rather than an in-memory substitute.

### AC21 — CSRF and same-origin enforcement

Given any state-changing request,
when it omits or supplies an invalid `X-CSRF-TOKEN`, or has a disallowed `Origin`,
then the backend rejects it without changing data.

Given a request with a valid token from `GET /auth/csrf` and an allowed `Origin`,
then the operation proceeds according to its endpoint contract.

### AC22 — Sign-up UI

Given a visitor who is not signed in,
when they choose **Sign up**,
then the form requests a display name, email address, and password,
submits to `POST /auth/accounts`,
shows validation or duplicate-email errors without clearing valid non-password fields,
and, after success, shows the signed-in profile state.

## Constraints

- No new dependencies may be introduced solely for this feature. Authentication and persistence must use the stack already declared in `AGENTS.md`.
- The implementation must remain compatible with ASP.NET Core 10, Entity Framework Core, PostgreSQL, and React + TypeScript.
- Account and personal-place operations must not require live model calls.
- Unit and contract tests must run without network access or third-party authentication credentials.
- Email/password tests must use deterministic fake sessions and a test-safe configuration of the chosen authentication system; no real account or external mail service is required.
- Login and registration must enforce a backend rate limit: at most 10 attempts per IP and 20 attempts per account or normalized email in a rolling 15-minute window.
- Passwords must never appear in browser storage, application response bodies, structured run logs, traces, or source control.
- Session secrets stay only in backend configuration or a secret store.
- The browser bundle must contain no authentication secret.
- Want-to-go and visited-place page payloads must remain small: maximum 50 entries per page and no unbounded place histories in one response.
- Tests must verify CSRF protection or the specified same-origin policy for state-changing requests, including rejection of an invalid `Origin` when present.
