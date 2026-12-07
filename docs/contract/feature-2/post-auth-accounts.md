# Feature 2 API contract — `POST /auth/accounts`

This file is the specification for this endpoint. If implementation disagrees,
the implementation is wrong. If this file is wrong, change it in a separately
reviewed commit that records why.

## 1. Conventions

- Requests and responses use JSON, UTF-8.
- Property names are case-sensitive.
- Unknown request properties are rejected with `400`.
- State-changing requests require `X-CSRF-TOKEN`.
- When `Origin` is present, it must exactly equal the configured frontend origin.
- Passwords are write-only and never returned or logged.
- The session cookie is `HttpOnly`, `Secure`, `SameSite=Lax` or stricter.
- The cookie stores only an opaque session ID; JavaScript must not read or construct it.
- The matching server-side session is persisted before the success cookie is set.
- All 4xx and 5xx responses use RFC 9457 `application/problem+json`.

## 2. Errors

Every 4xx or 5xx response has all five members:

```json
{
  "type": "https://ai-travel.example/problems/validation",
  "title": "Invalid request",
  "status": 422,
  "detail": "One or more fields are invalid.",
  "instance": "/auth/accounts"
}
```

| Member | Rule |
| --- | --- |
| `type` | Stable absolute problem URI from the endpoint table below. |
| `title` | Stable title for the matching problem type. |
| `status` | Integer equal to the HTTP status. |
| `detail` | Safe occurrence-specific text; never a password or stack trace. |
| `instance` | `/auth/accounts`, not a unique correlation ID. |
| `errors` | Optional only for 400/422; entries contain `pointer` and `detail`. |

## 3. Resources

**AccountSession**

```json
{
  "accountId": "opaque-account-id",
  "displayName": "Member",
  "email": "member@example.com",
  "sessionExpiresAt": "2026-12-03T12:00:00Z"
}
```

- IDs are opaque strings.
- Timestamps are ISO 8601 UTC strings.
- The password is never present.
- `sessionId` identifies the database session row. It is not the account ID.
- The raw session ID is sent only in the session cookie; it is stored server-side in hashed form when that is the configured session mechanism.

## 4. Endpoint

### 4.1 `POST /auth/accounts`

#### Request

- Method: `POST`.
- Path: `/auth/accounts`.
- Authentication: public.
- Headers:
  - `Content-Type: application/json`
  - `X-CSRF-TOKEN: <token>`
  - `Origin: <configured frontend origin>` if present
- Body: exactly the following JSON shape.

```json
{
  "displayName": "Member",
  "email": "member@example.com",
  "password": "A-strong-example-password"
}
```

| Field | Rule |
| --- | --- |
| `displayName` | Required string; trim; 1–100 Unicode characters after trimming. |
| `email` | Required string; trim and lowercase; 3–254 characters; valid-email syntax. |
| `password` | Required string; 12–128 characters; at least one Unicode letter and one digit. |

Unknown properties are `400`; null or missing required properties are invalid.

The implementation must use the configured authentication system and
password-hashing mechanism. Feature code must not implement hashing.

#### Processing

1. Reject malformed JSON or unknown properties.
2. Validate the CSRF token and presented Origin.
3. Validate all fields and list field errors.
4. Normalize email and trim display name.
5. Atomically create one account with one secure password hash.
6. Create and persist the server-side session record with `accountId`,
   `sessionId`, `expiresAt`, and no plaintext password.
7. Set the session cookie to the opaque session ID only after the database
   session commit succeeds.

Registration that creates the account but cannot create the session returns
`500` without setting a session cookie.

#### Responses

- `201 application/json`

```http
Set-Cookie: session_id=<opaque-session-id>; HttpOnly; Secure; SameSite=Lax
Cache-Control: no-store
```

```json
{
  "accountId": "opaque-account-id",
  "displayName": "Member",
  "email": "member@example.com",
  "sessionExpiresAt": "2026-12-03T12:00:00Z"
}
```

#### Error statuses

| Condition | Status | `type` |
| --- | --- | --- |
| Malformed JSON | 400 | `https://ai-travel.example/problems/malformed-json` |
| Unknown request property | 400 | `https://ai-travel.example/problems/validation` |
| Invalid display name, email, or password | 422 | `https://ai-travel.example/problems/validation` |
| Missing/invalid CSRF or disallowed Origin | 403 | `https://ai-travel.example/problems/csrf` |
| Normalized email already exists | 409 | `https://ai-travel.example/problems/conflict` |
| Registration limit exceeded | 429 | `https://ai-travel.example/problems/rate-limited` |
| Account or session creation fails | 500 | `https://ai-travel.example/problems/internal` |

A `429` must include `Retry-After` in seconds.

#### Lists

Not applicable.

#### Retries

No Idempotency-Key is defined. Normalized-email uniqueness prevents duplicate
accounts. If an account was committed but the session failed and the response
was lost, retrying registration returns `409`; the account remains usable by
sign-in.

## 5. Versions

- New optional request fields, response fields, and problem types are additive.
- Renaming/removing fields, changing types or units, tightening validation,
  changing status/type semantics, or changing retry behavior requires a new
  version.
- The old version remains available until an announced `Sunset` date.
