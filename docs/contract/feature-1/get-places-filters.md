# Feature 1 API contract — `GET /places/filters`

Status: reviewed PA3 target contract; implementation and tests remain pending.

This file defines exactly one endpoint. F1 replaces the PA#2 assignment
behavior at the same routes for the PA3 target API; no `/v2` route is planned.
Keep the PA#2 tag and submitted snapshot unchanged. The current implementation
still follows PA#2 until its coordinated implementation and tests are updated.

## 1. Conventions

- Requests and responses use UTF-8 JSON.
- Property names and filter values are case-sensitive.
- Successful responses use `application/json`; application errors use
  `application/problem+json`.
- Evaluate `Accept` before catalog access. If it is absent, `*/*`, or permits
  `application/json`, return JSON; if it excludes JSON, return 406 Problem
  Details.
- Responses use `Cache-Control: no-store`.
- This is a public, anonymous, read-only endpoint. No session, role, group,
  authorization header or API key is required.
- Unknown response properties may be ignored by clients. Unknown query
  parameters are rejected.

## 2. Errors

| `type` | Status | Title | Condition |
| --- | ---: | --- | --- |
| `urn:travel-planner:problem:invalid-query` | 400 | Invalid query | A query parameter is supplied; this endpoint accepts none. |
| `urn:travel-planner:problem:not-acceptable` | 406 | Not acceptable | The request does not accept the JSON success representation. |
| `urn:travel-planner:problem:catalog-unavailable` | 503 | Catalog unavailable | The catalog cannot be read. |
| `urn:travel-planner:problem:internal-error` | 500 | Internal error | An unexpected failure prevents a valid response or the catalog violates a required invariant. |

Every application error is RFC 9457 Problem Details with `type`, `title`,
`status`, `detail`, and `instance`, using `application/problem+json`. A 400
contains `errors: { "query": [...] }`; do not echo the supplied query key or
value. The response body's `status` equals the HTTP status. Errors do not
include rejected raw values, exception details, SQL, file paths or secrets.
The 500 detail is `An unexpected error occurred. Please try again later.`

The application distinguishes an available catalog containing no public
places from an unavailable catalog: the former returns 200 with empty option
collections; the latter returns 503, never a success-shaped empty fallback.

## 3. Resources

### `FilterOption`

| Property | JSON type | Rule |
| --- | --- | --- |
| `value` | string or integer | The exact value accepted by the corresponding list filter. |
| `label` | string | Human-readable label. Does not replace `value` in requests. |

Categories use their stable dataset `category` as `value` and `category_vi`
as `label`. District values are the exact legacy district names from the
shared dataset; their labels equal their values. Price-level values are
integers 1–4, with labels describing the dataset's approximate spending bands.

## 4. Endpoint

### `GET /places/filters`

#### Request

- Authentication: none.
- Headers: If `Accept` is absent, `*/*`, or permits `application/json`, return
  JSON; if it excludes JSON, return 406 Problem Details before reading the
  catalog.
- Query: none.
- Body: none.
- Any query key, including an empty key, is rejected with 400. Repeated and
  unknown keys are not ignored.

#### Processing

Read one coherent view of the currently published public HCMC catalog;
exclude private, draft, unpublished, inactive, and deleted records.
Categories and districts contain the distinct values present in public
records, including records that are not planning-eligible but remain publicly
browsable. Categories and districts are sorted by ordinal value. Price levels
contain all four supported levels in ascending numeric order, even when the
current catalog has no record at a particular level.

The endpoint exposes no internal database IDs, eligibility internals, private
or draft records, or personal data. It does not expose a dataset version:
there is currently no implemented catalog-metadata table or agreed public
version identifier.

#### Responses

- `200 application/json`: all supported filter options.

```json
{
  "categories": [
    { "value": "art_culture", "label": "Nghệ thuật, workshop & show" },
    { "value": "cafe", "label": "Cà phê & trà" }
  ],
  "districts": [
    { "value": "Bình Thạnh", "label": "Bình Thạnh" },
    { "value": "Quận 1", "label": "Quận 1" }
  ],
  "priceLevels": [
    { "value": 1, "label": "< 50,000 VND" },
    { "value": 2, "label": "50,000–150,000 VND" },
    { "value": 3, "label": "150,000–400,000 VND" },
    { "value": 4, "label": "> 400,000 VND" }
  ]
}
```

The example is illustrative; the returned category and district values come
from the active public catalog. Every response includes all three arrays,
which may be empty except that `priceLevels` always contains levels 1–4.

#### Error statuses

- Invalid or any supplied query parameter: `400 invalid-query`.
- Catalog unavailable: `503 catalog-unavailable`.
- Unexpected failure or catalog invariant failure: `500 internal-error`.

#### Lists

All arrays are unpaginated and have deterministic ordering. There are no
duplicate values. Option changes track the published catalog; clients must
reload options rather than assume that a previous list remains current forever.

#### Retries

The operation is read-only and safe to repeat. It has no `Idempotency-Key`,
ETag, snapshot token, or replay header. A retry may return different options
after a catalog publication.

## 5. Acceptance / contract-test matrix

1. Anonymous request returns 200 and all three required arrays.
2. Category values/labels match the shared dataset; all current public
   categories are represented once.
3. District values match exact legacy dataset names; no normalized aliases or
   translated values are substituted.
4. Price levels are exactly 1, 2, 3, 4 in ascending order.
5. Ineligible but publicly browsable records may contribute their category and
   district; private, draft and unpublished records never do.
6. Available empty catalog returns 200 with empty `categories` and
   `districts`, and all price levels; a catalog read failure returns 503.
7. Any query key returns 400 Problem Details and does not read the catalog.
8. Unexpected catalog failure returns safe 500 Problem Details with no
   exception information.
9. Responses have the required media type and `Cache-Control: no-store`.

No contract test or implementation is claimed by this proposed document.
