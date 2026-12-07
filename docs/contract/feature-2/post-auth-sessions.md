# Feature 2 API contract — `POST /auth/sessions`

This file is the specification. If implementation disagrees, implementation is wrong.
If this file is wrong, change it in a separately reviewed commit that records why.

## 1. Conventions
- Requests and responses use JSON, UTF-8.
- JSON property names are case-sensitive.
- Unknown request properties are rejected with `400`.
- State-changing requests require `X-CSRF-TOKEN`; when `Origin` exists, it must exactly match the configured frontend origin.
- Passwords are never logged or returned.
- The cookie stores only an opaque session ID, and a matching database session must exist.
- The server persists the session before setting the session cookie.
- 4xx and 5xx responses use RFC 9457 `application/problem+json`.

## 2. Errors
Every error contains `type`, `title`, `status`, `detail`, and `instance`.

| `type` | Status | Title | When |
| --- | --- | --- | --- |
| `https://ai-travel.example/problems/malformed-json` | 400 | Malformed JSON | Invalid JSON |
| `https://ai-travel.example/problems/validation` | 400/422 | Invalid request | Unknown property or invalid field shape |
| `https://ai-travel.example/problems/csrf` | 403 | Security validation failed | Missing/invalid CSRF or disallowed Origin |
| `https://ai-travel.example/problems/invalid-credentials` | 401 | Invalid credentials | Email unknown or password wrong |
| `https://ai-travel.example/problems/rate-limited` | 429 | Too many requests | Attempt limit exceeded |
| `https://ai-travel.example/problems/internal` | 500 | Internal error | Unexpected failure |

The `401` response is identical in public shape for an unknown email and a wrong password.

## 3. Resources
**AccountSession** contains `accountId`, `displayName`, `email`, and `sessionExpiresAt`.
IDs are opaque strings; timestamps are ISO 8601 UTC strings.
The database session row has `sessionId`, `accountId`, `expiresAt`, and optional
`revokedAt`. The cookie value is the opaque `sessionId`, not an account ID.

## 4. Endpoint
### `POST /auth/sessions`

#### Request
- Method: `POST`
- Path: `/auth/sessions`
- Headers: `Content-Type: application/json`, `X-CSRF-TOKEN: <token>`, and `Origin` if present
- Body:

```json
{ "email": "member@example.com", "password": "A-strong-example-password" }
```

| Field | Rule |
| --- | --- |
| `email` | Required string; trim and lowercase; valid email shape |
| `password` | Required string; 12–128 characters; at least one Unicode letter and one digit |

#### Processing
Reject malformed/unknown input, validate CSRF and Origin, validate fields,
normalize email, authenticate, then create or renew one server-side session.
Authentication failures create no session.
On success, persist the session record and only then set
`session_id=<opaque-session-id>` in the session cookie.

#### Responses
- `200 application/json`:

```json
{
  "accountId": "opaque-account-id",
  "displayName": "Member",
  "email": "member@example.com",
  "sessionExpiresAt": "2026-12-03T12:00:00Z"
}
```

Response headers: `Set-Cookie: session_id=<opaque-session-id>; HttpOnly; Secure; SameSite=Lax`
and `Cache-Control: no-store`.

#### Error statuses
Malformed JSON `400`, unknown property `400`, invalid shape `422`,
bad credentials `401`, CSRF/Origin failure `403`, rate limit `429`,
unexpected failure `500`. `429` includes `Retry-After` in seconds.

#### Lists
Not applicable.

#### Retries
No Idempotency-Key or replay guarantee. A retry may renew/create a session.
At most 10 attempts per IP and 20 per normalized email are allowed in 15 minutes.

## 5. Versions
Additive fields and problem types are compatible. Renaming/removing fields,
changing types or validation, or changing error semantics requires a new version
and an announced `Sunset`.
