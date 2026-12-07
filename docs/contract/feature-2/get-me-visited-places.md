# Feature 2 API contract — `GET /place/visited-places`

This file is the specification. If implementation disagrees, implementation is wrong.
If this file is wrong, change it in a separately reviewed commit that records why.

## 1. Conventions
- Requests/responses use JSON, UTF-8.
- Pagination is 1-based and uses page numbers.
- 4xx/5xx responses use RFC 9457 `application/problem+json`.

## 2. Errors
| `type` | Status | Title | When |
| --- | --- | --- | --- |
| `https://ai-travel.example/problems/invalid-pagination` | 400 | Invalid pagination | Invalid or unreadable page/pageSize |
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
### `GET /place/visited-places`

#### Request
- Method: `GET`
- Path: `/place/visited-places`
- Authentication: valid session required
- Headers: `Accept: application/json` recommended
- Query:

| Parameter | Rule | Default |
| --- | --- | --- |
| `page` | Integer >= 1 | 1 |
| `pageSize` | Integer 1–50 | 20 |

- Body: none

#### Processing
Derive visited places only from committed check-ins for the authenticated account.
Exclude removed/ineligible catalog places.

#### Responses
- `200 application/json`
```json
{
  "items": [],
  "pageNumber": 1,
  "pageSize": 20,
  "totalCount": 0,
  "totalPages": 0,
  "hasNextPage": false,
  "hasPreviousPage": false
}
```
`items` may be empty, including when `page` is greater than `totalPages`.

#### Error statuses
Invalid page/pageSize `400`; no session `401`; unexpected failure `500`.

#### Lists
Order: `lastCheckedInAt` descending, then `placeId` ascending.
Pages are 1-based. Default page is 1, default page size is 20, and maximum page size is 50.
UI map markers use valid coordinates and visible OpenStreetMap attribution.

#### Retries
Safe and repeatable for unchanged data. Inserts or removals may shift entries between pages.

## 5. Versions
This contract replaces the earlier cursor-based pagination with page-number pagination.
If the cursor contract has already been released, this breaking change requires a new API
version. Additive fields are compatible. Changing order, coordinates, pagination semantics,
or field names/types also requires a new version.
