# Feature 1 API contract — `GET /places`

Status: reviewed PA3 target contract; implementation and tests remain pending.

This file defines exactly one endpoint. F1 replaces the PA#2 assignment
behavior at the same path for the PA3 target API; no `/v2` route is introduced
because PA#2 was not released as a production API. Keep the PA#2 tag and
submitted snapshot unchanged. The current implementation still follows PA#2
until its coordinated implementation and tests are updated; this contract is
not evidence that F1 behavior is already running.

The matching option endpoint is
[`GET /places/filters`](get-places-filters.md); the detail endpoint is
[`GET /places/{placeId}`](get-place-detail-placeId.md).

## 1. Conventions

### Purpose, access, and identity

List public HCMC places for browsing and for downstream planning selection.
The endpoint is anonymous and read-only. It does not call a model, expose
personal data, start a plan, or authorize a place for Save.

The public place identifier is the stable source string from the shared data
(`p001`, for example), not the internal database UUID. The API never exposes
internal place or menu primary keys. `source_place_id` and `source_item_id`
are the source identities represented by the public API.

### Wire conventions

- Requests and responses use UTF-8 JSON.
- Property names and filter values are case-sensitive.
- Success uses `application/json`; application errors use
  `application/problem+json`.
- Every response uses `Cache-Control: no-store`.
- Unknown response properties may be ignored. Unknown query keys are rejected.
- A request body is not defined and is ignored; clients should not send one.
- An `Authorization` header or cookie does not change catalog visibility.

## 2. Errors

| `type` | Status | Title | Condition |
| --- | ---: | --- | --- |
| `urn:travel-planner:problem:invalid-query` | 400 | Invalid query | A key, occurrence, syntax, range, enum, or interval rule fails. |
| `urn:travel-planner:problem:not-acceptable` | 406 | Not acceptable | The request does not accept the JSON success representation. |
| `urn:travel-planner:problem:catalog-unavailable` | 503 | Catalog unavailable | The catalog cannot be read. |
| `urn:travel-planner:problem:internal-error` | 500 | Internal error | An unexpected failure prevents a valid response or a required catalog invariant is broken. |

Every application error is RFC 9457 Problem Details with `type`, `title`,
`status`, `detail`, and `instance`, using `application/problem+json`. A 400
also has a nonempty `errors` object. For recognized query parameters, use the
canonical parameter name as the key. Group unknown query parameters under the
fixed key `query`; never echo client-supplied unknown keys or rejected values.
Each value is a nonempty array of messages. `status` equals the HTTP response
status. Do not include exceptions, SQL, local paths, or secrets. The 500
detail is exactly `An unexpected error occurred. Please try again later.`

Evaluate `Accept` before query validation or catalog access. If it is absent,
`*/*`, or permits `application/json`, success uses `application/json`. If it
excludes JSON, return 406 Problem Details.

An available empty catalog is a valid 200. An unavailable catalog is 503,
not an empty success.

## 3. Resources

### `PlanningEligibility`

| Property | JSON type | Rule |
| --- | --- | --- |
| `eligible` | boolean | Whether the place currently satisfies F1 planning-data requirements. |
| `reasons` | string array | Stable reason codes; empty when `eligible` is true. |

The proposed reason codes are:

- `missing-opening-hours`
- `invalid-opening-hours`
- `missing-ticket-price`
- `invalid-ticket-price`
- `missing-menu`
- `invalid-menu`
- `missing-required-data`
- `planning-restricted`

`missing-required-data` covers a missing or invalid indoor/outdoor
classification. Missing `priceLevel`, `typicalDurationMin`, or an empty
`interests` array alone does not make a place ineligible. A missing or invalid
ticket/admission price and an incomplete or invalid menu use their specific
reason codes above.

This is explanatory public catalog metadata, not an authorization token.
F4/F7 must independently enforce eligibility on the server, and F6 must
recheck current data at Save.

### `PlaceSummary`

| Property | JSON type | Nullability and meaning |
| --- | --- | --- |
| `id` | string | Required stable source ID, e.g. `p001`. |
| `name` | string | Required Vietnamese display name. |
| `nameEn` | string or null | Optional English display name. |
| `category` | string | Exact dataset category code. |
| `categoryLabel` | string | Dataset `category_vi`. |
| `district` | string | Exact legacy district label from the dataset. |
| `address` | string | Public address. |
| `description` | string | Public short description. |
| `priceLevel` | integer or null | 1–4; null when unavailable; does not by itself affect planning eligibility. |
| `ticketPriceVnd` | integer or null | Nonnegative planning estimate; null when missing or invalid. |
| `indoorOutdoor` | string or null | `indoor` or `outdoor`; null when missing or invalid in a public incomplete record, which is then planning-ineligible. |
| `typicalDurationMin` | integer or null | Positive advisory estimate, when available; null does not by itself affect planning eligibility. |
| `thumbnail` | `Photo` or null | First usable photo in display order; absent photo does not affect eligibility. |
| `planningEligibility` | `PlanningEligibility` | Required; never inferred by the client. |

`Photo` has required `url`, `altText`, `sourceUrl`, `license`, `attribution`,
and `displayOrder` properties. A missing photo is represented by `null`, not
an invented URL.

## 4. Endpoint

### `GET /places`

#### Request

- Authentication: none.
- Headers: If `Accept` is absent, `*/*`, or permits `application/json`, return
  JSON; if it excludes JSON, return 406 Problem Details.
- Body: none.
- Query keys are optional; defaults apply only when the key is absent.

| Key | Type and accepted values | Default | Rule |
| --- | --- | --- | --- |
| `page` | ASCII digits, integer 1–100000 | 1 | No clamping or sign/decimal/exponent syntax. Leading zeroes are accepted. |
| `pageSize` | ASCII digits, integer 1–50 | 10 | No clamping. Leading zeroes are accepted. |
| `category` | Exact current category code | No filter | See `GET /places/filters`; values are case-sensitive. |
| `district` | Exact current district value | No filter | See `GET /places/filters`; no aliases or normalization. |
| `priceLevel` | ASCII digits, integer 1–4 | No filter | Matches the stored level exactly. |
| `planningEligible` | Exactly `true` | No eligibility filter | `true` returns eligible places only. `false` is invalid; omit the key to include all public records. |
| `visitStart` | `YYYY-MM-DDTHH:mm+07:00` | No time filter | Must be supplied together with `visitEnd`. |
| `visitEnd` | `YYYY-MM-DDTHH:mm+07:00` | No time filter | Must be later than `visitStart`. |

For date-time query values, the `+` in `+07:00` must be percent-encoded as
`%2B` in the URL. The values denote Ho Chi Minh City local time; other offsets,
UTC `Z`, invalid calendar dates, seconds, and surrounding whitespace are not
accepted. The interval is half-open `[visitStart, visitEnd)`. The contract
does not impose a maximum interval duration.

`visitStart` and `visitEnd` define an availability search window, not the
duration of a planned stop. The window is half-open. A place matches when at
least one valid opening period overlaps a positive duration of the window; it
need not remain open continuously throughout the window, and a closed gap in
the window does not prevent a match. An opening period that ends exactly at
`visitStart`, or begins exactly at `visitEnd`, does not overlap. Overnight
hours belong to the day on which they open: Saturday 17:00–26:00 overlaps a
Sunday 01:00–03:00 window, but not a window beginning at Sunday 02:00.
There is no product-level maximum window duration. When a window is supplied,
records with missing/invalid hours cannot match it. Without a window,
publicly browsable incomplete records remain visible with their eligibility
reasons. F4/F6 must validate the exact scheduled stop separately; a match here
does not guarantee that the place is open for the entire planned visit.

The parsed query collection is validated before catalog access. Every known
key may occur at most once. Unknown keys, empty values, invalid values, and
repeated keys are rejected; values are not trimmed, case-folded or defaulted.
Report all invalid parsed key groups in one 400, using canonical keys for
known parameters and one fixed `query` key for unknown parameters. Do not echo
unknown key names or rejected values. Do not decode keys or values a second
time. Framework/server rejection before routing is outside this application
contract.

`category`, `district`, and `priceLevel` filters combine using AND. `page` and
`pageSize` do not affect the filtered total. Changing a filter resets the
frontend's page to 1; this is client behavior and does not change the API's
handling of an explicitly requested page.

#### Processing

1. Read one coherent catalog snapshot.
2. Select public, published HCMC records; exclude private, draft, unpublished,
   inactive, and deleted records.
3. Preserve public records whose planning data is incomplete when their public
   summary fields remain renderable. Attach `planningEligibility`; never mark
   a record eligible merely because an internal flag says so.
4. Apply supplied category, district, price level, eligibility, and
   availability-window overlap filters using exact values and AND semantics.
5. Calculate `totalItems` after all filters and before pagination.
6. Sort by source place ID in ordinal ascending order (`p001`, `p002`, ...).
   Do not sort by internal UUID, display name, culture-specific collation, or
   catalog insertion order.
7. Apply offset pagination and return metadata from the same snapshot.

Planning eligibility requires usable weekly opening hours, a present
nonnegative ticket/admission price, a valid indoor/outdoor classification, and
a complete valid linked menu set with at least one item. A valid zero-priced
item qualifies. `priceLevel`, `typicalDurationMin`, and place-interest tags
are optional/advisory and do not by themselves determine eligibility.
Attractions may have one valid item; do not pad or truncate supplied menus.
For categories with PO-specified 3–8 menu items, return the supplied set.
Ticket prices are planning estimates; a ticket already represented by a menu
item is not charged a second time by this endpoint or by the client.

Invalid menu entries are not silently dropped to make a partial menu appear
eligible. Eligibility is calculated from the complete source-linked menu
set. This list endpoint does not return menu items; they are in the detail
response.

#### Responses

- `200 application/json`: page of public place summaries.

```json
{
  "items": [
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
      }
    }
  ],
  "page": 1,
  "pageSize": 10,
  "totalItems": 1,
  "totalPages": 1
}
```

`items` is always present and may be empty. `page`, `pageSize`, `totalItems`,
and `totalPages` are required integers. `totalPages` is zero when
`totalItems` is zero; otherwise it is `ceil(totalItems / pageSize)`. An
out-of-range page within the accepted page range returns 200 with an empty
`items` array and the correct totals. A page beyond the maximum is a 400.

#### Error statuses

- Invalid query, including unsupported category/district/price values or
  incomplete/invalid time interval: `400 invalid-query`.
- Catalog unavailable: `503 catalog-unavailable`.
- Unexpected failure or invalid required catalog invariant: `500 internal-error`.

#### Lists and consistency

The list and totals in one response describe the same catalog snapshot. There
is no cross-request snapshot token: additions/removals between page requests
may change totals or shift results. With an unchanged catalog and query,
sorting and pagination are deterministic and consecutive pages do not overlap.

#### Retries

GET is read-only and safe to repeat. No `Idempotency-Key`, replay header,
ETag, or snapshot token is defined. Clients may retry transport failures and
503/500 with bounded backoff; a 400 requires correcting the query first.

## 5. PA2 baseline and PA3 target

The PA#2 contract at `/places` uses numeric IDs and a smaller category,
district, and response schema. PA#2 was an assignment milestone, not a
production API with clients that require compatibility. F1 is the PA3 target
for the same `/places` route and intentionally changes those semantics to
source string IDs and the shared catalog; no `/v2/places` route is planned.
Preserve the PA#2 tag and submitted snapshot unchanged. The implementation and
tests still need coordinated updates before this target behavior is live.

## 6. Acceptance / contract-test matrix

1. Anonymous request returns page 1/size 10 with deterministic source-ID sort.
2. Category, district, price level, and `planningEligible` each filter exactly;
   combined filters use AND and totals describe the filtered set.
3. Default browsing includes renderable public incomplete records with
   `planningEligibility`; `planningEligible=true` excludes them, while
   `planningEligible=false` returns 400.
4. A window matches if any verified opening period overlaps it; missing or
   invalid hours do not match. Test partial overlaps, closed gaps, exact
   boundaries, overnight carry-over, and multi-day windows.
5. Inactive records are absent from list results and totalItems.
6. Test category/district exact values, price levels 1–4, unknown keys,
   duplicate keys, empty values, invalid numeric syntax, and invalid intervals.
7. Test page boundaries, empty result, beyond-last-page, totals, and numeric
   `page`/`pageSize` limits.
8. Test missing/zero ticket price, zero-priced valid menu item, no menu, and a
   malformed menu that must not be silently reduced to a valid partial menu.
9. Catalog read failure returns 503; unexpected/invariant failure returns safe
   500; invalid query does not access the catalog.
10. Every application response has the documented media type, no-store
    header, and no internal UUID, private data, stack trace, or secret. Test
    JSON-acceptable and unsupported Accept headers, including 406.

These are planned cases; this contract does not claim that they are implemented
or tested.

## 7. Decisions recorded for implementation

The F1 target uses same-route replacement of the PA#2 assignment API, any
opening-window overlap with no product-level maximum, hidden `inactive`
records, canonical known query-error keys plus generic `query` for unknown or
disallowed keys, and `planningEligible=true` as the only eligibility filter.
Planning requires usable hours, nonnegative admission/ticket price, a complete
valid menu, and known indoor/outdoor classification. Price level, typical
duration and interest tags remain optional/advisory. `priceLevels` uses
`{value,label}` objects; photos are optional and remain empty until a licensed
source is approved; unsupported JSON `Accept` returns 406 Problem Details.
These decisions do not claim implementation or test completion.
