# F10.4 AI companion match scores

Status: draft · Owner: team · Feature of: AI Travel Planner

Implementation note (2026-12-23): `ICompanionMatchScorer` and the privacy-safe
`OpenAiCompanionMatchScorer` are implemented in this branch with a 20-second timeout,
empty-interest short-circuit to `0`, strict JSON output validation (exact index set,
integer `0–100`, no unknown properties), and explicit `503` on missing key, timeout,
or invalid model output. Operational logs omit prompt contents, interests, member IDs,
and credentials. See [the companions & match scores contract](../contract/feature-10/companions-and-match-scores.md).

## Goal

Use an AI service to score potential companion-interest fit for opted-in members while keeping personal identity server-side and ensuring a score never creates a connection.

## Scope

### In

- Backend-only AI scoring of candidates eligible under [F10.3](./feature-10-3-companion-discovery-opt-in.md).
- Integer match score from 0 to 100 for each candidate in the requested page.
- Strict input/output schemas and privacy limits.
- Explicit failure when the configured AI service is unavailable or returns invalid output.
- Display the score as advisory information only.

### Out

- Friend/follow/connection requests, messages, invitations, group membership, or automatic action based on a score.
- Sending names, account IDs, emails, contact details, exact locations, schedules, posts, blocks, reports, or promotions to the model.
- Generating explanations, personality judgments, safety guarantees, or claims that a match will be compatible.
- Replacing F4's seven travel-planning tools or using the companion model to access the database directly.

## Flow

1. F10.3 verifies that the requester and candidate accounts are active, opted in, and not blocked in either direction.
2. The backend loads each member's current F2 interest list and assigns temporary numeric candidate indices for this request.
3. The backend sends only interest arrays and the corresponding numeric positions to the configured AI service.
4. The backend validates that the response contains exactly one in-range integer score for every submitted candidate index, with no identity or extra fields.
5. The backend maps scores to eligible candidates and returns limited cards. It does not create, update, or persist a connection.
6. If either party opts out or becomes blocked before response, the backend filters them out; if the requester opts out, it returns no results.

## Contract

F10.4 defines the scoring portion of `GET /me/companions?cursor={cursor}&limit={limit}`. The session, opt-in, block, pagination, and candidate eligibility contract is defined in F10.3.

### Model input

The only model-visible data is:

```json
{
  "candidates": [
    {
      "candidateIndex": 0,
      "requesterInterests": ["coffee", "history"],
      "candidateInterests": ["history", "street-food"]
    }
  ]
}
```

`candidateIndex` is temporary and has no stable relationship to an account ID. The backend must not send account IDs, display names, email addresses, phone numbers, profile photos, location, ages, groups, budgets, trips, schedules, posts, blocks, reports, or promotional content. Interest values are the normalized values stored in F2; no free-text profile field is sent.

### Model output

The provider must return valid JSON matching exactly:

```json
{
  "scores": [
    {
      "candidateIndex": 0,
      "matchScore": 72
    }
  ]
}
```

Rules:

- `scores` contains exactly one entry per input candidate.
- Every `candidateIndex` is unique and corresponds to an input index.
- `matchScore` is an integer from 0 through 100 inclusive.
- Unknown properties, missing indices, duplicate indices, out-of-range values, non-integer values, or malformed JSON invalidate the complete response. Do not silently clamp, default, or partially accept results.
- Results are ordered by `matchScore` descending, then by opaque member ID ascending for deterministic ties.
- An empty interest list produces score `0` in backend code without a model call.

The backend maps each numeric index to the member ID only after validating the complete response. The model receives no account identity and returns no prose explanation.

### Response

The F10.3 candidate card includes:

```json
{
  "memberId": "member-opaque-id",
  "displayName": "Member",
  "interests": ["history"],
  "matchScore": 72
}
```

No separate connection state or action is returned.

### Errors and limits

- `200`: valid score response mapped to currently eligible limited cards.
- `400`: invalid page cursor or limit.
- `401`: no session.
- `409`: requester is not opted in.
- `429`: more than 10 discovery/scoring requests per member per minute.
- `503`: model unavailable, timeout, malformed output, or output failing the strict schema.
- Each request scores at most 20 candidates. The provider call has a 20-second timeout. A timeout returns `503` and no partial score page.
- Provider keys and raw provider errors never appear in the client response or logs.

## Data

- Scores are request results, not persistent connection or account data; no score history is stored.
- Candidate eligibility is read from the current F2 interests, F10.3 opt-in state, and F10.5 block state.
- No database record is created by a model response, card display, or score sort.
- Operational logs may record request ID, candidate count, elapsed time, success/failure category, and model version, but not prompt contents, interests, account IDs, or provider credentials.

## Errors

| Condition | What the user sees | System behavior |
| --- | --- | --- |
| No session | "Please sign in to continue." | Return `401`; do not call the model. |
| Requester is opted out | "Opt in before viewing companion suggestions." | Return `409`; do not call the model or return candidates. |
| No eligible candidates | Empty candidate list | Return `200`; do not call the model. |
| One or more candidates have no interests | Score those candidates `0` in backend code | Do not send an empty profile to the model; continue for eligible candidates with interests. |
| Provider unavailable or timed out | "Companion suggestions are temporarily unavailable." | Return `503`; return no partial results and do not cache success. |
| Invalid or incomplete provider output | Same temporary-unavailable message | Return `503`; do not clamp, fill, or partially map scores. |
| Candidate opts out or is blocked during scoring | Candidate is not shown | Recheck eligibility before response and discard that candidate's score. |
| Rate limit exceeded | "Please wait before trying again." | Return `429`; do not invoke the provider. |

## Acceptance

### AC1 - Identity-free model input

Using a fake model and two opted-in test members,
when discovery is requested,
then the captured model input contains only normalized interest arrays and request-local numeric indexes,
and contains no account ID, name, email, contact, location, group, schedule, post, block, report, or promotion data.

### AC2 - Complete strict scoring

Given a page of N eligible candidates with interests,
when a fake model returns one valid score for every index,
then the API returns exactly N scores in the range 0-100, sorted by descending score with deterministic tie order.

Given the model omits, duplicates, invents, or mis-types an index/score,
then the API returns `503` and no successful/partial page.

### AC3 - Empty interests and empty candidate set

Given a candidate with no interests,
then the backend returns score `0` for that candidate and does not include that candidate's empty list in the model prompt.

Given there are no eligible candidates,
then the API returns `200` with no items and makes no model call.

### AC4 - No automatic connection

Given any valid score, including 100,
when the response is returned,
then no connection, follow, message, invitation, or group membership record is created.

### AC5 - Recheck opt-in and block

Given a candidate opts out or becomes blocked while scoring is in progress,
then that candidate is absent from the final response.

Given the requester opts out before response,
then no candidate is returned and the API returns `409`.

### AC6 - Limits, timeout, and privacy-safe logs

Given more than 20 candidates are requested in one score call, an invalid page limit, a provider timeout, or a model response with extra identity fields,
then the backend rejects or bounds the call as specified and returns no fabricated result.

Given scoring succeeds or fails,
then operational logs contain no interest values, prompt text, member IDs, or credentials.

## Constraints

- Use the already configured backend model integration only; this spec does not assert that a live provider/model key is configured.
- Add no model dependency or external service solely for test coverage; tests use a deterministic fake.
- Model calls run only on the backend with keys held in secret configuration.
- Send only interest arrays and request-local indices. Do not send private profile, social, travel, identity, or moderation data.
- Scores are advisory and must never be treated as consent, a trust/safety verification, or a connection.
- Model failure is an explicit `503`; no fake successful score, stale result presented as current, or silent rule-based fallback.
