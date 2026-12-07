# Feature 2 API contract — `GET /me/want-to-go`

This file is the specification. If implementation disagrees, implementation is wrong.
If this file is wrong, change it in a separately reviewed commit that records why.

## 1. Conventions
- Requests and responses use JSON, UTF-8.
- Pagination is 1-based and uses page numbers.
- 4xx/5xx responses use RFC 9457 `application/problem+json`.

## 2. Errors
| `type` | Status | Title | When |
| --- | --- | --- | --- |
| `https://ai-travel.example/problems/invalid-pagination` | 400 | Invalid pagination | Invalid or unreadable page/pageSize |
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
| `page` | Integer >= 1 | 1 |
| `pageSize` | Integer 1–50 | 20 |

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
  "pageNumber": 1,
  "pageSize": 20,
  "totalCount": 1,
  "totalPages": 1,
  "hasNextPage": false,
  "hasPreviousPage": false
}
```
`items` may be empty, including when `page` is greater than `totalPages`.

#### Error statuses
Invalid page/pageSize `400`; no session `401`; unexpected failure `500`.

#### Lists
Order: `savedAt` descending, then `placeId` ascending.
Pages are 1-based. Default page is 1, default page size is 20, and maximum page size is 50.

#### Retries
Safe and repeatable for unchanged data. Inserts or removals may shift entries between pages.

## 5. Versions
This contract replaces the earlier cursor-based pagination with page-number pagination.
If the cursor contract has already been released, this breaking change requires a new API
version. Additive fields are compatible. Changing order, pagination semantics, or field
names/types also requires a new version.
