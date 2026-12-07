# Feature 2 API contract — `DELETE /auth/session`

This file is the specification. If implementation disagrees, implementation is wrong.
If this file is wrong, change it in a separately reviewed commit that records why.

## 1. Conventions
- The endpoint is anonymous-safe.
- State-changing requests require `X-CSRF-TOKEN`; when `Origin` exists, it must exactly match the configured frontend origin.
- The browser session cookie contains the opaque `sessionId`; sign-out removes or revokes that database session.
- A 4xx or 5xx response uses RFC 9457 `application/problem+json`.

## 2. Errors
| `type` | Status | Title | When |
| --- | --- | --- | --- |
| `https://ai-travel.example/problems/csrf` | 403 | Security validation failed | CSRF or Origin rejected |
| `https://ai-travel.example/problems/internal` | 500 | Internal error | Reliable revocation fails |

## 3. Resources
No response resource. The server-side session is the revoked resource.

## 4. Endpoint
### `DELETE /auth/session`

#### Request
- Method: `DELETE`
- Path: `/auth/session`
- Headers: `X-CSRF-TOKEN: <token>` and `Origin` if present
- Cookie: optional
- Body: none

#### Processing
Revoke the current server-side session if present, then clear the session cookie.
Already absent or revoked sessions are success.
The server reads the `sessionId` only from the cookie and sets `revokedAt`
(or removes the active database session according to the selected persistence
implementation) before returning success.

#### Responses
- `204` with no body.
- `Set-Cookie: session_id=; Max-Age=0; HttpOnly; Secure; SameSite=Lax`
- `Cache-Control: no-store`

#### Error statuses
Missing/invalid CSRF or disallowed Origin `403`; unexpected revocation failure `500`.

#### Lists
Not applicable.

#### Retries
Safe and idempotent. Repeated calls return `204` and clear the cookie.

## 5. Versions
Changing 204/no-body or idempotent revocation semantics requires a new version.
Additive headers are compatible.
