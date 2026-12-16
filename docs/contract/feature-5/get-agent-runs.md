# F5 API contract - `GET /agent/runs`

Lists the caller's own planning runs so the owner can find and reopen a
private draft or a saved plan. It is read-only and is the existing entry point
used by the "Recent planning runs" list on the AI planning page.

## Request

- Authentication: enabled account with a valid session (cookie
  `session_id`). `401` without one.
- Headers: `Accept: application/json` recommended.
- Query parameters and body: none. Any query parameter, body or chunked
  transfer returns `400 invalid-agent-request`.
- Response header: `Cache-Control: no-store`.

## Processing and response

Select runs where all of the following hold:

- the planning session's `owner_account_id` is the caller;
- the run exists (`planning_sessions.agent_run` is not null);
- the caller still has a current membership in the planning session's group.

Order by the run's `startedAt` descending and return at most the newest 100.
Other members of the group never see another owner's runs here; a never-saved
private draft is therefore visible only to its owner.

`200 application/json`:

```json
{
  "items": [
    {
      "runId": "357ff2c0-94da-4d04-b9bb-ade55937ee2f",
      "status": "candidates_confirmed",
      "startedAt": "2026-12-16T07:33:54+00:00",
      "failureCode": null,
      "groupName": "Saigon Weekend Crew",
      "dates": ["2026-12-16"]
    }
  ],
  "count": 1
}
```

- `items` is always present and may be empty; `count` equals its length.
- `status` is the stored run status: `collecting_candidates`,
  `awaiting_candidate_confirmation`, `candidates_confirmed` or `failed`.
- `failureCode` is the safe failure code for a `failed` run, otherwise `null`.
- `dates` is the planning session's frozen local date list.
- The response carries no candidate, menu, price or schedule content.

## Errors

Safe `application/problem+json` with `type`, `title`, `status`, `detail`,
`instance` and `code`.

| HTTP | Code | Condition |
| --- | --- | --- |
| `400` | `invalid-agent-request` | Query parameters, a body or chunked transfer. |
| `401` | `unauthenticated` | Missing/invalid/revoked/expired session, or a disabled account. |
| `500` | `internal` | Unexpected failure. |

## Lists and retries

The list is unpaginated apart from the 100-item cap and has no cursor. It is
read-only and safe to repeat; no idempotency key is used.

## Proposed extension for the review-page plan list

Not implemented yet. To let the top bar show which plans are drafts and which
are saved, extend each item with the schedule identity:

| Field | Type | Meaning |
| --- | --- | --- |
| `scheduleId` | UUID string or `null` | The run's schedule, `null` until the owner's first Save draft. |
| `revision` | integer or `null` | Current private revision. |
| `savedRevision` | integer or `null` | Last published revision; equal to `revision` when saved. |

A client then derives the state without extra calls:

- `scheduleId == null`: the run has no private revision yet.
- `savedRevision == null` (or `< revision`): a private draft.
- `savedRevision == revision`: saved for the group.

The values come from a left join of `schedules` on the planning session, the
same identity the review page already receives from
`GET /agent/runs/{runId}/itinerary-draft`. Opening a plan would still use
`GET /schedules/{scheduleId}/draft` for the private revision, or the saved
group view after Save.

## Bản tiếng Việt (tóm tắt)

`GET /agent/runs` trả danh sách run **của chính người gọi** (tối đa 100 run,
mới nhất trước): run thuộc planning session của họ và họ còn là thành viên của
nhóm đó. Không có query/body; thiếu session trả `401 unauthenticated`, query lạ
trả `400 invalid-agent-request`. Mỗi item có `runId`, `status`, `startedAt`,
`failureCode`, `groupName`, `dates`, không chứa nội dung candidate hay lịch.

**Đề xuất mở rộng (chưa cài đặt):** thêm `scheduleId`, `revision`,
`savedRevision` vào mỗi item để UI ở top bar phân biệt plan đang draft
(chưa có `savedRevision`) và đã save (`savedRevision == revision`), rồi mở lại
qua `/plan/{runId}/review`.
