# F10.1 initial moment feed and creation contract

Status: initial slice implemented in this branch; comments are specified in
[post-comments.md](./post-comments.md) and remaining F10.1 behavior is
tracked in the [feature spec](../../Specs/feature-10-1-moment-posts-and-interactions.md).

## Scope

| Method | Path | Purpose | Auth |
| --- | --- | --- | --- |
| `GET` | `/feed` | Read up to 50 visible moments and approved promotions, newest first, including `commentCount`. | Member session |
| `POST` | `/me/moments` | Create a text moment with an optional active place. | Member session + CSRF |

The feed is ordered by creation time descending, then post ID ascending. It
uses the shared `posts` storage and contains moments plus only approved,
non-withdrawn promotions. Block visibility,
cursor pagination, and feed/moment rate limits are not implemented in this slice.

## `GET /feed`

Response `200`:

```json
{
  "items": [
    {
      "postId": "opaque-post-id",
      "kind": "moment",
      "title": null,
      "text": "Found a quiet cafe after the rain.",
      "placeId": "place-123",
      "createdAt": "2026-12-03T08:00:00Z",
      "isPromotional": false,
      "commentCount": 2
    }
  ]
}
```

`placeId` may be null. Returns `401` when no valid session is present.

## `POST /me/moments`

Request:

```json
{
  "text": "Found a quiet cafe after the rain.",
  "placeId": "place-123"
}
```

`text` is trimmed and must contain 1–2,000 Unicode characters. `placeId` may be
omitted or null; when supplied it must match a published catalog place. The
server derives the author and creation timestamp from the session and server
clock. Unknown JSON properties are rejected by the API's strict JSON settings.

Responses: `201` created; `400` malformed body or unknown property; `401` no
session; `403` anti-forgery or disallowed Origin; `404` unknown or unpublished
place; `413` body over 16 KiB; `422` blank or overlong text.

## Storage

The shared `posts` table stores post ID, `kind`, account ID, optional place ID,
text, creation timestamp, and soft-delete timestamp. Promotion rows additionally
use title, moderation status, and withdrawal timestamp. Place data remains
read-only. `promotion_decisions` stores the one-record decision audit. The EF
Core migration is `AddSharedPostsAndPromotions` and must be applied through the
normal deployment migration process.
