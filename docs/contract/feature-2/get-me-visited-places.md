# Feature 2 API contract — `GET /me/visited-places`

This file is the specification. If implementation disagrees, implementation is wrong.
If this file is wrong, change it in a separately reviewed commit that records why.

## 1. Conventions
- Requests/responses use JSON, UTF-8.
- Cursors are opaque.
- 4xx/5xx responses use RFC 9457 `application/problem+json`.

## 2. Errors
| `type` | Status | Title | When |
| --- | --- | --- | --- |
| `https://ai-travel.example/problems/invalid-pagination` | 400 | Invalid pagination | Invalid/unreadable limit or cursor |
| `https://ai-travel.example/problems/unauthenticated` | 401 | Authentication required | No valid session |
| `https://ai-travel.example/problems/internal` | 500 | Internal error | Unexpected failure |

## 3. Resources
**VisitedPlace** contains `placeId`, `name`, `district`, `category`,
`latitude`, `longitude`, `firstCheckedInAt`, `lastCheckedInAt`, and optional
session-owner `review`. Review is omitted if no review exists.

```json
{
  "placeId": "place-123",
  "name": "Place name",
  "district": "q1",
  "category": "cafe",
  "latitude": 10.7769,
  "longitude": 106.7009,
  "firstCheckedInAt": "2026-12-03T11:30:00Z",
  "lastCheckedInAt": "2026-12-03T11:30:00Z",
  "review": { "rating": 5, "updatedAt": "2026-12-03T11:35:00Z" }
}
```

## 4. Endpoint
### `GET /me/visited-places`

#### Request
- Method: `GET`
- Path: `/me/visited-places`
- Authentication: valid session required
- Headers: `Accept: application/json` recommended
- Query:

| Parameter | Rule | Default |
| --- | --- | --- |
| `limit` | Integer 1–50 | 20 |
| `cursor` | `nextCursor` from this endpoint | first page |

- Body: none

#### Processing
Derive visited places only from committed check-ins for the authenticated account.
Exclude removed/ineligible catalog places.

#### Responses
- `200 application/json`
```json
{
  "items": [],
  "nextCursor": null
}
```
`items` may be empty. `nextCursor` is nonempty while another page exists and
`null` on the last page.

#### Error statuses
Invalid limit/cursor `400`; no session `401`; unexpected failure `500`.

#### Lists
Order: `lastCheckedInAt` descending, then `placeId` ascending.
Default page size 20; maximum 50. Send `nextCursor` unchanged as `cursor`.
UI map markers use valid coordinates and visible OpenStreetMap attribution.

#### Retries
Safe and repeatable. Restart at the first page if a cursor is invalid or expired.

## 5. Versions
Additive fields are compatible. Changing order, coordinates, field names,
page limits, or cursor semantics requires a new version.
