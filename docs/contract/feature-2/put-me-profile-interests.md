# Feature 2 API contract — `PUT /me/profile/interests`

This file is the specification. If implementation disagrees, implementation is wrong.
If this file is wrong, change it in a separately reviewed commit that records why.

## 1. Conventions
- Requests and responses use JSON, UTF-8.
- Unknown request properties are rejected with `400`.
- State-changing requests require `X-CSRF-TOKEN` and valid Origin policy.
- 4xx/5xx responses use RFC 9457 `application/problem+json`.

## 2. Errors
| `type` | Status | Title | When |
| --- | --- | --- | --- |
| `https://ai-travel.example/problems/validation` | 400/422 | Invalid request | Malformed JSON, unknown property, or invalid interests |
| `https://ai-travel.example/problems/unauthenticated` | 401 | Authentication required | No valid session |
| `https://ai-travel.example/problems/csrf` | 403 | Security validation failed | CSRF or Origin rejected |
| `https://ai-travel.example/problems/internal` | 500 | Internal error | Unexpected failure |

## 3. Resources
**Profile** contains `displayName` and the ordered complete `interests` array.

## 4. Endpoint
### `PUT /me/profile/interests`

#### Request
- Method: `PUT`
- Path: `/me/profile/interests`
- Authentication: valid session required
- Headers: `Content-Type: application/json`, `X-CSRF-TOKEN: <token>`, and `Origin` if present
- Body:
```json
{ "interests": ["coffee", "history", "street-food"] }
```

| Field | Rule |
| --- | --- |
| `interests` | Required array, 0–20 items; `[]` clears the list |
| `interests[i]` | Required string, trim, 1–64 Unicode characters after trimming |
| normalized key | Trim and invariant lowercase; duplicate keys are `422` |

Display values preserve trimmed casing and array order.

#### Processing
Validate all values, normalize keys, and atomically replace the current
session-member interest list. Last committed concurrent replace wins.

#### Responses
- `200 application/json`
```json
{ "displayName": "Member", "interests": ["coffee", "history", "street-food"] }
```
- `Cache-Control: no-store`

#### Error statuses
Malformed/unknown JSON `400`; invalid count/length/duplicates `422`;
no session `401`; CSRF/Origin failure `403`; unexpected failure `500`.
Validation failures retain the previous list.

#### Lists
Replaces the complete ordered list; no pagination.

#### Retries
Repeated identical requests settle to the same list and create no duplicate
items. Concurrent replacements use last-committed semantics.

## 5. Versions
Additive fields are compatible. Changing field names/types, limits, duplicate
rules, or replacement semantics requires a new version.
