# F10.1 post comments contract

Status: implemented in this branch; full F10.1 scope is tracked in the
[feature spec](../../Specs/feature-10-1-moment-posts-and-interactions.md).

## Visibility rule

Comments may be listed, created, or deleted **only** on posts that satisfy all of:

- `deleted_at IS NULL`
- `withdrawn_at IS NULL`
- `kind = 'moment'`, **or** (`kind = 'promotion'` AND `moderation_status = 'approved'`)

Pending, rejected, withdrawn, soft-deleted, and unknown posts return `404`
without revealing moderation or existence state.

## Endpoints

| Method | Path | Purpose | Auth |
| --- | --- | --- | --- |
| `GET` | `/posts/{postId}/comments?cursor={cursor}&limit={limit}` | List non-deleted comments on a visible post, oldest first. | Member session |
| `POST` | `/posts/{postId}/comments` | Add a text comment to a visible post. | Member session + CSRF + Origin |
| `DELETE` | `/comments/{commentId}` | Soft-delete the caller's own comment. | Member session + CSRF + Origin |

Every response sets `Cache-Control: no-store`.

## `GET /posts/{postId}/comments`

- Query parameters:
  - `limit`: integer `1–50` (default `20`). Out-of-range values return `400`.
  - `cursor`: optional opaque pagination token from a previous `nextCursor`. Malformed cursors return `400`.
- Ordering: `created_at` ascending, then `comment_id` ascending.
- Response `200`:

```json
{
  "items": [
    {
      "commentId": "opaque-comment-id",
      "authorDisplayName": "Traveler",
      "text": "Thanks for sharing!",
      "createdAt": "2026-12-23T15:00:00Z",
      "canDelete": true
    }
  ],
  "nextCursor": null
}
```

- Other responses: `400` invalid cursor or limit; `401` no session; `404` post missing or not commentable.

## `POST /posts/{postId}/comments`

Request (`application/json`, max 16 KiB):

```json
{
  "text": "Thanks for sharing!"
}
```

- `text` is trimmed and must contain `1–1,000` Unicode scalar values (runes).
- Author account ID and creation timestamp are derived from the session and server clock.
- Unknown JSON properties are rejected (`400`) by strict JSON settings.
- Rate limit: max **30 comments per member per rolling 1-minute window** (`429` when exceeded).
- Responses: `201` created (`Location: /comments/{commentId}`); `400` malformed JSON or unknown property; `401` no session; `403` missing/invalid CSRF token or disallowed Origin; `404` post missing or not commentable; `413` body over 16 KiB; `422` blank or overlong text; `429` rate limit exceeded.

## `DELETE /comments/{commentId}`

- Only the comment author may delete their own comment.
- Soft-deletes the record by setting `deleted_at`; comments cannot be edited.
- Responses: `204` deleted; `401` no session; `403` missing/invalid CSRF token, disallowed Origin, or caller is not the comment author; `404` comment missing, already deleted, or parent post not commentable.

## Storage

The `post_comments` table stores:

- `comment_id` (UUID PK)
- `post_id` (UUID FK → `posts.post_id`, `RESTRICT`)
- `account_id` (UUID FK → `AspNetUsers.id`, `RESTRICT`)
- `text` (`varchar(1000)`, `CHECK char_length(text) BETWEEN 1 AND 1000`)
- `created_at` (`timestamp with time zone`)
- `deleted_at` (`timestamp with time zone`, nullable)

Indexes: `(post_id, created_at, comment_id)` and `(account_id, created_at)`.
The EF Core migration is `AddPostComments` and must be applied separately with
explicit approval.
