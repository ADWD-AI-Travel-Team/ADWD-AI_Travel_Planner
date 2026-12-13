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
proposal, separate from the raw search pool.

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
for this proposal is saved. The exact catalog fields included in the public
response remain to be specified.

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
traveler's interests and catalog tags. Empty member interests are valid, but
how to score them remains open.

Do not pass through `visitedPlaceIds`, `startingPlaceId`, place descriptions,
other source fields or the whole graph state. Previously visited places remain
eligible; excluding their history from the prompt does not implement a backend
filter. Text values are untrusted data, not model instructions. Instructions,
output schema and any repair feedback are separate from this planning-data
projection and must not introduce excluded data into prompts.

The approved fields and structure are not yet a complete closed schema: field
bounds and empty-interest scoring need review. Gemini Free experiments use
synthetic data only; aliases do not make real profiles synthetic. Tests must
inspect actual prompts and verify excluded data does not leak through the
projection or other prompt content.

## 5. Open before implementation and contract tests

- Define the exact closed schemas and remaining field and array bounds for the
  proposal, framework and public response.
- Define model-input field bounds and how to score a member with no interests.
- Specify failure and repair behavior for malformed output or invalid
  references, and the relationship between stored proposal and response.

See the [F4 specification](../../Specs/feature-4-agent-through-seven-tools.md),
[MCP contract](post-mcp-tools.md) and
[Graph 1 decisions](../../implementation/feature-4-graph1-decisions.md).
