# Feature 2 API contract — `DELETE /me/want-to-go/{placeId}`

This file is the specification. If implementation disagrees, implementation is wrong.
If this file is wrong, change it in a separately reviewed commit that records why.

## 1. Conventions
- State-changing requests require `X-CSRF-TOKEN` and valid Origin policy.
- 4xx/5xx responses use RFC 9457 `application/problem+json`.

## 2. Errors
| `type` | Status | Title | When |
| --- | --- | --- | --- |
| `https://ai-travel.example/problems/validation` | 400 | Invalid request | Malformed place ID |
| `https://ai-travel.example/problems/unauthenticated` | 401 | Authentication required | No valid session |
| `https://ai-travel.example/problems/not-found` | 404 | Not found | Place ineligible or entry absent |
| `https://ai-travel.example/problems/csrf` | 403 | Security validation failed | CSRF or Origin rejected |
| `https://ai-travel.example/problems/internal` | 500 | Internal error | Unexpected failure |

## 3. Resources
No response resource.

## 4. Endpoint
### `DELETE /me/want-to-go/{placeId}`

#### Request
- Method: `DELETE`
- Path: `/me/want-to-go/{placeId}`
- Authentication: valid session required
- Headers: `X-CSRF-TOKEN: <token>` and `Origin` if present
- Path: `placeId` required opaque eligible-catalog place ID
- Body: none

#### Processing
Remove the entry belonging only to the authenticated account.

#### Responses
- `204` with no body
- `Cache-Control: no-store`

#### Error statuses
Malformed ID `400`; no session `401`; unknown/ineligible/place-not-in-list `404`;
CSRF/Origin failure `403`; unexpected failure `500`.

#### Lists
Not applicable.

#### Retries
Repeated removal after success returns `404`, as the entry is no longer present.

## 5. Versions
Changing 204 behavior or place-ID syntax requires a new version.
