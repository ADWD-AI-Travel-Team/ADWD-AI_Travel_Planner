# Feature 1 API contract — `GET /places/{placeId}`

Status: reviewed PA3 target contract; implementation and tests remain pending.

This file defines exactly one endpoint. F1 replaces the PA#2 assignment
behavior at the same routes for the PA3 target API; no `/v2` route is planned.
Keep the PA#2 tag and submitted snapshot unchanged. The current implementation
still follows PA#2 until its coordinated implementation and tests are updated.

The list endpoint is [`GET /places`](get-places.md); available filter options
are [`GET /places/filters`](get-places-filters.md).

## 1. Conventions

- Requests and responses use UTF-8 JSON.
- Property names and enum values are case-sensitive.
- Success uses `application/json`; application errors use
  `application/problem+json`.
- Evaluate `Accept` before query validation or catalog access. If it is absent,
  `*/*`, or permits `application/json`, return JSON; if it excludes JSON,
  return 406 Problem Details.
- Every response uses `Cache-Control: no-store`.
- This is a public, anonymous, read-only endpoint.
- Public identifiers are exact, stable source IDs such as `p001`. The internal
  database UUID is never returned.
- Unknown response properties may be ignored. Unknown query keys are rejected.

## 2. Errors

| `type` | Status | Title | Condition |
| --- | ---: | --- | --- |
| `urn:travel-planner:problem:invalid-query` | 400 | Invalid query | This endpoint receives any query parameter. |
| `urn:travel-planner:problem:not-acceptable` | 406 | Not acceptable | The request does not accept the JSON success representation. |
| `urn:travel-planner:problem:not-found` | 404 | Place not found | The ID is malformed, unknown, private, draft, unpublished, inactive, deleted, or outside the public catalog. |
| `urn:travel-planner:problem:catalog-unavailable` | 503 | Catalog unavailable | The catalog cannot be read. |
| `urn:travel-planner:problem:internal-error` | 500 | Internal error | An unexpected failure prevents a valid response or a required catalog invariant is broken. |

Every application error is RFC 9457 Problem Details with `type`, `title`,
`status`, `detail`, and `instance`, using `application/problem+json`. A 400
uses `errors: { "query": [...] }`; do not echo supplied query keys or values.
`status` equals the HTTP status. The 404 response is nondisclosing: it does not
reveal whether a private, draft, unpublished, inactive, or deleted record
exists. Do not return rejected raw values, exceptions, SQL, local paths, or
secrets. The 500 detail is exactly
`An unexpected error occurred. Please try again later.`

An empty but available catalog does not make an arbitrary place ID a success;
the endpoint returns 404. Catalog unavailability is 503, not 404.

## 3. Resources

### `OpeningHours`

`openingHours` is either `null` or an object containing exactly the seven
lowercase keys `mon`, `tue`, `wed`, `thu`, `fri`, `sat`, `sun`. Each value is
an array of `OpeningPeriod` objects; an empty array means closed all day.

| Property | JSON type | Rule |
| --- | --- | --- |
| `opensAt` | string | `HH:mm`, HCMC local time, from `00:00` through `23:59`. |
| `closesAt` | string | `HH:mm`; may be `24:00` for end-of-day or a value above 24:00 through `26:00` to represent an overnight close. |

Each period has `opensAt < closesAt`; periods in a day do not overlap.
`17:00`–`26:00` belongs to the day it opens and closes at 02:00 the following
day. `00:00`–`24:00` represents a full day. `null` means hours are missing or
cannot be represented as valid weekly hours; it is not the same as a closed
day, which is an empty array for that day.

### `MenuItem`

| Property | JSON type | Rule |
| --- | --- | --- |
| `id` | string | Stable source item ID such as `p001-m1`; exact source identity. |
| `name` | string | Required display name. |
| `kind` | string | One of `ticket`, `food`, `drink`, `service`. |
| `priceVnd` | integer | Nonnegative VND estimate; no fractional amount. |

### `Photo`

| Property | JSON type | Rule |
| --- | --- | --- |
| `url` | string | Public image URL. |
| `altText` | string | Accessible description. |
| `sourceUrl` | string | Source page for the image. |
| `license` | string | Applicable license or usage terms. |
| `attribution` | string | Required display credit. |
| `displayOrder` | integer | Nonnegative order within this place. |

### `PlaceDetail`

The detail representation includes all `PlaceSummary` properties from
[`GET /places`](get-places.md), plus:

| Property | JSON type | Nullability and meaning |
| --- | --- | --- |
| `coordinates` | object | `{ "latitude": number, "longitude": number, "precision": "poi" \| "street" }`; required by the current F1 schema. `street` precision is valid and does not by itself make a place ineligible. |
| `openingHours` | `OpeningHours` or null | Weekly hours in HCMC local time. |
| `openingHoursNote` | string or null | Source-supplied hours caveat. |
| `menuItems` | `MenuItem[]` | Complete valid linked menu/ticket set; empty if missing or invalid. |
| `photos` | `Photo[]` | Complete usable photo set ordered by `displayOrder`; may be empty. |
| `interests` | string array | Catalog tags, not member profile interests. |
| `sources` | `Source[]` | Provenance for catalog facts. |

`Source` has required `url` and `covers`. `covers` is an array containing
zero or more of `hours`, `prices`, `menu`, `address`, and `status`.

For a public record that is incomplete only for planning, return 200 with the
available public details and `planningEligibility` reasons; do not hide it as
404. A malformed linked menu must not be converted into a partial menu by
silently dropping invalid items: return `menuItems: []` and mark the place
ineligible with `invalid-menu`. A missing menu also returns an empty array
with `missing-menu`. A missing/invalid hours object is `null` with the
corresponding eligibility reason. A missing photo set is `[]` and does not
change planning eligibility.

## 4. Endpoint

### `GET /places/{placeId}`

#### Request

- Authentication: none.
- Path: `placeId` is the case-sensitive source place ID. It is opaque; clients
  must not treat it as an array index or database UUID.
- Headers: If `Accept` is absent, `*/*`, or permits `application/json`, return
  JSON; if it excludes JSON, return 406 Problem Details before resolving the
  place.
- Query: none.
- Body: none.
- Any supplied query key is rejected with 400.

#### Processing

Resolve exactly one currently public, published HCMC catalog record by its
source ID. Private, draft, unpublished, inactive, deleted, and unknown IDs are
indistinguishable to the caller. Read the record, its menu items, photos, and
source metadata from one coherent catalog view.

Return the record's complete valid menu set without inventing, padding,
truncating, or double-counting ticket prices. The PO data supplies 3–8 menu
items for restaurants, cafes, bars, and malls; an attraction may have one
valid item, including a zero-priced entry item. `ticketPriceVnd` is a display
and filtering estimate; a ticket already present in `menuItems` is not an
additional item to add automatically.

`planningEligibility` is descriptive only. F4/F7 enforce eligibility when
selecting candidates and F6 revalidates the final schedule at Save. A client
must not use a previously returned `eligible: true` value as authorization
for a later request.

#### Responses

- `200 application/json`: public place detail.

```json
{
  "id": "p001",
  "name": "Bảo tàng Chứng tích Chiến tranh",
  "nameEn": "War Remnants Museum",
  "category": "museum",
  "categoryLabel": "Bảo tàng",
  "district": "Quận 3",
  "address": "28 Võ Văn Tần, phường Xuân Hòa, Quận 3, TP.HCM",
  "description": "Public place description.",
  "priceLevel": 2,
  "ticketPriceVnd": 60000,
  "indoorOutdoor": "indoor",
  "typicalDurationMin": 120,
  "thumbnail": null,
  "planningEligibility": {
    "eligible": true,
    "reasons": []
  },
  "coordinates": {
    "latitude": 10.7795,
    "longitude": 106.692,
    "precision": "poi"
  },
  "openingHours": {
    "mon": [{ "opensAt": "07:30", "closesAt": "17:30" }],
    "tue": [{ "opensAt": "07:30", "closesAt": "17:30" }],
    "wed": [{ "opensAt": "07:30", "closesAt": "17:30" }],
    "thu": [{ "opensAt": "07:30", "closesAt": "17:30" }],
    "fri": [{ "opensAt": "07:30", "closesAt": "17:30" }],
    "sat": [{ "opensAt": "07:30", "closesAt": "17:30" }],
    "sun": [{ "opensAt": "07:30", "closesAt": "17:30" }]
  },
  "openingHoursNote": null,
  "menuItems": [
    {
      "id": "p001-m1",
      "name": "Vé thông thường (người lớn)",
      "kind": "ticket",
      "priceVnd": 60000
    }
  ],
  "photos": [],
  "interests": ["history", "culture"],
  "sources": [
    {
      "url": "https://ticket.baotangchungtichchientranh.vn/",
      "covers": ["prices", "menu"]
    }
  ]
}
```

The example demonstrates the wire shape; the live values must come from the
published source data. `openingHours` may be null for a publicly browsable but
incomplete record. `nameEn`, price/duration fields, `thumbnail`, and notes
follow their documented nullability. Coordinates are always present.

#### Error statuses

- Any query parameter: `400 invalid-query`.
- Unknown, malformed, private, draft, unpublished, inactive, or deleted place ID:
  `404 not-found`.
- Catalog unavailable: `503 catalog-unavailable`.
- Unexpected failure or broken required invariant: `500 internal-error`.

#### Lists

`menuItems`, `photos`, `interests`, `sources`, and each opening-hours day are
unpaginated. `menuItems` are ordered by source order/ID; photos by
`displayOrder`; sources and interests preserve catalog order. Empty arrays
mean no available entries. Missing values use `null` only where the schema
allows null; absent JSON properties are not used to represent missing data.

#### Retries

Read-only and safe to repeat. No `Idempotency-Key`, ETag, or snapshot token is
defined. A retry may return changed catalog content after a publication.

## 5. Acceptance / contract-test matrix

1. Anonymous request for a public source ID returns 200 and the complete detail
   schema; internal UUIDs are absent.
2. A public but planning-incomplete record returns 200 with eligibility
   reasons, null/empty fields as specified, and remains non-plannable.
3. Unknown, malformed, private, draft, unpublished, inactive, and deleted IDs all return
   the same nondisclosing 404 problem type/status.
4. Opening-hours tests cover closed day, multiple periods, full-day 00:00–24:00,
   overnight close through 26:00, missing and invalid hours.
5. Menu tests preserve all valid source IDs/prices, allow a single
   zero-priced attraction entry, and do not silently discard malformed items
   to form a partial menu.
6. Photo tests cover no photos, ordered photos, required attribution/license,
   and no effect on planning eligibility.
7. Any query key returns 400 with a generic `query` error key; unsupported
   Accept returns 406; catalog unavailability returns 503; unexpected failure
   returns safe 500.
8. Responses use the documented media type and no-store header and do not leak
   private catalog records or implementation details.

These are planned cases; this contract does not claim implementation or test
completion.
