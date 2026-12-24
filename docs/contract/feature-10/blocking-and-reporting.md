# F10.5 blocking and reporting contract

Status: implemented in this branch. See [feature spec](../../Specs/feature-10-5-blocking-and-reporting.md).

## Endpoints

| Method | Path | Purpose | Auth |
| --- | --- | --- | --- |
| `GET` | `/me/blocks` | List members currently blocked by the caller. | Member session |
| `PUT` | `/me/blocks/{memberId}` | Idempotently block a member (`204`). | Member session + CSRF + Origin |
| `DELETE` | `/me/blocks/{memberId}` | Idempotently unblock a member (`204`). | Member session + CSRF + Origin |
| `POST` | `/me/reports` | Submit a confidential report (`202` open, `409` duplicate open). | Member session + CSRF + Origin |
| `GET` | `/me/reports/{reportId}` | Read caller's own report status (no internal notes). | Member session |
| `GET` | `/admin/reports?status=open&limit=50` | Administrator report queue. | `administrator` role |
| `PUT` | `/admin/reports/{reportId}/resolution` | Record immutable resolution (`no-action`, `remove-content`, `suspend-account`). | `administrator` role + CSRF + Admin/Frontend Origin |

All responses set `Cache-Control: no-store`.

## Mutual-block visibility

A block row `(A, B)` hides **both** directions across:
- `GET /feed` (moments authored by A or B; approved business `promotion` posts remain visible)
- `GET`/`POST`/`DELETE` comments on blocked members' posts and comments
- `GET /me/companions`, `POST /me/companions/{id}/interest`, `GET /me/companions/matches`, and `POST /me/companions/{id}/group-invitations`

## Limits & Validation

- Block mutations: max 30 per member per rolling hour (`429`); self-block rejected (`400`).
- Reports: `targetType` ∈ `{member, post, comment}`; `reason` ∈ `{harassment, spam, impersonation, inappropriate-content, safety-concern, other}`; `details` optional ≤ 500 chars; max 10 reports per member per rolling 24 hours (`429`); body ≤ 8 KiB (`413`).
- Partial unique constraint prevents duplicate open reports for the same `(reporter_id, target_type, target_id)` (`409` with existing `reportId`).
- Admin resolution requires `internalNote` (1–500 chars). Conflicting second resolution returns `409`.

## Storage

Tables created by migration `AddCompanionsSafetyAndMatches`:
- `member_blocks`
- `member_reports`
- `report_resolutions`
