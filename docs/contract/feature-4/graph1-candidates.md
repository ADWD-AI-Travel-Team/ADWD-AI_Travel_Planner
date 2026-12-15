# Graph 1 candidate data - working contract

Status: **draft**. The field names and responsibilities below record the current
design; the complete closed schemas and the open validation questions must be
reviewed before contract tests are treated as definitive. No implementation is
claimed.

## 1. Model proposal

The model proposes candidate IDs, scores and a day framework. It does not
produce menu items, prices, user identities, run IDs or server status.

```json
{
  "candidates": [
    {
      "placeId": "p001",
      "scores": [
        {
          "travelerAlias": "traveler-1",
          "score": 8,
          "reason": "Matches the traveler's stated interest in history."
        }
      ]
    }
  ],
  "dayFramework": [
    {
      "date": "2026-12-20",
      "morning": ["p001"],
      "afternoon": [],
      "evening": []
    }
  ]
}
```

This is an abbreviated illustration, **not a valid complete proposal**: an
ordinary successful run requires 8-12 unique candidate IDs, each from the
current run's search pool, with one score for every run-scoped alias. Scores
are integers from 0 to 10 and reasons must be grounded in the supplied data.
The framework references only candidates and uses dates from the run.
`dayFramework` is the only representation of suggested dates and times of day;
do not add a per-candidate `suggestedTimeOfDay`.

The framework is a broad suggestion for review, not a schedule with exact
times. Code must independently validate schema and references; a structured
model response does not itself prove its reasons are true.

### Candidate count and diversity

The count is a range, not a fixed number: the model scores up to **20**
distinct places and returns at least 12 when the data has that many, and the
backend keeps the best **8-12** by score. Eight is the minimum Core accepts,
not a target the model is forced to hit. The minimum exists because a shortlist
below eight cannot support the user review step; the upper bound of 12 matches
the run tool-call budget and keeps the review list manageable. Sending every
eligible place is not the goal: the shortlist should stay small and
representative.

Ranking is top-down by score, and score always wins. Ties on the summed score
are broken in favour of content diversity:

- Tiers are emitted in descending score order, so a lower-scored place can
  never move ahead of a higher-scored one.
- Inside one equal-score tier, a place that repeats an already used
  `category` and `district` goes after one that does not. This means every
  distinct category is used before a second museum is accepted.
- Order inside a tier is stable by `placeId`, so the same input always gives
  the same shortlist.
- Diversity is a preference, not a hard filter: when the pool lacks distinct
  content, the shortlist is filled with repeats up to the limit.

The current behavior is a defect: `search_places` ordered eligible places by
`SourcePlaceId` and kept the first 50, and the dataset groups places by
category in ID order (for example `p001`-`p012` are all museums), so an
equal-scoring choice degenerated into "the first eight rows", all museums.

After ranking, the backend builds `dayFramework` deterministically: the chosen
places are spread over the trip dates, at most one place per day slot, starting
from the slot that matches the daily window start. A candidate may be absent
from the framework; the framework never references a place outside the final
shortlist.

This rule governs Graph 1 candidate selection only; it does not change
Graph 2's itinerary behavior.

The proposal is a closed object containing only `candidates` and `dayFramework`.
Each candidate contains only `placeId` and `scores`; each score contains only
`travelerAlias`, `score` and `reason`; each framework day contains only `date`,
`morning`, `afternoon` and `evening`. All listed properties are required.
IDs and aliases must match the run's source values; no additional length limit
is defined here.

### Scores and reasons

- Each `reason` is a string with 1-300 Unicode code points after trimming;
  reject missing, blank or overlong reasons instead of truncating them.
- Ask for a short, evidence-based sentence. Backend validation can check the
  field and length, but does not prove the semantic grounding of model text.
- If a member's frozen `interests` is empty, the model must assign that alias
  exactly `5` for every candidate and explain that no interests were provided.
  The backend checks the score is `5`. The reason is required and subject to
  the same structural checks, but its meaning cannot be fully verified by
  schema validation.
- `5` in this case is a neutral placeholder, not a measured preference. Show
  the accompanying reason so it is not presented as a personal assessment.
- Invalid output enters the existing bounded repair process; it must not be
  stored or presented as a valid proposal.

### Day framework rules

- Include each run date exactly once; dates outside the run are invalid.
- Each date has `morning`, `afternoon` and `evening` arrays. Use `[]` for an
  empty slot; at least one slot across the framework must contain a candidate.
- Every referenced `placeId` belongs to the proposal and occurs at most once
  across all days and slots.
- A proposal candidate may be absent from the framework. It remains available
  for the user to select or pin; omission is not removal from the shortlist.
- Slots are broad suggestions. They do not prove opening-hour compatibility or
  an achievable itinerary and must not be treated as exact scheduled times.

## 2. Stored proposal

After full schema and reference validation, Core stores the validated proposal
as a private JSONB object in `AgentRun.Candidates`. The `candidates` array
contains objects with `placeId` and `scores`; `dayFramework` is part of the
proposal, separate from the raw search pool. The stored JSON uses the same
structure as the validated model proposal.

The existing menu handler checks the candidate array, IDs and pool membership;
it does not validate the full proposal. A proposal writer must perform the full
validation before persistence. Only then may Core retrieve the shortlist menus.

## 3. User-facing response

The response combines validated proposal data with trusted catalog/menu data
and server-owned run metadata. This illustration is abbreviated in the same way
as the proposal above:

```json
{
  "runId": "11111111-1111-1111-1111-111111111111",
  "status": "awaiting_candidate_confirmation",
  "candidates": [
    {
      "placeId": "p001",
      "name": "City History Museum",
      "category": "museum",
      "district": "District 3",
      "address": "Example address",
      "indoorOutdoor": "indoor",
      "openingHours": {
        "mon": [], "tue": [], "wed": [], "thu": [], "fri": [], "sat": [],
        "sun": [{"opensAt": "09:00", "closesAt": "17:00"}]
      },
      "priceLevel": 2,
      "scores": [
        {
          "travelerAlias": "traveler-1",
          "score": 8,
          "reason": "Matches the traveler's stated interest in history."
        }
      ],
      "menuItems": [
        {
          "itemId": "p001-m1",
          "name": "General admission",
          "kind": "ticket",
          "priceVnd": 40000
        }
      ]
    }
  ],
  "dayFramework": [
    {
      "date": "2026-12-20",
      "morning": ["p001"],
      "afternoon": [],
      "evening": []
    }
  ],
  "warning": null
}
```

Menu items come from `get_menu`, not the model, and are not passed back into a
model prompt. The response is available only after the complete menu snapshot
for this proposal and its matching catalog snapshot are saved. For each
candidate in a `201` response, the server adds the following catalog fields:
`name`, `category`, `district`, `address`,
`indoorOutdoor`, `openingHours` and `priceLevel`. The first four are strings;
`indoorOutdoor` is `indoor` or `outdoor`; `openingHours` is the weekly
`mon`-`sun` object from the MCP contract; `priceLevel` is 1-4 or null.
These fields are not generated by the model. The response does not add
`ticketPriceVnd`; ticket items and their unit prices come from the menu snapshot.

For an ordinary `201`, the server output has the following required fields and
no additional fields in any object:

| Object | Required properties |
| --- | --- |
| Root | `runId`, `status`, `candidates`, `dayFramework`, `warning` |
| Candidate | `placeId`, `name`, `category`, `district`, `address`, `indoorOutdoor`, `openingHours`, `priceLevel`, `scores`, `menuItems` |
| Score | `travelerAlias`, `score`, `reason` |
| Framework day | `date`, `morning`, `afternoon`, `evening` |
| Menu item | `itemId`, `name`, `kind`, `priceVnd` |
| Opening hours | `mon`, `tue`, `wed`, `thu`, `fri`, `sat`, `sun` |
| Opening interval | `opensAt`, `closesAt` |

`status` is `awaiting_candidate_confirmation`; `warning` is null. `priceLevel`
is the only nullable candidate catalog field listed above. The score and
framework rules are unchanged; menu item types and weekly hours follow the
[MCP contract](post-mcp-tools.md). The server output is closed for this
version; clients should ignore unknown response fields for forward
compatibility.

Response list ordering:

- `candidates` preserves the model's proposed order. This does not guarantee
  ordering by average score or any fixed ranking algorithm.
- `scores` follows the frozen member snapshot's stable alias order.
- `dayFramework` is chronological. IDs within each slot preserve the model's
  order, which does not constitute a precise itinerary order.
- `menuItems` follows the source item-ID order specified by `get_menu`;
  opening-hour arrays preserve their trusted source order.
- Authorized later reads reproduce the same order as the initial result.
  The server may order the response without requiring the model to emit
  scores or dates in that order.

The catalog snapshot contains these seven fields for each candidate and is
bound to the same proposal as the complete menu snapshot. Persist both snapshots
and transition to ready atomically. They must reflect a consistent trusted
catalog view; a changed proposal or inconsistent catalog/menu data must not
produce a ready response. Recheck owner and frozen member set in the
transaction protecting the ready transition; a changed context cannot become
ready. The exact isolation, locking or versioning mechanism remains to be
designed and verified against the relevant writers. Core controls the trusted
menu and catalog source data; a worker completion request cannot provide
authoritative prices or snapshot values. During the single `get_menu` call,
Core durably stages both sets of data against the run, proposal and current
lease from a consistent view. A staging failure fails the tool call.

On completion, Core checks the lease and fencing token, owner/membership,
proposal and whether relevant catalog data has changed since staging. Commit
the staged snapshots and ready state atomically only if all checks pass. If
relevant catalog data changed, fail the run with
`409 candidate-catalog-changed`; do not call `get_menu` again. A new attempt
requires a new key. The versioning/locking design must detect relevant
insertions, deletions and edits and be verified with PostgreSQL race tests.
Staged data is private and is not exposed as a ready result.

The initial `201` and later authorized reads of the candidate result use these
same snapshots rather than re-enriching from live catalog data. Authorization
is checked on every read. Snapshot data is historical: current opening hours,
prices and eligibility can change and must still be checked where later
validation requires it.

Graph 1 GET responses expose candidate data only for ready or confirmed runs;
confirmed runs also return the saved selection and pins. Collecting and failed
runs do not expose incomplete candidate data. See the
[F4 GET contract](../../Specs/feature-4-agent-through-seven-tools.md#get-agentrunsrunid)
for the approved state-specific fields and Graph 1 response schema.

## 4. Graph 1 model input boundary

The user chose not to send `priceLevel`, opening hours or information derived
from opening hours to the Graph 1 model. These restrictions apply to prompts,
not the trusted `search_places` wire response or its filters. The model also
must not receive menu data, prices, budgets, internal identities or secrets.
Slots can consequently suggest a time when a place is closed; the framework is
not opening-hours validation or a feasible itinerary.

The approved planning-data projection has this shape:

```json
{
  "trip": {
    "dates": ["2026-12-20"],
    "dailyWindow": {"startTime": "09:00", "endTime": "21:00"}
  },
  "members": [
    {"travelerAlias": "traveler-1", "interests": ["history", "coffee"]}
  ],
  "places": [
    {
      "placeId": "p001",
      "name": "City History Museum",
      "category": "museum",
      "district": "District 3",
      "interests": ["history", "culture"],
      "indoorOutdoor": "indoor"
    }
  ]
}
```

This example is abbreviated: actual places come from the current search pool
of up to 50. Dates and the daily window come from the validated run; members,
aliases and interests come from its frozen profile snapshot; place fields come
from checked search results. The two `interests` arrays respectively describe a
traveler's interests and catalog tags. Empty member interests are valid and use
the neutral rule above. Feature 2 permits at most 20 member interests, each
1-64 Unicode characters after trimming; an empty array is valid.

The 50-place cap is a context and cost bound, not a relevance ranking, so the
pool must be representative rather than a prefix in source-ID order. When the
eligible set exceeds the cap, select the 50 places by interleaving groups in a
deterministic order (for example round-robin over `category`, then `district`,
then `indoorOutdoor`), so every represented category appears before any
category repeats. Filter arguments (`type`, `district`, `setting`,
`priceLevel`, `openAt`) remain available to narrow the search; the
no-argument call must not be biased toward one category. The worker currently
sends `{}` and therefore relies on this selection rule.

Do not pass through `visitedPlaceIds`, `startingPlaceId`, place descriptions,
other source fields or the whole graph state. Previously visited places remain
eligible; excluding their history from the prompt does not implement a backend
filter. Text values are untrusted data, not model instructions. Instructions,
output schema and any repair feedback are separate from this planning-data
projection and must not introduce excluded data into prompts.

The approved fields and structure are not yet a complete closed schema:
remaining field bounds need review. Gemini Free experiments use
synthetic data only; aliases do not make real profiles synthetic. Tests must
inspect actual prompts and verify excluded data does not leak through the
projection or other prompt content.

The validated input contains 1-7 trip dates, 1-8 members and up to 50 search
places. A completed search with fewer than eight eligible places fails before
the model call. Each member has 0-20 interests; each interest has 1-64 Unicode
code points after trimming, following Feature 2.

The serialized UTF-8 planning-data projection must be at most 262,144 bytes
(256 KiB). Measure the projection JSON itself after serialization, separately
from instructions, provider envelope and repair feedback. If it exceeds the
limit, do not truncate data or call the model: fail with
`503 model-input-too-large`. This byte limit does not guarantee compliance
with a provider's token, context-window or quota limits; verify those separately.

The provider timeout must not exceed the remaining active budget. Verify the
actual model, quota, API, adapter and token limits before selecting
`max_output_tokens`. Decide a separate provider-output byte limit only after
the remaining ID and field bounds are known; it must not reject an otherwise
valid maximum-size proposal. The projection input limit is neither a provider
output limit nor a token limit.

## 5. Invalid candidate output and repair

Validate the complete proposal schema, bounds and run references before saving
it. Invalid proposals must not be presented or used for `get_menu`. If budget
remains, request a model revision; at most two repair rounds are available
across the entire run, not two per phase or retry. Repair feedback contains
sanitized error types and locations and the allowed planning input, not the
untrusted raw output or excluded data.

If repairs are exhausted and the candidate proposal is still invalid, Graph 1
fails and `POST /agent/runs` returns `502` with error code
`candidate-repair-limit`. Do not return an invalid or fabricated candidate
result as success. If the 90-second active limit is reached before the run is
ready, return the explicit timeout described below.

Core-managed schema-version metadata is separate from the closed proposal
JSON. The UUID `proposalVersion` identifies a stored proposal revision and is
not the schema version.

Do not automatically retry provider or tool failures. A valid proposal may
already be stored when `get_menu` or snapshot persistence fails, but the run
must not be marked ready or returned as a successful candidate response. Run
failure recovery and remaining replay details are still to be defined.
These rules govern Graph 1 only and do not determine Graph 2 draft behavior.

### Candidate-stage errors

Before a candidate result is ready, `POST /agent/runs` returns an explicit
Problem Details error rather than a fabricated or partial success:

| Condition | HTTP status | Error code |
| --- | --- | --- |
| Completed search found fewer than eight eligible places | `422` | `insufficient-candidates` |
| Candidate proposal remains invalid after available repairs | `502` | `candidate-repair-limit` |
| Relevant catalog data changed between staging and ready commit | `409` | `candidate-catalog-changed` |
| Model provider unavailable or quota exhausted | `503` | `provider-unavailable` |
| UTF-8 planning-data projection exceeds 262,144 bytes | `503` | `model-input-too-large` |
| 90 seconds of active execution elapsed before readiness | `504` | `candidate-time-limit` |
| Another tool call is needed after the 12-call budget is exhausted | `503` | `candidate-tool-limit` |
| A claimed worker is interrupted before completion | `503` | `worker-interrupted` |

Using exactly 12 tool calls is not itself a failure if the run can finish
without another tool call. Do not execute call 13. Specific MCP tool errors
retain their own contract mappings rather than being collapsed into these
codes. The MCP endpoint's own call-limit error is distinct from the public
orchestrator's `candidate-tool-limit` response; the orchestrator must not
invoke call 13.

Graph 1 HTTP errors use `application/problem+json` with `type`, `title`,
`status`, `detail`, `instance` and a stable `code`, following the MCP Problem
Details convention. `status` matches the HTTP status; `detail` must not expose
model output, profiles, credentials or exception details. The authorized
`run-in-progress` error also includes `runId`. On a successful GET of a failed
run, the response instead has `error: {"code": "..."}` as run state; it is not
an HTTP Problem Details error. The public `type` follows
`https://ai-travel.example/problems/{code}`; `.example` is a placeholder
identifier. Remaining error codes are still to be specified.

## 6. Remaining work before dependent implementation and tests

- Define remaining field and array bounds and Graph 2 response schemas.
- Define remaining catalog-derived input field bounds, if needed, against the
  source data and provider requirements.
- Specify remaining error mappings and exact recovery transactions. Test the
  selected snapshot/versioning strategy against actual catalog and membership
  writers; see the [Graph 1 decisions](../../implementation/feature-4-graph1-decisions.md).
- Write contract tests for the already specified portions without assuming
  that unfinished internal wire and active-time details are final.

See the [F4 specification](../../Specs/feature-4-agent-through-seven-tools.md),
[MCP contract](post-mcp-tools.md) and
[Graph 1 decisions](../../implementation/feature-4-graph1-decisions.md).
