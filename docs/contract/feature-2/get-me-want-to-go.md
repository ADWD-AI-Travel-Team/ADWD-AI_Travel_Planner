# Feature 2 API contract — `GET /me/want-to-go`

This file is the specification. If implementation disagrees, implementation is wrong.
If this file is wrong, change it in a separately reviewed commit that records why.

## 1. Conventions
- Requests and responses use JSON, UTF-8.
- Cursors are opaque.
- 4xx/5xx responses use RFC 9457 `application/problem+json`.

## 2. Errors
| `type` | Status | Title | When |
| --- | --- | --- | --- |
| `https://ai-travel.example/problems/invalid-pagination` | 400 | Invalid pagination | Invalid or unreadable limit/cursor |
| `https://ai-travel.example/problems/unauthenticated` | 401 | Authentication required | No valid session |
| `https://ai-travel.example/problems/internal` | 500 | Internal error | Unexpected failure |

## 3. Resources
**WantToGoEntry**: `placeId`, `name`, `district`, `category`, `savedAt`.

## 4. Endpoint
### `GET /me/want-to-go`

#### Request
- Method: `GET`
- Path: `/me/want-to-go`
- Authentication: valid session required
- Headers: `Accept: application/json` recommended
- Query:

| Parameter | Rule | Default |
| --- | --- | --- |
| `limit` | Integer 1–50 | 20 |
| `cursor` | `nextCursor` from this endpoint | first page |

- Body: none

#### Processing
Read eligible entries owned by the authenticated account.

#### Responses
- `200 application/json`
```json
{
  "items": [
    { "placeId": "place-123", "name": "Place name", "district": "q1", "category": "cafe", "savedAt": "2026-12-03T10:30:00Z" }
  ],
  "nextCursor": null
}
```
`items` may be empty. `nextCursor` is nonempty while another page exists and `null` on the last page.

#### Error statuses
Invalid limit/cursor `400`; no session `401`; unexpected failure `500`.

#### Lists
Order: `savedAt` descending, then `placeId` ascending.
Default page size 20; maximum 50. Send `nextCursor` unchanged as `cursor`,
without changing `limit`, to fetch the next page. Cursors remain valid at least 24 hours.

#### Retries
Safe and repeatable. Restart at the first page if a cursor is invalid or expired.

## 5. Versions
Additive fields are compatible. Changing order, page size, cursor semantics,
or field names/types requires a new version.
