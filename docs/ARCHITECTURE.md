# AI Travel Planner Architecture

Status: implementation baseline plus proposed feature architecture

## 1. Purpose

AI Travel Planner is a web application for discovering HCMC places, creating
group travel plans (including one-member groups for solo trips, with groups
reusable across plans),
reviewing private drafts, validating schedules, and sharing validated schedules
with the plan's group.

This document separates:

- **Implemented current state:** the PA#2 Places implementation.
- **Target state:** features defined in `docs/Specs/`.
- **Unresolved decisions:** specification points that must be reconciled before
  implementation.

The specifications under `docs/Specs/` are the functional source of truth. When
this document differs from a specification, the specification and team decision
process take precedence.

## 2. Architecture Goals

- Keep React presentation logic separate from server-side authorization and
  business rules.
- Keep Domain, Application, Infrastructure, and WebApi dependencies directed
  inward toward Domain.
- Use REST and JSON for browser/API communication.
- Derive account, group, membership, ownership, and budget context from the
  authenticated server session. Never trust those identities from the client.
- Validate all external input, tool arguments, model output, and Save requests.
- Compute and validate costs, opening hours, travel times, budgets, and weather
  checks through backend code or trusted tools.
- Keep private schedules private until backend validation and Save succeed.
- Make retries and duplicate requests safe.
- Keep model credentials and provider calls on the backend.
- Support unit, integration, contract, architecture, CLI, and evaluation tests.

## 3. System Context

```mermaid
flowchart LR
    Member["Signed-in member"]
    Browser["React + TypeScript frontend"]
    API["ASP.NET Core Web API"]
    DB["PostgreSQL"]
    Catalog["Verified place catalog"]
    TravelData["Menu, travel matrix, weather and holiday data"]
    Provider["External LLM provider"]
    Eval["Official travel evaluator / CI"]

    Member --> Browser
    Browser -->|REST JSON| API
    API --> DB
    API --> Catalog
    API --> TravelData
    API -->|Approved backend calls| Provider
    Eval -->|Fresh plans and logs| API
```

The browser is untrusted and never receives model credentials. PostgreSQL, EF
Core, and the model provider are proposed infrastructure dependencies; the Places
baseline currently uses an in-memory or fixture-backed catalog adapter.

## 4. Containers

```mermaid
flowchart TB
    subgraph Frontend["React frontend"]
        Pages["Pages and route components"]
        State["Client state and form state"]
        ApiClient["REST API client"]
    end

    subgraph Backend["ASP.NET Core backend"]
        Web["WebApi project"]
        Application["Application project"]
        Domain["Domain project"]
        Infrastructure["Infrastructure project"]

        Web --> Application
        Web --> Infrastructure
        Infrastructure --> Application
        Infrastructure --> Domain
        Application --> Domain
    end

    Pages --> State
    State --> ApiClient
    ApiClient -->|HTTPS JSON| Web
```

### React frontend

- React 19 and TypeScript.
- Vite for development and build.
- Owns UI state, navigation, validation of display/form completeness, retry
  presentation, and HTTP request construction.
- Must not be an authorization boundary.
- Must not calculate authoritative cost or schedule validity.
- Must not contain provider credentials or model-selection configuration.

### WebApi

- ASP.NET Core minimal API or controller endpoints.
- Translates HTTP to Application operations.
- Parses query strings and JSON.
- Establishes session, CSRF, Origin, ownership, and group authorization context.
- Maps domain/application outcomes to RFC 9457 Problem Details.
- Must not implement catalog filtering or schedule business rules.

### Application

- Coordinates use cases and transactions.
- Depends on Domain abstractions.
- Contains orchestration such as place listing, planning, private drafts, Save,
  and tool execution.
- Uses interfaces for catalog and infrastructure dependencies.

### Domain

- Contains entities, value objects, invariants, and domain-specific validation.
- Has no dependency on ASP.NET Core, EF Core, React, or external providers.
- The public Places implementation uses domain records and eligibility rules.

### Infrastructure

- Implements persistence and external adapters.
- Owns EF Core/PostgreSQL access once implemented.
- Must not expose infrastructure-specific types through Application contracts.

## 5. Project Dependencies

```text
WebApi
  -> Application
  -> Infrastructure

Infrastructure
  -> Application
  -> Domain

Application
  -> Domain

Domain
  -> (no project dependencies)
```

Architecture tests enforce the current project-reference boundary.


## 6. Security, Privacy, and Trust Boundaries

### Browser to API

The API owns:

- Authentication and session validation.
- CSRF and allowed-Origin enforcement on mutations.
- Authorization and resource ownership.
- Request schema validation.
- Group membership and active-group resolution.
- Price, budget, schedule, and catalog authority.

The browser must not supply account identity, group identity, prices, budgets,
cost totals, schedule ownership, or model-generated authority.

### Model to backend

The model must not receive:

- Account or group database IDs.
- Names, email addresses, session tokens, API keys, or credentials.
- Direct database access or arbitrary network/filesystem tools.

The model may receive the minimum current-run planning inputs and validated
tool outputs needed for a schedule, including weather, travel times,
server-resolved caps, and computed cost summaries. Members use run-scoped
aliases; direct identities, credentials, raw profiles, and unrelated account
data remain server-side. Tool arguments use closed schemas and are validated
before execution. Identity and group context are injected by server
orchestration.

### Private draft to saved schedule

Private drafts are owner-only and use `no-store` responses. A private draft does
not become shared merely by:

- Completing model generation.
- Reaching an execution limit.
- Passing an advisory preview.
- Updating a draft revision.

Only F6 Save commits the validated schedule and makes it group-visible.

Additional required controls:

- Server-side session ownership and resource-owner authorization.
- Group-membership checks before group operations.
- Sanitized logs with no credentials or direct account identifiers.
- Secret configuration only in backend environment/secret storage.
- HTTPS redirect and suitable production security headers.
- Input limits and mutation rate limits.
- No automatic migrations or destructive cleanup.

Before live deployment, record the selected model provider/model and approved
spending limits. Do not claim provider access or spending limits that are not
configured.

## 7. Planning Architecture

```mermaid
flowchart TD
    Start["Start planning request"]
    Context["Resolve session owner, group and budget"]
    Candidates["Collect and verify eligible places"]
    Model["LLM planning orchestration"]
    Tools["Seven backend tools"]
    Schema["Validate model output schema"]
    Draft["Create private schedule draft"]
    Review["Owner review and Update draft"]
    Save["F6 Save request"]
    Validator["Load trusted current data and validate"]
    Commit["Atomically publish saved schedule"]

    Start --> Context
    Context --> Candidates
    Candidates --> Model
    Model <--> Tools
    Tools --> Schema
    Schema --> Draft
    Draft --> Review
    Review --> Save
    Save --> Validator
    Validator -->|Valid| Commit
    Validator -->|Invalid| Review
```

The seven tool concepts are:

1. `get_profile`
2. `search_places`
3. `get_menu`
4. `get_travel_time`
5. `get_weather`
6. `compute_cost`
7. `validate_plan`

Tool outputs and model outputs require strict validation. `compute_cost` is the
only monetary calculation source. `validate_plan` is advisory to preview and
does not replace F6 Save-time validation.

## 8. Agent Run State

A planning run should track:

- Opaque run ID.
- Internal owner reference.
- Server-resolved group/budget context.
- Creation mode: agent or manual.
- Start and active execution times.
- Tool-call count.
- Repair-round count.
- Candidate proposal.
- Private draft revision, if created.
- Warning and failure codes.

Generation counters are monotonic and cannot be reset by an HTTP retry.
Duplicate or concurrent generation must not create a second draft for the same
run.

The exact candidate-confirmation interaction remains an unresolved
cross-specification decision. F4 and F5 describe a confirmation gate, while F7
describes manual drafts without an agent confirmation prerequisite. The
architecture should not assume one behavior until that gate is reconciled.

## 9. Private Draft and Save Flow

```mermaid
sequenceDiagram
    participant Owner
    participant API
    participant DraftStore
    participant Validator as F6 validator
    participant ScheduleStore

    Owner->>API: Update private draft
    API->>API: Authenticate and authorize owner
    API->>DraftStore: Compare revision and persist atomically
    DraftStore-->>API: Current revision and content
    API-->>Owner: Draft

    Owner->>API: Save schedule
    API->>API: Verify latest revision and lifecycle
    API->>Validator: Validate with trusted current data
    Validator-->>API: Valid or violations
    alt Valid
        API->>ScheduleStore: Commit and publish atomically
        ScheduleStore-->>API: Saved identity/revision
        API-->>Owner: 201 or 200 on exact retry
    else Invalid
        API-->>Owner: 422 violations, draft remains private
    end
```

Required design properties:

- `expectedRevision` prevents stale writes.
- Update draft is private and never publishes.
- Save uses the latest persisted draft revision and exact content.
- First Save creates one shared schedule.
- Exact retries return the existing saved schedule.
- Changed Save revisions are validated again.
- Invalid Save leaves the private draft editable.

Manual schedules need a `creationMode` discriminator and must not require
fabricated agent run IDs or candidate-confirmation fields.

## 10. Persistence Design

PostgreSQL and EF Core are the intended data layer. The first implementation
should use transactional boundaries at Application use cases.

Candidate persistent entities include:

| Entity | Purpose |
| --- | --- |
| Account | Authentication and account ownership |
| Profile | Interests and personal profile data |
| PlaceCatalogEntry | Verified/public/place eligibility data |
| Group | Group identity and settings |
| GroupMembership | Account membership and role/state |
| WantToVisitPlace | Per-account want-to-go place |
| VisitedPlace | Per-account visited place |
| AgentRun | Planning run identity and execution state |
| AgentRunCandidate | Candidate proposal and generated evidence |
| PrivateDraft | Owner-only schedule draft and revision |
| Schedule | Validated shared or personal schedule |
| ScheduleRevision | Saved or working revision |
| AgentToolCall | Sanitized tool call/history record |
| ProblemReport | Member-reported issue |

Indexes and constraints should enforce:

- Unique account/place visited or want-to-go records.
- Unique active run-to-private-draft association.
- Unique successful saved retry identity.
- Revision-based optimistic concurrency.
- Group membership authorization.
- Atomic Save publication and duplicate-Save protection.

No migration should run automatically during implementation. Migrations require
human approval.

## 11. API and Error Architecture

- REST resources with JSON.
- `application/json` for successful responses.
- `application/problem+json` for errors.
- Stable URN problem types.
- No success-shaped fallback for unavailable tools or provider failures.
- No secret, account, email, or private-draft leakage in errors.
- Mutation routes enforce authentication, CSRF, and Origin rules.
- `Cache-Control: no-store` for private draft responses.

The API should centralize error mapping rather than duplicating ad hoc JSON
responses across endpoints.

## 12. CI and Quality Gates

GitHub Actions defines four repository quality checks:

- `check-lint.sh`
- `check-format.sh`
- `check-types.sh`
- `check-tests.sh`

F11 adds a separate evaluation gate after the official request/output and
evaluator format are verified. Branch protection and required statuses are human
configuration decisions, not claims established by workflow YAML alone.

## 13. Deployment View

The proposed production deployment is:

```mermaid
flowchart LR
    CDN["Static React hosting"]
    API["ASP.NET Core API"]
    DB["PostgreSQL"]
    Secrets["Backend secret store"]
    Provider["LLM provider"]

    CDN -->|HTTPS REST| API
    API --> DB
    API --> Secrets
    API -->|Backend-only| Provider
```

React assets may be served by a static host or a reverse proxy. The API and
PostgreSQL must not expose model credentials. Environment-specific configuration
must control catalog fixtures, provider settings, database access, and weather
sources.
