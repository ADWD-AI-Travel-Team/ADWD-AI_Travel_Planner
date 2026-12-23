# F10.2 business promotions and approval contract

Promotions and moments share the `posts` database table. A promotion is a post
with `kind: "promotion"`, a title, and server-owned moderation state.

## Endpoints

| Method | Path | Success | Authorization |
| --- | --- | --- | --- |
| `POST` | `/business/promotions` | `202` pending promotion | Active `business` role + session + CSRF |
| `GET` | `/business/promotions?status=pending&limit=50` | `200` own submissions | Active `business` role |
| `GET` | `/business/promotions/{promotionId}` | `200` own status/content | Owner business or `administrator` |
| `GET` | `/admin/promotions?status=pending&limit=20` | `200` queue | `administrator` |
| `PUT` | `/admin/promotions/{promotionId}/decision` | `200` resulting status | `administrator` + CSRF |
| `DELETE` | `/business/promotions/{promotionId}` | `204` withdrawn | Owning business + CSRF |

Request bodies cannot set account IDs, role, `kind`, or moderation state.
Promotion title is 1–120 characters and text is 1–2,000 characters. A place,
when supplied, must be an active published catalog place.

The create response is `202` with `{ promotionId, status: "pending" }` semantics
represented by the promotion response. Pending, rejected, and withdrawn rows
are never returned to ordinary member feed reads. An administrator decision is
audited once in `promotion_decisions`; repeating the same decision is idempotent
and a conflicting decision returns `409`.

## Shared feed response

Feed items use the same shape for both post kinds:

```json
{
  "postId": "opaque-post-id",
  "kind": "promotion",
  "title": "Weekend tasting",
  "text": "Try our new menu this Saturday.",
  "placeId": "place-123",
  "createdAt": "2026-12-03T08:00:00Z",
  "isPromotional": true
}
```

For moments, `kind` is `moment`, `title` is null, and `isPromotional` is false.
Promotion content is excluded from all F4 agent queries, results, prompts, logs,
and schedule inputs regardless of moderation status.
