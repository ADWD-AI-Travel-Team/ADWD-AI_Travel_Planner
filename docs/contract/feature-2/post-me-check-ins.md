# Feature 2 API contract — `POST /place/check-ins`

This file is the specification. If implementation disagrees, implementation is wrong.
If this file is wrong, change it in a separately reviewed commit that records why.

## 1. Conventions
- Requests/responses use JSON, UTF-8.
- Unknown request properties are rejected.
- State-changing requests require `X-CSRF-TOKEN` and valid Origin policy.
- 4xx/5xx responses use RFC 9457 `application/problem+json`.

## 2. Errors
| `type` | Status | Title | When |
| --- | --- | --- | --- |
| `https://ai-travel.example/problems/validation` | 400 | Invalid request | Malformed JSON, unknown property, or invalid place ID |
| `https://ai-travel.example/problems/unauthenticated` | 401 | Authentication required | No valid session |
| `https://ai-travel.example/problems/not-found` | 404 | Not found | Place unknown or ineligible |
| `https://ai-travel.example/problems/csrf` | 403 | Security validation failed | CSRF or Origin rejected |
| `https://ai-travel.example/problems/internal` | 500 | Internal error | Unexpected failure |

## 3. Resources
**CheckIn**:
```json
{ "id": "opaque-check-in-id", "placeId": "place-123", "checkedInAt": "2026-12-03T04:30:00Z" }
```
All fields are required. `checkedInAt` is UTC; HCMC local date is derived in `Asia/Ho_Chi_Minh`.

## 4. Endpoint
### `POST /place/check-ins`

#### Request
- Method: `POST`
- Path: `/place/check-ins`
- Authentication: valid session required
- Headers: `Content-Type: application/json`, `X-CSRF-TOKEN: <token>`, and `Origin` if present
- Body:
```json
{ "placeId": "place-123" }
```
`placeId` is required. Clients cannot supply time or account identity.

#### Processing
Reject invalid input, verify an active eligible catalog place, derive current
HCMC local date, and atomically enforce uniqueness by `(accountId, placeId, localDate)`.

#### Responses
- `201 application/json`: created
- `200 application/json`: existing check-in returned
Both use the CheckIn body above.
- `Cache-Control: no-store`

#### Error statuses
Malformed/unknown/invalid place ID `400`; no session `401`;
unknown/ineligible place `404`; CSRF/Origin failure `403`;
unexpected failure `500`.

#### Lists
Not applicable. Check-ins derive visited places.

#### Retries
Repeated requests for the same account/place/HCMC local date return `200`
with the existing check-in and no duplicate. Lost-response retries behave the same.

## 5. Versions
Additive fields are compatible. Changing time semantics, uniqueness, place-ID
syntax, or 200/201 semantics requires a new version.
