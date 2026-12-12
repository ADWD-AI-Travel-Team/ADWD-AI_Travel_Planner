# Feature 4 MCP tool contract — `get_profile`

Status: normative for implementation · Owner: team · Feature of: AI Travel Planner

This file defines exactly one tool, invoked as the `toolName` of
`POST /mcp/tools`. The request envelope, transport authentication, run
authorization, call accounting, and shared problem-details rules live in
[`post-mcp-tools.md`](post-mcp-tools.md) and are not repeated here.

**Scope:** this file is normative for `get_profile` and supersedes the
`get_profile` subsection of section 3 in `post-mcp-tools.md`. The remaining six
tools keep that document as their contract.

Related: `search_places`
([`post-mcp-tools-search-places.md`](post-mcp-tools-search-places.md)) and
`get_menu` ([`post-mcp-tools-get-menu.md`](post-mcp-tools-get-menu.md)) are the
other two Graph 1 data tools.

## 1. Purpose

Return the member profiles bound to the planning run so the agent can score
candidate places per member. The member set is frozen when the planning session
is created, so every call inside one run returns the same data.

This is the first Graph 1 data call. It supplies interests and visited places
only; it never supplies identity, budgets, or prices.

## 2. Arguments

```json
{ "member": "group" }
```

| Property | JSON type | Required | Rule |
| --- | --- | --- | --- |
| `member` | string | yes | Either the exact literal `"group"` or one run-scoped traveler alias such as `traveler-1`. |

- `"group"` returns every member of the run's frozen member set in stable alias
  order. This is the normal Graph 1 call: one call covers the whole group.
- An exact traveler alias returns exactly that member and no others.
- The argument object is closed. `accountId`, `userId`, `groupId`, `memberId`,
  `email`, `name`, and every other property are rejected with
  `400 invalid-tool-request`. The model cannot choose an account, a user, or a
  group.
- `member` is always sent. The orchestrator never omits it, because the tool-call
  log structure requires this argument on every `get_profile` line.

## 3. Result

```json
{
  "members": [
    {
      "travelerAlias": "traveler-1",
      "interests": ["coffee", "history"],
      "visitedPlaceIds": ["p001"]
    }
  ]
}
```

| Property | JSON type | Rule |
| --- | --- | --- |
| `members` | array | Nonempty for a valid run. One entry per selected member. |
| `members[].travelerAlias` | string | Run-scoped alias, stable for the whole run. |
| `members[].interests` | string array | Saved ordered interests. An empty array is valid. |
| `members[].visitedPlaceIds` | string array | Public place IDs the member has checked in to. An empty array is valid. Order has no meaning and duplicates are removed. |

Never returned: real names, display names, email addresses, account IDs, member
IDs, group IDs, avatars, or any other account property.

`interests` are saved profile tags, not scores. `visitedPlaceIds` is a hint for
scoring and variety; it never removes a place from planning eligibility.

## 4. Source of the data

- The response is read from `planning_members.profile_snapshot`, the snapshot
  written when the planning session was created.
- Live account profiles are not read per call. A profile edit made after the run
  starts does not change an in-flight run, so the candidate scoring stays
  reproducible.
- `visitedPlaceIds` is derived at snapshot time from each member's check-ins and
  is a set, not an ordered history.
- Alias order is the session's stable alias order and is identical on every call.

## 5. Errors

Shared envelope and transport failures behave as defined in
[`post-mcp-tools.md`](post-mcp-tools.md). Tool-specific conditions:

| Status | Code | Condition |
| ---: | --- | --- |
| `400` | `invalid-tool-request` | `member` is absent or not a string, or the argument object contains an unknown property. |
| `401` | `unauthenticated` | Missing, malformed, or mismatched `X-MCP-Secret-Key`, or no trusted orchestration context. |
| `404` | `run-not-found` | The run is absent or not owned by the authenticated caller. Do not disclose which. |
| `409` | `planning-context-changed` | The run's bound membership is no longer valid. |
| `422` | `tool-data-not-found` | `member` names an alias that is not in this run's frozen member set. |
| `429` | `tool-call-limit-reached` | This attempt would exceed the run's 12-call limit. |
| `503` | `tool-data-unavailable` | The frozen profile snapshot cannot be read. |
| `500` | `internal-error` | Unexpected failure. Return only the safe generic detail. |

An unknown alias is a `422`, not a silent fallback to the whole group: returning
other members' interests in answer to a wrong alias would leak data the caller
did not ask for.

## 6. Lists and ordering

`members` follows the run's stable alias order. `interests` preserves saved
order. `visitedPlaceIds` is unordered and deduplicated. There is no pagination
and no cursor.

## 7. Accounting and logging

- Every attempted invocation consumes one call from the run's 12-call budget,
  including this tool. One `get_profile` call is enough for a whole-group run.
- A normal Graph 1 log line is
  `{"requestId": "r05", "seq": 1, "tool": "get_profile", "args": {"member": "group"}}`.
- Log the arguments exactly as the model sent them, before any server-side
  correction, and never log a resolved account or group identifier.
- `toolCalls` in the run result must equal the number of log lines for the run.

## 8. Retries

The endpoint is a `POST` and each invocation is recorded and counted. Clients
must not retry automatically: a repeated request is a new attempt and consumes
another call. A repeated `get_profile` returns the same snapshot, so a retry is
never necessary to obtain fresher data.

## 9. Versions

Initial version. Additive response properties are compatible because clients
ignore unknown response properties. Renaming or removing `member`, changing its
requiredness, returning personal identifiers, or changing alias stability
requires a separately reviewed new version.

## 10. Decisions and amendments

### 2026-12-12 — `member` is a required argument

The previous draft took `{}` and returned every member. The evaluation tool log
requires `get_profile` to carry a `member` string and to carry no other
argument, and a line missing a required argument counts against the tool-call
structure target. `member` was therefore made required.

The value `"group"` keeps the one-call behavior: a three-member group costs one
call instead of three, which matters because the 12-call budget is shared with
`search_places`, `get_menu`, and all of Graph 2.

### 2026-12-12 — Argument vocabulary follows the evaluation

Argument names now follow the structure the evaluation checks rather than the
catalog vocabulary used by the F1 HTTP API. Results keep catalog vocabulary
(`travelerAlias`, `interests`, `visitedPlaceIds`) because the evaluation never
inspects results and F1 already fixes those names.

### 2026-12-12 — Profiles come from the session snapshot

Reading live profiles on each call would let a mid-run profile edit change
scores between the candidate step and a repair round. Reading
`planning_members.profile_snapshot` makes the run reproducible and matches the
"persist the resolved member set at planning-session creation" rule in the F4
specification.

### 2026-12-12 — Unknown alias returns `422`

An explicit `422 tool-data-not-found` was chosen over falling back to the whole
group so a model mistake cannot cause one member's interests to be presented as
another's.
