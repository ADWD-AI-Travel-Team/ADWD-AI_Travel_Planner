# F10.1 Moment posts and interactions

Status: draft · Owner: team · Feature of: AI Travel Planner

Implementation note (2026-12-23): this branch now implements signed-in
chronological feed reads (`GET /feed`, including approved non-withdrawn
promotions and `commentCount`), text moment creation (`POST /me/moments`) with
an optional published catalog place, and post comments
(`GET /posts/{postId}/comments`, `POST /posts/{postId}/comments`,
`DELETE /comments/{commentId}`). Comments are restricted strictly to
non-deleted `moment` posts and `approved`, non-withdrawn, non-deleted
`promotion` posts. Likes, author display names on feed items, feed cursor
pagination, direct post reads, moment deletion, moment/feed rate limits, and
F10.5 block visibility remain pending.
See [the initial moment contract](../contract/feature-10/moments-initial-slice.md)
and [the post comments contract](../contract/feature-10/post-comments.md).

## Goal

Let signed-in members create text moments and interact with visible moments and approved promotional posts through likes and comments.

## Scope

### In

- Create, list, read, and delete a member's own text moment.
- Optionally associate a moment with one active catalog place.
- Chronological member feed with likes and comments.
- Idempotent like/unlike actions and comment creation/deletion.
- Respect approved-promotion visibility from [F10.2](./feature-10-2-business-promotions-approval.md) and block visibility from [F10.5](./feature-10-5-blocking-and-reporting.md).

### Out

- Photo/video uploads, attachments, external links, editing posts/comments, anonymous posts, personalized ranking, or public access outside the signed-in application.
- Private messaging, follows, or connections.
- Promotional-post submission and approval, defined in F10.2.
- Report review and blocking mechanics, defined in F10.5.

## Flow

1. A signed-in member opens the feed. A new member with no posts receives an empty feed.
2. The member creates a text moment, optionally linked to an active catalog place.
3. Members browse the chronological feed and may like or comment on visible moment posts and approved promotions.
4. An author may delete their own moment or comment. A deleted moment is no longer available for new interaction.

## Contract

All endpoints require a valid session. The backend derives the author and acting member from the session; clients cannot provide an author/account ID. State-changing browser requests use the F2 anti-forgery and Origin checks.

### Feed and post reads

#### `GET /feed?cursor={cursor}&limit={limit}`

Returns moment posts and approved promotions visible to the caller, ordered by `createdAt` descending and post ID ascending to break ties. Pending, rejected, withdrawn, and blocked-member posts are omitted. The first page may be empty.

Each item contains:

```json
{
  "postId": "post-opaque-id",
  "kind": "moment",
  "authorDisplayName": "Member",
  "text": "Found a quiet cafe after the rain.",
  "placeId": "place-123",
  "createdAt": "2026-12-03T08:00:00Z",
  "likedByMe": false,
  "likeCount": 2,
  "commentCount": 1
}
```

`placeId` may be null. A promotional item uses `kind: "promotion"` and `isPromotional: true`; F10.2 defines its fields and visibility.

Responses: `200`; `400` invalid cursor or limit; `401` no session; `429` more than 60 feed reads per member per minute.

#### `GET /posts/{postId}`

Returns one post only if it is visible to the caller under F10.2 and F10.5. Pending, rejected, withdrawn, unknown, and blocked-author posts return `404` without revealing their state.

### Create and delete a moment

#### `POST /me/moments`

Request:

```json
{
  "text": "Found a quiet cafe after the rain.",
  "placeId": "place-123"
}
```

- `text` is trimmed, nonblank, and 1-2,000 Unicode characters.
- `placeId` is optional and, if supplied, must identify an active catalog place.
- The server sets the author and creation timestamp.
- Unknown request properties, including any client-supplied author ID, are rejected.

Responses: `201` created; `400` malformed body or unknown properties; `401` no session; `404` place is unknown or inactive; `413` body over 16 KiB; `422` invalid text; `429` more than 10 moment posts per member per day.

The author may delete their own moment with `DELETE /posts/{postId}`. It returns `204` if deleted or already deleted, `401` without a session, `403` if the caller is not the author, and `404` if the post is unavailable. Deletion is a soft delete for audit and referential integrity; the post is immediately omitted from member reads.

### Likes

- `PUT /posts/{postId}/like` adds the caller's like.
- `DELETE /posts/{postId}/like` removes the caller's like.
- Both are idempotent and return `204` if the requested state already exists.
- A unique `(postId, memberId)` constraint prevents duplicate likes.
- Only a visible moment or approved promotion can be liked.
- Responses also include `401` without a session, `404` for non-visible content, and `429` above 60 like mutations per member per minute.

### Comments

#### `GET /posts/{postId}/comments?cursor={cursor}&limit={limit}`

Returns visible comments ordered by `createdAt` ascending and comment ID ascending, only when the parent post is a non-deleted `moment` or an `approved`, non-withdrawn, non-deleted `promotion`. Each item contains `commentId`, `authorDisplayName`, `text`, `createdAt`, and `canDelete`. Comments hidden by F10.5 block rules are omitted once F10.5 is implemented.

Responses: `200`; `400` invalid cursor or limit; `401` no session; `404` post is missing, pending, rejected, withdrawn, or deleted.

#### `POST /posts/{postId}/comments`

Request: `{"text":"Thanks for sharing!"}`.

Text is trimmed and must contain 1-1,000 Unicode characters. The post must be a non-deleted `moment` or an `approved`, non-withdrawn, non-deleted `promotion`. Pending, rejected, withdrawn, deleted, and unknown posts return `404` without revealing their moderation state.

Responses: `201` created; `400` malformed body or unknown properties; `401` no session; `403` missing/invalid CSRF token or disallowed Origin; `404` post is missing or not visible; `413` body over 16 KiB; `422` invalid text; `429` more than 30 comments per member per minute.

The comment author may delete their own comment using `DELETE /comments/{commentId}` (with CSRF and Origin checks). It returns `204`; `401` without a session; `403` if CSRF/Origin fails or the caller is not its author; `404` if missing, already deleted, or the parent post is not visible. Comments cannot be edited.

### Limits

- Feed and comment pages default to 20 items and accept 1-50. Invalid cursors or limits return `400`.
- JSON bodies are limited to 16 KiB.
- Moment, like, and comment rate limits are per authenticated member and use rolling one-minute windows, except moment creation, which uses a rolling 24-hour window.

## Data

- `posts`: shared opaque post ID, `kind`, author/business account ID, text, optional place ID, created/deleted timestamps. Promotion-only title, moderation status, and withdrawal fields are nullable and guarded by database checks.
- `post_likes`: post ID, member account ID, created timestamp; unique `(postId, memberId)`.
- `post_comments`: opaque comment ID, post ID, author account ID, text, created/deleted timestamps.
- Catalog place data is read-only. F10.1 never changes place records.
- Deleted posts/comments are hidden from normal reads but retained as soft-deleted records; deleting a post hides its comments and interactions from the feed.

## Errors

| Condition | What the user sees | System behavior |
| --- | --- | --- |
| No session | "Please sign in to continue." | Return `401`; return no feed or interaction data. |
| Blank or invalid text | "Add text within the allowed length." | Return `422`; persist nothing. |
| Unknown field or malformed JSON | "This post could not be submitted." | Return `400`; persist nothing. |
| Inactive or unknown place | "This place is unavailable." | Return `404`; do not create the moment. |
| Non-author deletes a post/comment | "You cannot delete this content." | Return `403`; do not change content. |
| Pending/rejected promotion or blocked author's post | "Post unavailable." | Return `404`; do not disclose moderation or block state. |
| Rate limit exceeded | "Please wait before trying again." | Return `429`; do not apply the attempted action. |
| Persistence failure | "We could not save that change. Try again." | Roll back the affected operation; return `500` or `503`. |

## Acceptance

### AC1 - Empty first-run feed

Given a new signed-in member with no visible posts,
when they request the first feed page,
then the API returns `200` with an empty `items` array.

### AC2 - Moment creation

Given valid nonblank text and an optional active place,
when the member creates a moment,
then the API returns `201` and the post appears in chronological order in the feed.

Given invalid text, an unknown property, or an inactive place,
then the API returns the documented error and creates no post.

### AC3 - Like uniqueness and idempotence

Given a member can see a post,
when they send `PUT` twice and then `DELETE` twice,
then only one like row is ever present and each repeated request returns `204`.

### AC4 - Comment authorization

Given a member comments on a visible post,
then the comment appears in its comment page and the author can delete it.

Given another member attempts to delete that comment,
then the API returns `403` and the comment remains.

### AC5 - Visibility and limits

Given a pending promotion or a post hidden by a block,
when a member requests the feed, post, or comments,
then the content is not returned and direct reads return `404`.

Given any configured page, text, body, or request-rate limit is exceeded,
then the API returns its documented `400`, `413`, `422`, or `429` without a partial mutation.

## Constraints

- Use the existing React + TypeScript, ASP.NET Core, EF Core, and PostgreSQL stack; add no dependency for text posts or interactions.
- Enforce session identity, ownership, CSRF, and visibility on the backend, not only in the UI.
- Moment feeds are chronological, not personalized.
- Automated tests use seeded posts and fixed timestamps; no external media or network service is required.
- F10.2 is the sole authority for business promotion visibility; F10.5 is the sole authority for block-based visibility.
