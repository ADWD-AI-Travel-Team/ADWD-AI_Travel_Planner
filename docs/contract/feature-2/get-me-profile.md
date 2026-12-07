# Feature 2 API contract — `GET /me/profile`

This file is the specification. If implementation disagrees, implementation is wrong.
If this file is wrong, change it in a separately reviewed commit that records why.

## 1. Conventions
- Requests and responses use JSON, UTF-8.
- Property names are case-sensitive.
- Unknown response fields are ignored by clients.
- 4xx/5xx responses use RFC 9457 `application/problem+json`.

## 2. Errors
| `type` | Status | Title | When |
| --- | --- | --- | --- |
| `https://ai-travel.example/problems/unauthenticated` | 401 | Authentication required | Session missing or expired |
| `https://ai-travel.example/problems/internal` | 500 | Internal error | Unexpected failure |

## 3. Resources
**Profile**:
```json
{ "displayName": "Member", "interests": ["coffee", "history", "street-food"] }
```
`displayName` and `interests` are required. `interests` is ordered and may be empty.

## 4. Endpoint
### `GET /me/profile`

#### Request
- Method: `GET`
- Path: `/me/profile`
- Authentication: valid session required
- Headers: `Accept: application/json` recommended
- Query: none
- Body: none

#### Processing
Read only the profile owned by the authenticated session account.

#### Responses
- `200 application/json`
```json
{ "displayName": "Member", "interests": ["coffee", "history", "street-food"] }
```

#### Error statuses
No valid session `401`; unexpected failure `500`.

#### Lists
`interests` is an ordered display list; no pagination.

#### Retries
Safe and repeatable; no state changes.

## 5. Versions
Additive fields are compatible. Renaming/removing fields or changing types or interest ordering requires a new version.
