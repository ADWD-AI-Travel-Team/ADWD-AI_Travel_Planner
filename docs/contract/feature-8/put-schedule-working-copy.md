# Contract Feature 8 - `PUT /schedules/{scheduleId}/working-copy`

> Shared conventions: [`README.md`](README.md).

Status: proposal for team review; not implemented yet.

Atomically replace the whole working copy at an expected revision. Stale writes
are rejected with `409` and never implicitly merged (AC4). A durable retry
receipt makes a lost response safe to retry with the same `mutationId` (AC7).

## Request

- Authentication + CSRF required (`X-CSRF-TOKEN`, allowed `Origin`).
- `Idempotency-Key` header: canonical UUID; missing or malformed gives
  `400 invalid-idempotency-key`.
- Content type: `application/json`; no query; body at most 262144 bytes (413).

```json
{
  "expectedRevision": 4,
  "days": [
    {
      "date": "2026-12-21",
      "stops": [
        {
          "placeId": "p001",
          "startTime": "09:00",
          "endTime": "10:00",
          "items": [
            { "itemId": "p001-m1", "travelerAlias": "traveler-1", "quantity": 1 },
            { "itemId": "p001-m1", "travelerAlias": "traveler-2", "quantity": 2 }
          ]
        }
      ]
    }
  ],
  "removedPinnedPlaceIds": [],
  "pinRemovalAcknowledged": false
}
```

Structural rules (complete F6 shape, enforced before any write):

- `expectedRevision >= 1`; 1–7 bound dates; 1–12 stops per day; every stop has
  at least one item; times are valid `HH:mm` on the same date with start before
  end; every `quantity` is an integer 1–99; every `travelerAlias` belongs to the
  planning context; no unknown/forged price, cost, budget or identity fields.
- Violations return `400 invalid-working-copy-request` (malformed structure) or
  `422 schedule-too-large` (structural limits, times, quantities, unknown
  allocation). No state changes.
- `removedPinnedPlaceIds` may list original pins to remove. If the removal is
  not already covered by recorded owner acknowledgment, the caller must be the
  schedule owner and set `pinRemovalAcknowledged: true`; otherwise
  `403 pin-removal-not-acknowledged`. Original pin evidence stays immutable.

## Processing

1. Validate session, CSRF, content type, `Idempotency-Key` and request shape.
2. Resolve the schedule and bound group; return `404` for missing, never-saved
   or individual schedules. Verify current group membership; otherwise `403`
   with no content. Recheck authorization through commit.
3. Compute the canonical fingerprint of `(expectedRevision, days,
   removedPinnedPlaceIds, pinRemovalAcknowledged)` preserving array order.
   If a receipt exists for `(scheduleId, authenticatedAccountId, mutationId)`:
   - identical fingerprint → return the original `200` result without writing,
     even if later revisions now exist. The client must refresh the current
     working copy and must not treat the old receipt revision as latest (AC12).
   - different fingerprint → `409 idempotency-key-reused`, no content (AC12).
4. Enforce the attempt limit (60 update attempts per member and schedule per
   minute → `429 update-rate-limit-exceeded`).
5. In one transaction guarded by the expected revision, compare
   `expectedRevision` with `currentRevision`:
   - mismatch → `409 working-copy-conflict` with `currentRevision`,
     `savedRevision` and the latest authorized working snapshot; write nothing.
   - match → store the full submitted copy as `expectedRevision + 1`, record
     the receipt and return `200`.
6. A pre-commit persistence failure returns `503 persistence-unavailable` and
   rolls back content, revision and receipt together (AC8).

## Response

- `200 application/json` on first apply and on an identical receipt retry:

```json
{
  "scheduleId": "0b1c2d3e-4f50-6172-8394-a5b6c7d8e9f0",
  "revision": 5,
  "savedRevision": 4,
  "hasUnsavedChanges": true,
  "days": [ "..." ],
  "removedPinnedPlaceIds": [],
  "pinRemovalAcknowledged": false,
  "retryReplay": false
}
```

`retryReplay` is `true` only on an exact receipt replay; the returned
`revision` is the revision originally applied by that `mutationId`, not
necessarily the current revision.

- `409 application/problem+json` on a stale `expectedRevision`:
  `code: "working-copy-conflict"`, `currentRevision: 5`, `savedRevision: 4`,
  and the latest authorized working snapshot (`days`,
  `removedPinnedPlaceIds`, `pinRemovalAcknowledged`, `updatedAt`) so the editor
  can display a warning, preserve the rejected local edits and let the member
  explicitly reapply them (AC5). A changed `revision` after first Save never
  resets to 1 or to `savedRevision` (AC11).

## Errors

| `code` | Status | Condition |
| --- | --- | --- |
| `invalid-working-copy-request` | 400 | Bad JSON/schema, duplicate/unknown property, query present, wrong content type |
| `invalid-idempotency-key` | 400 | Missing/malformed `Idempotency-Key` |
| `unauthenticated` | 401 | No valid session |
| `security-validation-failed` | 403 | Wrong CSRF/origin |
| `group-membership-required` | 403 | Not a current member of the bound group |
| `pin-removal-not-acknowledged` | 403 | Unacknowledged pin removal by a nonowner |
| `schedule-not-found` | 404 | Missing, never-saved private draft, or individual schedule |
| `working-copy-conflict` | 409 | Stale `expectedRevision`; includes latest authorized working snapshot |
| `idempotency-key-reused` | 409 | Same `mutationId` with a different fingerprint |
| `schedule-too-large` | 422 | 7-day/12-stop/1-item/time/quantity/allocation limits exceeded |
| `update-rate-limit-exceeded` | 429 | More than 60 attempts per member and schedule in one minute |
| `persistence-unavailable` | 503 | Storage failure before commit; content/revision/receipt unchanged |
| `internal-error` | 500 | Safe unexpected failure (`An unexpected error occurred.`) |

Body over 256 KiB returns `413` without guaranteed Problem Details.

## Related acceptance criteria

- AC4: two different edits at revision `n` yield one `200` (`n+1`) and one `409`.
- AC5: conflict returns the latest working copy and no database change.
- AC7, AC12, AC13: exact retries return the recorded result; changed reuse conflicts; concurrent identical retries create one receipt.
- AC8, AC10, AC11, AC16: atomicity, 256 KiB/7-day/12-stop/60-per-minute limits, monotonic revisions.
