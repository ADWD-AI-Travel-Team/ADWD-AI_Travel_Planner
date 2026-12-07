# Feature 2 API contract — `POST /me/want-to-go`

This file is the specification. If implementation disagrees, implementation is wrong.
If this file is wrong, change it in a separately reviewed commit that records why.

## 1. Conventions
- Requests and responses use JSON, UTF-8.
- Unknown request properties are rejected.
- State-changing requests require `X-CSRF-TOKEN` and valid Origin policy.
- 4xx/5xx responses use RFC 9457 `application/problem+json`.

## 2. Errors
| `type` | Status | Title | When |
| --- | --- | --- | --- |
| `https://ai-travel.example/problems/validation` | 400 | Invalid request | Malformed JSON, unknown property, or malformed place ID |
| `https://ai-travel.example/problems/unauthenticated` | 401 | Authentication required | No valid session |
| `https://ai-travel.example/problems/not-found` | 404 | Not found | Place unknown or ineligible |
| `https://ai-travel.example/problems/conflict` | 409 | Conflict | Entry already exists |
| `https://ai-travel.example/problems/csrf` | 403 | Security validation failed | CSRF or Origin rejected |
| `https://ai-travel.example/problems/internal` | 500 | Internal error | Unexpected failure |

## 3. Resources
**WantToGoEntry**: `placeId`, `name`, `district`, `category`, `savedAt`.
Place IDs are opaque strings. `savedAt` is ISO 8601 UTC.

## 4. Endpoint
### `POST /me/want-to-go`

#### Request
- Method: `POST`
- Path: `/me/want-to-go`
- Authentication: valid session required
- Headers: `Content-Type: application/json`, `X-CSRF-TOKEN: <token>`, and `Origin` if present
- Body:
```json
{ "placeId": "place-123" }
```
`placeId` is required and must use server-valid opaque catalog-ID syntax.
No account/user ID may be supplied.

#### Processing
Verify catalog eligibility, then add one entry for the authenticated account.
The database enforces uniqueness of `(accountId, placeId)`.

#### Responses
- `201 application/json`
```json
{ "placeId": "place-123", "name": "Place name", "district": "q1", "category": "cafe", "savedAt": "2026-12-03T10:30:00Z" }
```
- `Cache-Control: no-store`

#### Error statuses
Malformed/unknown request or malformed ID `400`; no session `401`;
unknown/ineligible place `404`; duplicate `409`; CSRF/Origin failure `403`;
unexpected failure `500`.

#### Lists
Not applicable. State appears in `GET /me/want-to-go`.

#### Retries
No replay key is defined. If creation commits and the response is lost, retry
returns `409`; the list endpoint confirms saved state.

## 5. Versions
Additive fields are compatible. Renaming/removing fields, changing place-ID
syntax, or changing status semantics requires a new version.
