# F10.3 & F10.4 companion discovery and AI match scores contract

Status: implemented in this branch. See [F10.3](../../Specs/feature-10-3-companion-discovery-opt-in.md) and [F10.4](../../Specs/feature-10-4-ai-companion-match-scores.md).

## Endpoints

| Method | Path | Purpose | Auth |
| --- | --- | --- | --- |
| `GET` | `/me/companion-discovery` | Read caller's opt-in preference (`{ optedIn }`). | Member session |
| `PUT` | `/me/companion-discovery` | Set caller's opt-in preference (`{ optedIn: bool }`). | Member session + CSRF + Origin |
| `GET` | `/me/companions?limit=20` | Discover opted-in, non-blocked companions with AI match scores. | Member session (must be opted in) |

All responses set `Cache-Control: no-store`.

## Rules

- Default preference is `false` (missing row = `false`).
- `GET /me/companions` returns **`409`** if caller is not opted in.
- Limit range is `1–20` (default `20`). Rate limit: max **10 discovery requests per member per rolling minute** (`429`).
- Card fields: `memberId`, `displayName`, `interests`, `matchScore` (`0–100`), plus `interestStatus` (`"none"` | `"pending"` | `"matched"`) for F10.6 UX without leaking private contact data.
- **Model boundary:** only `{ candidates: [{ candidateIndex, requesterInterests, candidateInterests }] }` is sent to the AI model. Empty interest lists receive `0` locally without calling the model.
- Strict output schema validation: `{ scores: [{ candidateIndex, matchScore }] }` with exact unique indices, integer `0–100`, no unknown properties. Missing API key, timeout (20s), or invalid output returns **`503`**.
- Opt-in and mutual block state are rechecked immediately before returning the response.

## Storage

- `companion_discovery_settings` (`account_id PK`, `opted_in`, `updated_at`)
- Match scores are never persisted.
