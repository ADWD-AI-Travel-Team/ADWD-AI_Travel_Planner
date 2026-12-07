# Feature 2 API contract — `PUT /place/reviews/{placeId}`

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
| `https://ai-travel.example/problems/validation` | 400/422 | Invalid request | Malformed/unknown JSON or invalid rating |
| `https://ai-travel.example/problems/unauthenticated` | 401 | Authentication required | No valid session |
| `https://ai-travel.example/problems/forbidden` | 403 | Forbidden | No check-in at place |
| `https://ai-travel.example/problems/not-found` | 404 | Not found | Place unknown or ineligible |
| `https://ai-travel.example/problems/csrf` | 403 | Security validation failed | CSRF or Origin rejected |
| `https://ai-travel.example/problems/internal` | 500 | Internal error | Unexpected failure |

## 3. Resources
**Review**:
```json
{
  "placeId": "place-123",
  "rating": 5,
  "createdAt": "2026-12-03T11:35:00Z",
  "updatedAt": "2026-12-03T11:35:00Z"
}
```

## 4. Endpoint
### `PUT /place/reviews/{placeId}`

#### Request
- Method: `PUT`
- Path: `/place/reviews/{placeId}`
- Authentication: valid session required
- Headers: `Content-Type: application/json`, `X-CSRF-TOKEN: <token>`, and `Origin` if present
- Path: `placeId` is required opaque eligible-catalog place ID
- Body:
```json
{ "rating": 5 }
```

| Field | Rule |
| --- | --- |
| `rating` | Required JSON integer exactly 1, 2, 3, 4, or 5 |

No account/user ID or timestamps may be supplied.

#### Processing
Require at least one successful check-in for the same account/place, then create
or update the unique `(accountId, placeId)` review. Invalid or forbidden
requests leave existing review state unchanged.

#### Responses
- `201 application/json`: new review
- `200 application/json`: existing review updated or latest state replayed

```json
{
  "placeId": "place-123",
  "rating": 5,
  "createdAt": "2026-12-03T11:35:00Z",
  "updatedAt": "2026-12-03T11:35:00Z"
}
```
- `Cache-Control: no-store`

#### Error statuses
Malformed/unknown JSON `400`; invalid rating `422`; no session `401`;
no check-in `403`; unknown/ineligible place `404`; CSRF/Origin failure `403`;
unexpected failure `500`.

#### Lists
Not applicable. A review appears in the session member's visited-place response.

#### Retries
Idempotent by `(accountId, placeId)`. Repeated identical requests create no
duplicate. Replays return the latest persisted review, never stale content.

## 5. Versions
Additive fields are compatible. Changing fields/types, rating range, check-in
requirement, or idempotency semantics requires a new version.
