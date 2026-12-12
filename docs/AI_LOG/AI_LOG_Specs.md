# AI-LOG — Feature specifications

## 2026-12-12 — Persist planning-session budgets for MCP validation

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Part of the work:** Feature 4 trusted planning context for `compute_cost` and `validate_plan`.
- **Task given:** Add `planning_sessions` and `planning_members` so total budget and each member's cap come from the planning context; the user clarified not to add `schedules` yet.
- **What the assistant produced:** Added EF entities, configurations, context sets, and a migration source. `AgentRun` now binds to a planning session. Cost and V4 validation read the session total and member caps from those records, while membership changes remain a planning-context conflict.
- **Changed:** Updated the database schema documentation with `total_budget_vnd` and `cap_vnd`. No `schedules` table was created.
- **Validation:** Type, format, architecture, and contract checks passed. The migration was generated but not applied to a database.
- **Evidence:** `src/Domain/Entities/PlanningSession.cs`, `src/Domain/Entities/PlanningMember.cs`, `src/Infrastructure/Persistence/Configurations/PlanningSessionConfiguration.cs`, `src/Infrastructure/Persistence/Configurations/PlanningMemberConfiguration.cs`, `src/Infrastructure/Mcp/McpToolService.cs`, `src/Infrastructure/Persistence/Migrations/20261212082918_AddPlanningBudgetContext.cs`, `docs/database/schema.md`, and `tests/AITravelPlanner.ContractTests/Feature4PlanningContextPersistenceTests.cs`.
- **Led to rules-file line:** none.

## 2026-12-12 — Return totals only from `compute_cost`

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Part of the work:** Feature 4 MCP cost response contract.
- **Task given:** Remove `groupOverBudget`, `memberOverBudget`, and `lowestGroupCapExceeded` from `post-mcp-tools`, related specifications, and the implementation.
- **What the assistant produced:** Reduced the public cost result to group and per-member totals. Updated the MCP contract and F4 tool table; added an HTTP contract test asserting that the removed fields are absent. Budget-limit violations remain part of `validate_plan` V4.
- **Validation:** The contract test project passed 172/172 tests, including the response-shape assertion; the repository format check passed.
- **Evidence:** `src/Application/Mcp/McpContracts.cs`, `src/Infrastructure/Mcp/McpToolService.cs`, `docs/contract/feature-4/post-mcp-tools.md`, `docs/Specs/feature-4-agent-through-seven-tools.md`, and `tests/AITravelPlanner.ContractTests/McpToolsHttpContractTests.cs`.
- **Led to rules-file line:** none.

## 2026-12-12 — Keep cost calculation separate from budget validation

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Part of the work:** Separate monetary calculation from V4 budget checks.
- **Task given:** Remove over-budget boolean fields from `CostCalculation`; let its dependent validation perform the exceeded-budget checks.
- **What the assistant produced:** Changed `CalculateCostAsync` to calculate totals without evaluating budget limits. `ValidateCostAsync` now checks the planning-session total and member caps and adds V4 violations. An over-budget schedule can still receive a cost result; `validate_plan` reports the violations.
- **Validation:** The contract test project passed 172/172 tests, and the repository format check passed.
- **Evidence:** `src/Infrastructure/Mcp/McpToolService.cs` and `src/Application/Mcp/McpContracts.cs`.
- **Led to rules-file line:** none.

## 2026-12-12 — Name the outdoor rain-risk threshold

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Part of the work:** Make the outdoor rain-risk boundary explicit in V5 validation.
- **Task given:** Add a constant for the `rain[hour] > 60` threshold.
- **What the assistant produced:** Added `OutdoorRainRiskThresholdPercent` and used it both in the V5 comparison and its message.
- **Validation:** The Web API build passed with 0 warnings/errors, and the repository format check passed.
- **Evidence:** `src/Infrastructure/Mcp/McpToolService.cs`.
- **Led to rules-file line:** none.

## 2026-12-12 — Hide attempt registration from the concrete MCP service API

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Part of the work:** Keep tool-call accounting separate from the concrete MCP tool class's public surface.
- **Task given:** Make `RegisterAttemptAsync` not public on `McpToolService`.
- **What the assistant produced:** Changed it to an explicit `IMcpToolService` implementation. The controller still invokes it through the interface; no separate HTTP endpoint was added.
- **Validation:** The contract test project passed 171/171 tests at the time of this change.
- **Evidence:** `src/Infrastructure/Mcp/McpToolService.cs`, `src/Application/Mcp/IMcpToolService.cs`, and `src/WebApi/Controllers/McpToolsController.cs`.
- **Led to rules-file line:** none.

## 2026-12-12 — Explain MCP cost, travel, weather, and validation flows

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Part of the work:** Code walkthroughs for Feature 4 MCP service behavior and wire formats.
- **Task given:** Explain selected methods, loops, helper arguments, and JSON response shapes, including travel-time matrix lookup, weather days, cost totals, V1–V5 validation, and available travel gaps.
- **What the assistant produced:** Described how schedules and aliases are traversed, how trusted catalog and matrix data are checked, how string dates/times become `DateTimeOffset`, and how validation violations are returned. Clarified that matrix `duration` is required travel time while `available` is the schedule gap, both in minutes.
- **Changed:** No code or contract changes were made for the explanation-only requests.
- **Evidence:** `src/Infrastructure/Mcp/McpToolService.cs`, `src/Application/Mcp/McpContracts.cs`, and `src/Domain/Places/PlaceCatalogRecord.cs`.
- **Led to rules-file line:** none.

## 2026-12-12 — Align MCP with Result and ApiController patterns

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Part of the work:** Adapt Feature 4 MCP service results and HTTP failure handling to the repository's configured patterns.
- **Task given:** Use the configured Result Pattern in `IMcpToolService` and make `McpToolsController` use the project's `ApiController`.
- **What the assistant produced:** Changed all `IMcpToolService` operations to return `Domain.Shared.Result`/`Result<T>`, kept implementation-specific tool errors internal, and routed service failures through `ApiController.HandleFailure` with MCP HTTP status mapping. `McpToolsController` now derives from the shared controller base; `ApiController.HandleFailure` accepts a status override while preserving its prior default behavior.
- **Validation:** Focused `McpToolsHttpContractTests` passed 9/9, including Result-failure status and `application/problem+json` response handling. The full solution suite passed 174/174, and `scripts/check-format.sh` passed using Git Bash.
- **Evidence:** `src/Application/Mcp/IMcpToolService.cs`, `src/Infrastructure/Mcp/McpToolService.cs`, `src/WebApi/Abstractions/ApiController.cs`, `src/WebApi/Controllers/McpToolsController.cs`, and `tests/AITravelPlanner.ContractTests/McpToolsHttpContractTests.cs`.
- **Led to rules-file line:** none.

## 2026-12-12 — Implement four Feature 4 MCP tools

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Part of the work:** Core MCP support for `get_travel_time`, `get_weather`, `compute_cost`, and `validate_plan`; the user reserved `get_profile`, `search_places`, and `get_menu` for another contributor.
- **Task given:** Continue implementing the four remaining MCP tools according to the Feature 4 contract.
- **What the assistant produced:** Added the `POST /mcp/tools` endpoint with constant-time `X-MCP-Secret-Key` verification, strict JSON envelope/tool schemas, explicit 501 responses for the three reserved tools, matrix-backed batched durations, the supplied frozen 9-day hourly rain fixture, backend item-price/member/group budget calculations, V1–V5 checks, and persistent run records plus a migration source. Invalid arguments and unsupported tools count as attempts; the 12-call counter uses an atomic database update.
- **Validation:** `dotnet build --no-restore` passed with 0 warnings/errors. The focused `McpToolsHttpContractTests` passed 8/8, and the full solution test suite passed 173/173. `scripts/check-format.sh` passed using Git Bash. EF metadata discovery listed `20261212000000_AddAgentRuns` without connecting to a database. The weather fixture was checked for 9 dates with exactly 24 probabilities each in [0,100], and its build output copy was confirmed.
- **Not completed / deployment requirements:** The migration was not applied to any database. Runs must be created with a valid owner, group, and alias snapshot before calls work; run creation and per-user caller identity binding are not part of this implementation. The endpoint currently authenticates the trusted Python service with the shared secret and checks that the snapshot still matches current group membership, but does not independently bind a caller's end-user identity. Detailed per-call outcome/duration logs and the Python orchestration's 2-repair and 90-second active-time handling also remain outside this four-tool endpoint.
- **Evidence:** `src/WebApi/Controllers/McpToolsController.cs`, `src/Infrastructure/Mcp/McpToolService.cs`, `src/Domain/Entities/AgentRun.cs`, `src/Infrastructure/Persistence/Migrations/20261212000000_AddAgentRuns.cs`, `atp-data-export/weather_forecast.json`, and `tests/AITravelPlanner.ContractTests/McpToolsHttpContractTests.cs`.
- **Led to rules-file line:** none.

## 2026-12-12 — MCP endpoint secret-key protection

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Part of the work:** Feature 4 MCP server-to-server authentication specification.
- **Task given:** Protect `POST /mcp/tools` so only the Python PlannerAgent server can call it.
- **Sources read:** `docs/contract/feature-4/post-mcp-tools.md`, `docs/Specs/feature-4-agent-through-seven-tools.md`, `docs/ai-travel-planner-langgraph-flow.md`, `README.md`, and the existing backend/PlannerAgent secret configuration conventions.
- **What the assistant produced:** Added a required `X-MCP-Secret-Key` header, a constant-time secret comparison requirement, missing/invalid secret `401` behavior, TLS/network-isolation and secret-rotation guidance, Core/Python environment names (`Mcp__SecretKey` and `MCP_SECRET_KEY`), and explicit browser/log restrictions. Also clarified that the service secret authenticates the Python service but does not replace server-resolved run ownership and context checks.
- **Changed:** The MCP contract is now normative that the endpoint is server-to-server only. It forbids browser calls and identity fields supplied by the model or browser.
- **Rejected:** No provider key, MCP secret, sample secret value, browser credential, or public API fallback was added to source or documentation. No implementation or executable authentication test was performed.
- **How we found the problem:** The contract previously treated authentication as open and did not define a Python-to-Core credential. The update separates MCP service authentication from run authorization and preserves R5 secret boundaries.
- **Evidence:** `docs/contract/feature-4/post-mcp-tools.md`, `docs/Specs/feature-4-agent-through-seven-tools.md`, `docs/ai-travel-planner-langgraph-flow.md`, and `README.md`.
- **Led to rules-file line:** none.

## 2026-12-12 — Day-based weather rain arrays

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Part of the work:** Feature 4 `get_weather` MCP response contract.
- **Task given:** Change the weather response to provide a rain-probability array for the hours of each day.
- **Sources read:** `docs/contract/feature-4/post-mcp-tools.md`, `docs/Specs/feature-4-agent-through-seven-tools.md`, `docs/ai-travel-planner-langgraph-flow.md`, and the supplied frozen Ho Chi Minh City daily rain arrays.
- **What the assistant produced:** Replaced hourly-object examples with a `days` array. Each day contains a local `date` and exactly 24 integer rain probabilities; array index `h` represents local hour `h`, 00:00–23:00. Kept `publicHolidays` as a separate ordered array and documented missing/incomplete coverage as closed V5 failure.
- **Changed:** The MCP, F4 tool table, and LangGraph flow now use day-oriented rain arrays.
- **Rejected:** No timestamp-per-hour object remains in the weather response contract. The supplied sample public-holiday state is represented as an empty `publicHolidays` array.
- **How we found the problem:** Compared all weather contract references and replaced stale hourly/list wording. Documentation review only; no implementation or executable forecast validation was performed.
- **Evidence:** `docs/contract/feature-4/post-mcp-tools.md`, `docs/Specs/feature-4-agent-through-seven-tools.md`, and `docs/ai-travel-planner-langgraph-flow.md`.
- **Led to rules-file line:** none.

## 2026-12-12 — Indoor/outdoor search filter

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Part of the work:** Feature 4 `search_places` MCP and linked specification.
- **Task given:** Add an indoor filter to the `search_places` argument example and contract.
- **Sources read:** `docs/contract/feature-4/post-mcp-tools.md`, `docs/Specs/feature-4-agent-through-seven-tools.md`, `docs/ai-travel-planner-langgraph-flow.md`, and the existing place `indoorOutdoor` values.
- **What the assistant produced:** Added optional `indoorOutdoor` to the MCP search example and defined its exact values as `"indoor"` or `"outdoor"`. Documented AND-combination with existing filters and omission as no indoor/outdoor restriction. Added an F4 acceptance rule that unknown classifications are rejected and exact classification filtering is applied.
- **Changed:** The search contract now supports an explicit indoor/outdoor filter in the MCP and linked LangGraph/F4 tables.
- **Rejected:** No `"mixed"` value was added because the planning catalog contract represents a known place as `indoor` or `outdoor`.
- **How we found the problem:** Compared the search examples and tool tables, then aligned all existing `indoorOutdoor` terminology. Documentation review only; no implementation or executable validation was performed.
- **Evidence:** `docs/contract/feature-4/post-mcp-tools.md`, `docs/Specs/feature-4-agent-through-seven-tools.md`, and `docs/ai-travel-planner-langgraph-flow.md`.
- **Led to rules-file line:** none.

## 2026-12-12 — Batched travel-time array contract

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Part of the work:** Feature 4 `get_travel_time` MCP contract and linked specifications.
- **Task given:** Change `get_travel_time` from one origin/destination pair to two arrays, with entries paired by array index.
- **Sources read:** `docs/contract/feature-4/post-mcp-tools.md`, `docs/Specs/feature-4-agent-through-seven-tools.md`, and `docs/ai-travel-planner-langgraph-flow.md`.
- **What the assistant produced:** Updated the MCP request to `fromPlaceIds` and `toPlaceIds`, both requiring 1–50 entries and equal lengths. Updated the result to an ordered `durations` array with `fromPlaceId`, `toPlaceId`, and `durationMinutes` for each index pair. Clarified that unknown places or missing matrix pairs return no partial result.
- **Changed:** The contract now uses index-paired arrays rather than separate singular place fields. Linked F4 and LangGraph tables were updated to match.
- **Rejected:** No cross-product/cartesian interpretation was specified for this contract; the user selected index-paired behavior.
- **How we found the problem:** Reviewed every documented `get_travel_time` request/response reference and updated the MCP examples and linked tool table consistently. Documentation review only; no implementation or executable validation was performed.
- **Evidence:** `docs/contract/feature-4/post-mcp-tools.md`, `docs/Specs/feature-4-agent-through-seven-tools.md`, and `docs/ai-travel-planner-langgraph-flow.md`.
- **Led to rules-file line:** none.

## 2026-12-12 — R1-R5 specification consolidation

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Part of the work:** Feature 4 and related confirmation/validator specifications.
- **Task given:** "please full fill my specs to follow these rules" after reviewing the fixed R1-R5 rules and PA#4 criterion 3 evidence requirements.
- **Sources read:** `docs/Specs/feature-4-agent-through-seven-tools.md`, `docs/contract/feature-4/post-mcp-tools.md`, `docs/Specs/feature-5-human-confirmations-and-private-drafts.md`, `docs/Specs/feature-6-backend-validator.md`, `docs/PA/PA_3.md`, and `docs/PA/FINAL.md`.
- **What the assistant produced:** Added explicit normative R1-R5 sections to F4; added fixed-rule and R4 orchestration requirements to the MCP contract; added normative R3 behavior to F5; added normative R2/R3 behavior to F6; added PA#4 R1/R3/R5 direct-evidence wording and explicit R2/R4 fake-model test wording; and marked the affected specifications as normative for implementation.
- **Changed:** The user corrected an earlier implementation-oriented action: no source or executable implementation was requested. The assistant changed only specification and contract documentation.
- **Rejected:** No agent/domain/API implementation, migration, test, provider integration, key configuration, or deployment change was added to this task.
- **How we found the problem:** Compared R1-R5 against the existing F4, F5, F6, and MCP text; identified that the rules were present but distributed across documents and that the PA#4 evidence distinctions were not explicit enough. Documentation review only; no model call or executable validation was performed.
- **Evidence:** `docs/Specs/feature-4-agent-through-seven-tools.md`, `docs/contract/feature-4/post-mcp-tools.md`, `docs/Specs/feature-5-human-confirmations-and-private-drafts.md`, `docs/Specs/feature-6-backend-validator.md`.
- **Led to rules-file line:** none.

## 2026-12-12 — Member-specific menu item allocations

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Part of the work:** Feature 4 MCP/tool and V4 budget specifications.
- **Task given:** Update `post-mcp-tools` so each member can choose a different item, for example Phở or Bún bò, rather than only a shared stop-level menu choice.
- **Sources read:** `docs/contract/feature-4/post-mcp-tools.md`, `docs/Specs/feature-4-agent-through-seven-tools.md`, `docs/Specs/feature-6-backend-validator.md`, and the existing `travelerAlias`/item/quantity schema.
- **What the assistant produced:** Updated the MCP `compute_cost` example and explanatory rules to show independent allocations for multiple traveler aliases at the same place. Updated F4 model/schedule rules and F6 V4/Save rules so different members may select different menu items, while the backend calculates each member's own total and validates the existing `(itemId, memberId)` allocation shape.
- **Changed:** The specifications now explicitly allow traveler-1 to choose Phở and traveler-2 to choose Bún bò at the same stop. They also permit both members to choose the same item. Duplicate allocations for the same stop/item/member are prohibited; quantity is used instead.
- **Rejected:** No new shared-item field, model-calculated total, member-ID input, or group-level item override was added.
- **How we found the problem:** The existing schedule shape already contained `travelerAlias`, `itemId`, and `quantity`, but the surrounding prose did not explicitly explain that allocations could differ across members. The update aligns prose, example JSON, F4, and F6 around the existing design. Documentation review only; no model call, implementation, test, or migration was performed.
- **Evidence:** `docs/contract/feature-4/post-mcp-tools.md`, `docs/Specs/feature-4-agent-through-seven-tools.md`, and `docs/Specs/feature-6-backend-validator.md`.
- **Led to rules-file line:** none.

## 2026-12-08 — Profile and personal-place API hooks

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Part of the work:** Connected the member profile and personal-place pages to the existing Feature 2 APIs.
- **Task given:** “Add hooks for profile, Want to go, Visited . And integrate it in frontend”.
- **Sources read:** `MeController`, `PlaceController`, the profile/place response contracts, pagination response type, current profile and My places pages, and Axios client configuration.
- **What the assistant produced:** Added typed API methods and `useProfile`, `useWantToGo`, and `useVisitedPlaces` hooks. The profile page now loads profile data and saves interests; My places loads paginated saved and visited entries, removes want-to-go entries, and saves ratings for visited places.
- **Changed:** Replaced sample profile/place data and simulated save/remove/rating behavior with API-backed data and operations. Preserved `page` and `pageSize` query key casing because the backend validates those names exactly. The want-to-go hook also exposes an add operation for callers with a place ID; the current My places page has no place-browsing UI to initiate that action.
- **Human decision:** The user stated that the implementation was accepted and asked for the acceptance to be recorded.
- **Validation:** Frontend production build passed. Frontend lint completed with one existing `react(only-export-components)` warning in `PrototypeStateContext.tsx`. No live browser-to-backend request or backend test suite was run.
- **Evidence:** `src/WebFrontend/src/apis/member.ts`, `src/WebFrontend/src/apis/errors.ts`, `src/WebFrontend/src/apis/apiClient.ts`, `src/WebFrontend/src/hooks/useProfile.ts`, `src/WebFrontend/src/hooks/useWantToGo.ts`, `src/WebFrontend/src/hooks/useVisitedPlaces.ts`, `src/WebFrontend/src/pages/ProfilePage.tsx`, and `src/WebFrontend/src/pages/MyPlacesPage.tsx`.
- **Led to rules-file line:** none.

## 2026-12-08 — Cookie-based frontend authentication and API proxy

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Part of the work:** Connected the React sign-in, sign-up, and sign-out flows to the Feature 2 session API and protected member pages.
- **Task given:** “Write AuthContext, and Connect to Signin,singout,signup, add protecting page filter.” Follow-up clarified that authentication uses a session cookie and CSRF token, and asked for the backend URL in `.env` to configure the Vite proxy.
- **Sources read:** Frontend auth forms and routes, `AuthController`, `MeController`, the auth and profile response contracts, Vite configuration, and ASP.NET Core launch settings.
- **What the assistant produced:** Added an Axios client that sends credentials and obtains/caches `/auth/csrf` request tokens for state-changing requests; auth API calls for registration, sign-in, sign-out, and session restoration; an `AuthProvider`; and route guards for `/profile` and `/my-places` that preserve the originally requested route through sign-in.
- **Human decision:** The user said the implementation was accepted with a few changes. The user specifically asked that Vite read `VITE_API_BASE_URL` from the frontend environment as the proxy target. The observed local value is `https://localhost:7204`.
- **Changed:** Browser requests now use the same-origin `/api` path, which Vite proxies to the URL from `VITE_API_BASE_URL`. The ASP.NET Core launch profiles set the allowed development frontend origin to `http://localhost:5173`. The `.env` value remains a local, ignored setting.
- **Validation:** Frontend production build passed. Frontend lint completed with one existing `react(only-export-components)` warning in `PrototypeStateContext.tsx`. Launch settings JSON parsed successfully. No live browser-to-backend authentication test or backend test suite was run.
- **Evidence:** `src/WebFrontend/src/apis/apiClient.ts`, `src/WebFrontend/src/apis/auth.ts`, `src/WebFrontend/src/contexts/AuthContext.tsx`, `src/WebFrontend/src/contexts/auth-context.ts`, `src/WebFrontend/src/contexts/useAuth.ts`, `src/WebFrontend/src/components/AuthForm.tsx`, `src/WebFrontend/src/components/SignOutButton.tsx`, `src/WebFrontend/src/App.tsx`, `src/WebFrontend/vite.config.ts`, and `src/WebApi/Properties/launchSettings.json`.
- **Led to rules-file line:** none.

## 2026-12-07 — Sign-in visual reference acceptance

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Part of the work:** Visual refinement of the AI Travel Planner sign-in page.
- **Task given:** The user supplied a Stitch sign-in UI as a reference and said it could guide the page's style, typography, and sizing.
- **Human decision:** The user accepted the adapted sign-in design. This records explicit acceptance of the visual treatment, not a request to copy the supplied HTML.
- **What the assistant produced:** Updated the sign-in page with a deep-navy header, blue primary actions, a larger centered form card, reference-inspired spacing and type scale, Mulish/Instrument Sans font stacks, and corresponding Tailwind theme tokens. Kept the existing sign-in/sign-up routes.
- **Changed:** Recorded the user's acceptance of the reference-inspired visual direction; no feature behavior or API contract changed.
- **Validation:** Frontend production build succeeded and desktop/mobile rendering was checked in the browser. Frontend lint completed with one `react(only-export-components)` warning in `PrototypeStateContext.tsx`.
- **Evidence:** `src/WebFrontend/src/App.css`, `src/WebFrontend/src/index.css`, `src/WebFrontend/tailwind.config.cjs`, and `src/WebFrontend/index.html`.
- **Led to rules-file line:** none.

## 2026-12-07 — Profile and My places page acceptance

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Part of the work:** Added the AI Travel Planner member profile and personal places pages.
- **Task given:** Implement the supplied Profile and My places UI references in the React frontend.
- **Human decision:** The user accepted these pages and asked to record that acceptance in the AI log. Acceptance applies to the UI prototype, not to backend integration or persistence.
- **What the assistant produced:** Added `/profile` with sample member identity and editable personal interests, and `/my-places` with Want to go and Visited tabs, sample collection actions, personal rating controls, pagination, and loading, empty, persistence-error, and expired-session states.
- **Changed:** Page state and save actions remain local prototype behavior; the visited-place map is a placeholder, and no backend API calls or persistence were added.
- **Validation:** Frontend production build passed. Browser checks covered interests and collection actions, rating updates, pagination, and prototype states. Frontend lint completed with one `react(only-export-components)` warning in `PrototypeStateContext.tsx`.
- **Evidence:** `src/WebFrontend/src/pages/ProfilePage.tsx`, `src/WebFrontend/src/pages/MyPlacesPage.tsx`, `src/WebFrontend/src/App.tsx`, and `src/WebFrontend/src/App.css`.
- **Led to rules-file line:** none.

## 2026-12-07 — Feature 2 place endpoint paths

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Part of the work:** Updated Feature 2 place-related endpoint paths.
- **Task given:** Change the visited-places, check-in, and review endpoints to use a `/place/` prefix instead of `/me/`.
- **Human decision:** The user explicitly requested `/place/` paths.
- **What the assistant produced:** Updated the three endpoint contracts and all corresponding paths in the Feature 2 specification.
- **Changed:** `GET /place/visited-places`, `POST /place/check-ins`, and `PUT /place/reviews/{placeId}` are now the specified paths.
- **Implementation status:** These three endpoints are not implemented in the current codebase; this change updates documentation only.
- **Validation:** Endpoint references were searched and reviewed; `git diff --check` passed.
- **Evidence:** `docs/contract/feature-2/get-me-visited-places.md`, `docs/contract/feature-2/post-me-check-ins.md`, `docs/contract/feature-2/put-me-reviews-placeId.md`, and `docs/Specs/feature-2-accounts-profile-your-places.md`.
- **Led to rules-file line:** none.

## 2026-12-07 — Visited places pagination contract update

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Part of the work:** Aligned the visited-places contract with the shared `PagedList<T>` pagination format.
- **Task given:** Replace cursor-based pagination in `GET /me/visited-places` with page-number/page-size pagination.
- **Human decision:** The user requested that the visited-places API contract use `PagedList` after the want-to-go endpoint adopted it.
- **What the assistant produced:** Updated the visited-places endpoint contract and Feature 2 specification to use 1-based `page` and `pageSize` parameters and the `PagedList` response metadata.
- **Changed:** The visited-places contract no longer describes an opaque cursor. The feature specification, error handling, and pagination acceptance criteria now match the page-number contract.
- **Implementation status:** No visited-places endpoint or contract tests exist in the current codebase; this change updates the specifications only.
- **Compatibility note:** If the earlier cursor contract has already been released, this pagination change requires a new API version.
- **Validation:** Documentation consistency review and `git diff --check`; no tests apply because the endpoint is not implemented.
- **Evidence:** `docs/contract/feature-2/get-me-visited-places.md` and `docs/Specs/feature-2-accounts-profile-your-places.md`.
- **Led to rules-file line:** none.

## 2026-12-07 — Feature 2 organization and pagination contract review

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Part of the work:** Reorganized the Feature 2 profile and want-to-go application code and verified its pagination contract before commit.
- **Task given:** Move the auth and member controllers into a controller folder; split the member commands, queries, and handlers into focused files; move the repository interface under application abstractions; place application DTOs under `Application/DTOs`; use the shared `PagedList<T>` for want-to-go; and ensure tests, specification, API contract, and build agree.
- **Human decisions and feedback:** The user chose page-number/page-size pagination instead of cursors. Through iterative follow-ups, the user requested more focused files and DTO organization, then asked for full pre-push verification and a commit. This records explicit requests and choices, not inferred personal traits.
- **What the assistant produced:** Moved controllers to `src/WebApi/Controllers`; split application request/handler files; moved the repository abstraction to `Application/Abstractions/Repositories`; moved application result DTOs to `Application/DTOs`; changed `GET /me/want-to-go` to return `PagedList<T>` using `page` and `pageSize`; aligned the Feature 2 specification, endpoint contract, HTTP example, contract tests, and OpenAPI query parameter types.
- **Changed:** Want-to-go pagination is 1-based, with page size default 20 and maximum 50. The old cursor contract is no longer accepted for this endpoint. Visited-place pagination remains cursor-based and is documented independently.
- **Compatibility note:** If the old cursor-based want-to-go contract has already been released, the new page-based contract requires a new API version. The current route remains `/me/want-to-go`; release/version status was not established during this task.
- **Validation:** `dotnet build --no-restore` succeeded with 0 warnings and 0 errors; `dotnet test --no-build` passed 186 tests (4 architecture, 182 contract); `dotnet format whitespace AITravelPlanner.sln --verify-no-changes` passed.
- **Evidence:** `src/Application/DTOs/`, `src/Application/Me/`, `src/Application/Shared/PagedList.cs`, `src/WebApi/Controllers/`, `docs/Specs/feature-2-accounts-profile-your-places.md`, `docs/contract/feature-2/get-me-want-to-go.md`, and the Feature 2 contract tests.
- **Led to rules-file line:** none.

## 2026-12-07 — Shared EF-backed paged list

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Part of the work:** Added a shared paged-list abstraction and applied it to want-to-go database paging.
- **Task given:** Add `Application.Shared.PagedList<T>` using Entity Framework Core, use it for the existing paged query, and record the change.
- **Sources read:** `src/Application/AITravelPlanner.Application.csproj`, the current want-to-go cursor contract, and `src/Infrastructure/Persistence/Repositories/MemberProfileRepository.cs`.
- **What the assistant produced:** Added `PagedList<T>` with asynchronous EF Core count and page retrieval, page metadata validation, and navigation properties; added focused tests for page metadata and boundaries.
- **Changed:** The want-to-go repository now lives in `Infrastructure.Persistence.Repositories` and uses `PagedList<T>` for DB-level count and page selection while keeping the endpoint's opaque cursor response unchanged. Added the existing EF Core package version to the Application project.
- **Removed:** No endpoint, response field, or cursor behavior was removed.
- **Rejected:** Did not change the contract to page-number pagination.
- **How we found the problem:** The existing repository used `Take(limit + 1)` for cursor pagination; the new helper can perform ordered, database-side page retrieval and supply `HasNextPage` to determine whether to create the next cursor.
- **Evidence:** `src/Application/Shared/PagedList.cs`, `src/Infrastructure/Persistence/Repositories/MemberProfileRepository.cs`, and `tests/AITravelPlanner.ContractTests/PagedListTests.cs`.
- **Led to rules-file line:** none.

## 2026-12-07 — Feature 2 profile and want-to-go endpoints

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Part of the work:** Implemented the five authenticated profile and want-to-go endpoints from their Feature 2 contracts.
- **Task given:** Implement and test `GET /me/profile`, `PUT /me/profile/interests`, `POST /me/want-to-go`, `GET /me/want-to-go`, and `DELETE /me/want-to-go/{placeId}` using the current command/query architecture, Web API contracts, and validators.
- **Sources read:** The five Feature 2 endpoint contracts, Feature 2 specification, existing `ApiController`, MediatR validation pipeline, account/session and place entities, EF configurations, and contract-test patterns.
- **What the assistant produced:** Added Web API request/response contracts, MediatR queries/commands and validators, a database-backed profile/want-to-go repository, persisted-session account resolution, secure CSRF/Origin checks, paginated list cursors, consistent RFC 9457 errors, manual HTTP examples, and HTTP contract tests.
- **Changed:** The want-to-go API treats `Place.SourcePlaceId` as the opaque public ID and maps it to the internal place GUID. Eligibility requires a non-deleted, published, unrestricted database place. Interests are persisted as the existing JSONB array; no migration was needed.
- **Removed:** No existing endpoint or data was removed.
- **Rejected:** Did not implement the other Feature 2 check-in, visited-place, or review endpoints.
- **How we found the problem:** The existing project already had the `sessions`, `AspNetUsers.interests`, `places`, and `want_to_go` schema plus a MediatR/FluentValidation pipeline. The public fixture catalog uses integer IDs while the Feature 2 contracts require opaque strings; implementation therefore uses the existing unique `source_place_id` and internal database relation. Focused endpoint tests passed 38 cases; the full solution test suite passed 176 tests, the Release build passed with warnings as errors, and formatting verification passed. HTTP contract tests use a fake repository; database integration against PostgreSQL was not run.
- **Evidence:** `src/Application/Me/`, `src/Infrastructure/Me/`, `src/WebApi/Contracts/Me/`, `src/WebApi/Me/MeController.cs`, `tests/AITravelPlanner.ContractTests/MeHttpContractTests.cs`, and `tests/AITravelPlanner.ContractTests/WantToGoCursorTests.cs`.
- **Led to rules-file line:** none.

## 2026-12-07 — Feature 2 authentication implementation

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Part of the work:** Implemented and tested the Feature 2 authentication API surface.
- **Task given:** Implement Feature 2 auth and add API-contract tests following the Feature 2 specification and endpoint contracts.
- **Sources read:** `docs/Specs/feature-2-accounts-profile-your-places.md`, the Feature 2 auth contracts, `src/Infrastructure/DependencyInjection.cs`, `src/Infrastructure/Persistence/Contexts/AppDbContext.cs`, the Session entity, and existing contract-test hosts.
- **What the assistant produced:** Added an MVC `AuthController` derived from `WebApi.Abstractions.ApiController` for CSRF, registration, sign-in, and sign-out; database-backed sessions with hashed session IDs; session and rate-limit services; registration validation and neutral sign-in failures; RFC 9457 Problem Details; secure session cookies; manual HTTP examples; and 10 focused auth HTTP contract tests.
- **Changed:** Updated the Feature 2 specification to require a persisted session plus opaque `session_id` cookie for registration/sign-in and database-session revocation for sign-out. Changed the sign-in contract and specification so successful sign-in returns `200` with no JSON response body. At the user's request, replaced the minimal-API handlers with an MVC controller using the existing `ApiController` base class and ensured controller-generated error responses use `application/problem+json`.
- **Removed:** No implementation endpoint or existing contract was removed.
- **Rejected:** Did not implement profile or personal-place endpoints, database migrations, third-party authentication, or password-reset delivery in this task.
- **How we found the problem:** Traced the Feature 2 auth requirements against the existing ASP.NET Core/Identity/EF setup, then added service and controller boundaries with fake-service HTTP tests. The controller refactor initially returned `application/json` for two error responses; explicit Problem Details content type fixed that. The first full run then caught a missing `HttpContext` in a controller-helper unit test; the helper now handles context-free use. The focused auth suite passes all 10 tests, and the full contract-test suite passes all 148 tests.
- **Evidence:** `src/WebApi/Auth/AuthController.cs`, `src/Application/Auth/`, `src/Infrastructure/Auth/`, `tests/AITravelPlanner.ContractTests/AuthHttpContractTests.cs`, `tests/AITravelPlanner.ContractTests/SwaggerUiTests.cs`, `src/WebApi/AITravelPlanner.WebApi.http`, and `docs/Specs/feature-2-accounts-profile-your-places.md`.
- **Led to rules-file line:** none.

## 2026-12-07 — Feature 2 endpoint contract split

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Part of the work:** Split the Feature 2 API requirements into one contract file per endpoint.
- **Task given:** Write each Feature 2 endpoint as a separate contract following the menu-service contract structure: conventions, errors, resources, endpoint, processing, responses, lists, retries, and versions.
- **Sources read:** `docs/Specs/feature-2-accounts-profile-your-places.md` and the existing repository contract format.
- **What the assistant produced:** Created 12 endpoint contracts under `docs/contract/feature-2/`: CSRF, account registration, session sign-in, session sign-out, profile read, profile interests replacement, want-to-go add, want-to-go remove, want-to-go list, check-in creation, visited-place list, and review update. Reworked the contracts to follow the menu-service-style numbered specification format.
- **Changed:** Changed the Feature 2 contract format to match the menu-service API contract style, including a specification preface, numbered conventions/errors/resources/endpoint/versions sections, explicit processing order, status-and-type error tables, and endpoint-level request, response, list, retry, and version sections. Added the session-persistence rule that registration and sign-in create a database session before setting a cookie whose value is the opaque session ID, and that sign-out revokes that database session and clears the cookie.
- **Removed:** Removed the `**Frozen:** 7 Dec 2026` line from all 12 Feature 2 endpoint contract files at the user's request.
- **Rejected:** No implementation, migration, test, or production behavior was changed. The endpoint contracts remain documentation proposals for team review.
- **How we found the problem:** The Feature 2 specification contains 12 endpoint sections, so each HTTP endpoint was mapped to a separate file with one pinned contract. The source specification remains the requirements authority.
- **Evidence:** `docs/contract/feature-2/` and `docs/Specs/feature-2-accounts-profile-your-places.md`.
- **Led to rules-file line:** none.

## 2026-12-05 — Architecture document and requested specification removals

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Part of the work:** Architecture documentation and recording requested removals.
- **Task given:** “Design architecture me my project. and write into file md.” Follow-up: record this prompt and the changed/rejected items based on the user's removals, then rearrange `docs/ARCHITECTURE.md`.
- **Sources read:** `README.md`, `AGENTS.md`, `AITravelPlanner.sln`, current WebApi startup and Places flow, project files and architecture tests, current architecture document, and related F4–F7 specifications.
- **What the assistant produced:** Created an initial architecture draft in `docs/ARCHITECTURE.md`. The retained version covers the system context, project layers, trust boundaries, planning and Save flows, persistence, security, CI, and deployment.
- **Changed:** Reorganized the remaining architecture sections into a continuous numbered sequence after the user removed sections from the initial draft. Recorded that the user requested removal of the F4 candidate-confirmation endpoint and related behavior.
- **Rejected:** Sections absent from the current architecture draft were not restored: the separate current-implementation walkthrough, target feature-module inventory, CLI/evaluation architecture, testing architecture, architecture-decision list, and unresolved-question list. No reason for omitting these sections was inferred. The attempted cross-spec removals in F4–F7 were undone; those specs currently retain candidate-confirmation behavior, so no such removal is claimed as applied.
- **How we found the problem:** Compared the current architecture headings and contents with the earlier draft, inspected the project structure and current implementation, and checked the current F4–F7 references. Documentation only; no code, tests, migrations, or runtime configuration were changed.
- **Evidence:** `docs/ARCHITECTURE.md`, `docs/Specs/feature-4-agent-through-seven-tools.md`, `docs/Specs/feature-5-human-confirmations-and-private-drafts.md`, `docs/Specs/feature-6-backend-validator.md`, and `docs/Specs/feature-7-manual-planning.md`.
- **Led to rules-file line:** none.

## 2026-12-03 — Five F10 feature specifications

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Part of the work:** Five separate specifications for F10 posts and travel companions.
- **Task given:** Specify (1) member moment posts with likes/comments, (2) business promotions hidden until admin approval and never sent to the agent, (3) opt-in-only companion discovery, (4) advisory AI match scores that do not create a connection, and (5) distinct block and report actions.
- **Sources read:** `Brief.md` section 4 scope items 9–10 and out-of-scope constraints; `Final.md` feature F10 and P3; PA#4 criterion 3 and PA#5 criterion 2; F2 account/profile and F4 agent privacy specifications; repository `AGENTS.md` and `README.md`.
- **What the assistant produced:** Five separate draft specifications: `docs/Specs/feature-10-1-moment-posts-and-interactions.md`, `docs/Specs/feature-10-2-business-promotions-approval.md`, `docs/Specs/feature-10-3-companion-discovery-opt-in.md`, `docs/Specs/feature-10-4-ai-companion-match-scores.md`, and `docs/Specs/feature-10-5-blocking-and-reporting.md`. They define the role-specific contracts, visibility/consent boundaries, errors, data, limits, and runnable acceptance criteria.
- **Changed:** The user reviewed all five specifications and said they were all OK; no changes were requested.
- **Rejected:** No private messaging, automatic connection, paid promotion, personalized feed, media upload, or unapproved/approved promotional content in any F4 agent input was specified.
- **How we found the problem:** Mapped each requested behavior to the brief's F10 scope and P3's approval/agent-exclusion gate, while preserving F2 session identity and F4 model data minimization. Documentation only; no implementation or executable tests were performed.
- **Evidence:** The five files listed above. Source references: `Brief.md`, `Final.md`, and the F2/F4 specifications.
- **Led to rules-file line:** none.

## 2026-12-03 — Accounts, profile, and your places specification

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Part of the work:** Feature specification for check-in and personal-place behavior.
- **Task given:** Record the selected requirement that a signed-in member can check in at a catalog place, without implementing it.
- **What the assistant produced:** A draft feature specification in `docs/Specs/feature-2-accounts-profile-your-places.md`. The check-in requirement is defined as a session-owned account action against an eligible catalog place. It includes a server-generated UTC timestamp by default, duplicate handling for one check-in per account/place/UTC day, catalog-not-found behavior, visited-place derivation, and review eligibility after a successful check-in.
- **Changed:** Removed the `429` login-rate-limit response; defined the interest limit as more than 20 rather than exactly 21; and replaced opaque-cursor pagination with `limit` and `offset` pagination in AC11.
- **Rejected:** No login-attempt `429` response, no interest limit based only on a 21-item example, and no opaque-cursor pagination requirement were retained.
- **How we found the problem:** The selected requirement is implemented in the specification as a personal data operation rather than a public place operation. This prevents callers from supplying another account's identity and makes repeated check-in requests safe. The specification has not been executed as code or tested.
- **Evidence:** Local specification `docs/Specs/feature-2-accounts-profile-your-places.md`, specifically the **In** scope item “Check in at a catalog place,” the **Check-ins** contract, and acceptance criteria AC6–AC9.
- **Led to rules-file line:** none.

## 2026-12-03 — Collaborative schedule editing specification (F8)

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Part of the work:** Feature specification for F8, editing a saved group schedule together.
- **Task given:** Specify how two accounts can edit one schedule without silently overwriting each other's changes, grounded in Brief 4.7, PA#5 criterion 2, and H3.
- **Sources read:** `Brief.md` section 4 scope item 7 and its cut order; `Final.md` feature F8, H3, and PA#5 criterion 2; F6 validator specification.
- **What the assistant produced:** Draft `docs/Specs/feature-8-collaborative-schedule-editing.md`, defining group-member access, a revision-checked shared working copy, stale-write warnings and recovery, request retry behavior, polling, error responses, limits, and PostgreSQL-backed acceptance criteria. Updated F6 wording so collaborative working copies remain subject to the same Save-time validator and do not replace the visible schedule before a successful Save.
- **Changed:** At the user's request, removed the redundant `hasUnsavedChanges` response field from the F8 working-copy examples. The `savedRevision` and `workingRevision` fields remain for saved-state tracking and concurrency control.
- **Rejected:** No automatic merge, private-draft sharing, chat/presence feature, or realtime dependency; stale updates are rejected and must be explicitly reviewed and reapplied.
- **How we found the problem:** Compared the two-account/no-silent-overwrite requirement with F5's pre-Save privacy, F6's revision and Save contract, and H3's requirement to validate user-changed schedules again at Save. Documentation only; no implementation or executable tests were performed.
- **Evidence:** `docs/Specs/feature-8-collaborative-schedule-editing.md` and the F6 cross-reference in `docs/Specs/feature-6-backend-validator.md`; source references `Brief.md` and `Final.md`.
- **Led to rules-file line:** none.

## 2026-12-03 — Backend schedule validator specification (F6)

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Part of the work:** Feature specification for F6, the backend validator and Save gate.
- **Task given:** Read `Brief.md` and `Final.md`, specify the five validator checks and the human Save gate, and record the specification work here.
- **Sources read:** `Brief.md` section 3; `Final.md` feature F6 and rules V1–V5/H3; `docs/PA/PA_3.md` criterion 4.
- **What the assistant produced:** Draft `docs/Specs/feature-6-backend-validator.md`, defining a backend Save endpoint, V1–V5 validation and named violations, trusted server-side cost/data sources, group authorization, atomic publication, retry and concurrency behavior, errors, structural/rate limits, and runnable acceptance criteria.
- **Changed:** None reported for this task.
- **Rejected:** No model-side or client-side validation/cost calculation; no agent-repair loop, schedule-creation flow, or collaborative-editing implementation was added to this F6 specification.
- **How we found the problem:** Compared the five checks, Save behavior, and H3 revalidation requirement against the supplied brief, final feature table/rule definitions, and PA#3 criterion 4. This was documentation work only; no implementation or executable tests were performed.
- **Evidence:** `docs/Specs/feature-6-backend-validator.md`; source references `Brief.md`, `Final.md`, and `docs/PA/PA_3.md`. No commit or PR has been created for this task.
- **Led to rules-file line:** none.

## 2026-12-03 — Agent through seven tools specification (F4)

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Part of the work:** Feature specification for F4, the model agent and seven backend tools.
- **Task given:** Specify the agent's data access, tool contracts, weather/holiday inputs, code-only cost calculation, session-bound identity, and R1/R2/R4/R5 limits and safeguards.
- **Sources read:** `Brief.md` section 3 and scope items 4.5–4.6; `Final.md` feature F4 and rules R1–R5; `docs/PA/PA_3.md` criterion 2; current README and backend AI configuration for implementation-state context.
- **What the assistant produced:** Draft `docs/Specs/feature-4-agent-through-seven-tools.md`, defining run/candidate-confirmation endpoints, all seven tool contracts, closed schemas, identity/secret boundaries, model-output schemas, run logging, fake-model acceptance tests, and the 2-repair/12-tool/90-second limits.
- **Changed:** The user reviewed the F4 prompt/spec and said it is OK; no changes were requested.
- **Rejected:** No model-side cost calculation, direct database access, browser-held model key, or scope overlap with the F6 Save-time validator was specified.
- **How we found the problem:** Compared the user-provided F4 requirement with the brief's seven tools and fallback orchestration, the final rubric's R1/R2/R4/R5 definitions, and PA#3 criterion 2. Documentation only; no model call or executable test was run.
- **Evidence:** `docs/Specs/feature-4-agent-through-seven-tools.md`; source references `Brief.md`, `Final.md`, `docs/PA/PA_3.md`, and `README.md`. No commit or PR has been created for this task.
- **Led to rules-file line:** none.
## 2026-12-03 — F1 dataset inspection and design recommendations

- **Tool / model:** Codex / GPT-6.
- **Part of the work:** F1 specification preparation; no feature specification or implementation written yet.
- **Task given:** Inspect the newly supplied atp-data-export, recommend a separation between public browsing and planning eligibility, and reconsider the existing API for PA3. The user permits a deliberate old-API change if needed and selected public catalog access.
- **Sources read:** atp-data-export/README.md and all three JSON data files; PA3 rubric and product brief under knowledge/project; existing Places contract/model and F2/F4 specifications.
- **What the assistant produced:** Read-only structural data analysis found 150 unique place IDs, 602 menu entries, 12 categories, 20 district labels, complete weekday-hours objects, nonnegative integer ticket/menu prices, at least one menu entry per place, no orphan/duplicate item IDs, and a 150-by-150 travel-time matrix with matching IDs. Counted 30 one-item and 16 two-item places, 84 split-opening weekday entries and 49 overnight-opening entries. Identified absent photo fields, absent dataset manifest, optional English names/notes, and absent verified/publication flags. Proposed a shared public catalog with explicit computed planning eligibility and reasons, while tools/manual selection always require eligibility; proposed dataset string IDs and a reviewed in-place API migration rather than a silent contract break. These remain recommendations awaiting the user's review.
- **Changed:** In subsequent review, the user selected the PO minimum of one valid menu item, retained dataset coordinates and allowed photo storage details to be deferred.
- **Rejected:** None reported for this task.
- **How we found the problem:** Parsed the supplied JSON locally and compared it with its PO README, which permits attractions with at least one item, defines extended-hour closing times and warns that ticket prices already appear in menu items. F4 currently says get_menu returns 3–8 entries without that exception; this cross-spec issue is reported, not silently changed. No freshness policy or real-world venue verification was invented. No tests, contract, dataset, API code or existing spec was modified.
- **Evidence:** Local atp-data-export/README.md, places.json, menu_items.json and travel_time_matrix.json. SHA256: places.json b2ef9a68dfea5e76dc16f535cecaf60f80e956f94b5debb6eba4499e729c6730; menu_items.json 39614f40b9ee016cd1ba3cf79878c4f6db7780c322bb644f7c0c4f0db355a26c; travel_time_matrix.json 9a00dd2ccc3e06c3c570f0761e1c9503e12f9b0cb90346dfef3d80eb08be7a46. The supplied export is currently untracked; no publication/commit is claimed.
- **Led to rules-file line:** none.

## 2026-12-03 — F1 specification draft after dataset review

- **Tool / model:** Codex.
- **Part of the work:** F1 public catalog search and details specification.
- **Task given:** Follow the PO's minimum-one menu clarification, explain extended opening hours and photo requirements, use supplied coordinates, and write F1 using the reviewed design direction.
- **Sources read:** Repository AGENTS.md; atp-data-export/README.md and the previously inspected JSON export; knowledge/project product brief, final feature table and PA3/PA5 rubrics; existing F2/F4/F6 specifications and PA2 Places contract. Existing specification headings guided the document structure.
- **What the assistant produced:** docs/Specs/feature-1-places-search-and-details.md, a draft for team review covering anonymous browse/detail/filter routes, source string IDs, dataset filters, stable pagination, browse versus planning eligibility, minimum-one menu/ticket handling, midnight carry-over, source coordinates, photo gaps, error responses and acceptance criteria. The proposed breaking API transition explicitly requires a later contract revision before tests/code changes. Clarified safe representation of an unusable menu rather than exposing invalid prices or treating a partial menu as valid.
- **Changed:** The user accepted the F1 draft provisionally and explicitly deferred photo database details; later requested clearer Vietnamese wording before the English revision.
- **Rejected:** None reported for this task.
- **How we found the problem:** Compared the PO README with the brief/rubrics and current specifications. Recorded the F4 universal 3–8 menu wording as a cross-spec follow-up, kept F6's same-day stop rule separate, and left actual venue photos as an open delivery item. Reviewed the document for heading consistency, eligibility/response consistency and fixed-date overnight examples. No API, contract, existing specification, dataset or test was modified; no executable quality checks were run for this documentation-only change.
- **Evidence:** Local docs/Specs/feature-1-places-search-and-details.md on spec/feat-1; source photo requirements in knowledge/project/ai-travel-planner-brief.vi.md section 4.1 and knowledge/project/pa5-rubric.vi.md criterion 2. No commit or PR has been created for this task.
- **Led to rules-file line:** none.

## 2026-12-03 — F3 requirements review before drafting

- **Tool / model:** Codex.
- **Part of the work:** F3 groups, invitations and spending caps specification preparation.
- **Task given:** Move to the next odd-numbered feature after the F1 pull request, continuing the explain-and-review workflow before writing a specification.
- **Sources read:** AGENTS.md; knowledge/project/ai-travel-planner-brief.vi.md sections 3 and 4.4; knowledge/project/final-project.vi.md F3/P1; knowledge/project/pa3-rubric.vi.md criteria 1 and 4; relevant F2 authentication, F4 session/group context, F6 budget validation and F8 membership sections. Inspected the current source/test file inventory and git status.
- **What the assistant produced:** Created local branch spec/feat-3 from the clean current main. Explained the required invite-link flow, self-only cap editing and separate group-total/lowest-member-cap constraints. Presented proposed owner permissions, unset-cap handling, active-group selection and invitation behavior for human review. No F3 specification has been written yet.
- **Changed:** The user accepted the proposed F3 direction and asked for the specification and a commit name.
- **Rejected:** None reported for this task.
- **How we found the problem:** The sources require a usable invitation link and self-only member caps but leave several group lifecycle and permission choices to the team. F4 already requires a server-held active-group context, while F6 requires current membership and budget data at Save. Distinguished these existing design dependencies from proposed F3 choices. No implementation, test, contract, dependency or CI changes; no executable checks run.
- **Evidence:** Local branch spec/feat-3 and the source/specification paths above. No commit, push or PR was performed for this task; the user's F1 PR state was not independently verified.
- **Led to rules-file line:** none.

## 2026-12-03 — F3 groups, invitations and budgets specification

- **Tool / model:** Codex.
- **Part of the work:** Feature F3 specification after human approval of the proposed design.
- **Task given:** Write the F3 specification using the approved choices and provide an English commit name.
- **Sources read:** AGENTS.md; existing specification structure; F2 authentication/CSRF conventions; F4 authenticated active-group context; F6 budget validation and the brief/final/PA3 requirements reviewed during F3 preparation.
- **What the assistant produced:** docs/Specs/feature-3-groups-invitations-and-budgets.md, covering group creation/list/detail, creator-only total changes, self-only cap updates, nullable initial caps, reusable seven-day invitations, explicit acceptance/revocation, active-session group selection, concurrent updates, Problem Details errors and ten acceptance sections. Distinguished approved product choices from proposed API/numeric/token details. Recorded the F4 pre-run not-ready error as a cross-spec follow-up rather than silently editing that specification.
- **Changed:** None reported for this task.
- **Rejected:** None reported for this task.
- **How we found the problem:** Reviewed the draft against the approved F3 decisions and F2/F4/F6 boundaries. Checked that creator permissions cannot override personal caps, unset differs from zero, group total differs from the sum of caps, retries cannot duplicate memberships, and invitation/budget changes never publish private drafts. Documentation review only; no executable quality checks or HTTP tests were run.
- **Evidence:** Local docs/Specs/feature-3-groups-invitations-and-budgets.md on spec/feat-3. No commit, push, PR, API implementation, database migration, existing specification or test change was made by the assistant for this task.
- **Led to rules-file line:** none.

## 2026-12-03 — F5 confirmation and Save requirements review

- **Tool / model:** Codex.
- **Part of the work:** F5 specification preparation before human design review.
- **Task given:** Move to feature F5 using the established explain-and-review workflow.
- **Sources read:** AGENTS.md; knowledge/project/ai-travel-planner-brief.vi.md section 3; knowledge/project/pa3-rubric.vi.md criteria 3 and 4; knowledge/project/final-project.vi.md F5/R3/H1/H2; F4 agent confirmation/run routes, F6 Save contract and F8 pre-Save privacy boundaries.
- **What the assistant produced:** Created spec/feat-5 from the clean current spec/feat-3 at ebb6fd4, preserving the committed F3 specification. Explained the two human gates, private ownership and reuse of F4/F6 routes. Identified draft identity/revision handoff, private-edit persistence, pin feasibility and intentional manual removal as decisions to review before drafting F5.
- **Changed:** The user asked for clarification of owner-private drafts and separate member plans, then accepted the four proposals and requested the F5 specification.
- **Rejected:** None reported for this task.
- **How we found the problem:** Compared candidate confirmation and generation in F4 with F6's persisted schedule/revision requirement and F8's saved-only collaborative access. No F5 spec, API or test was written. The F3 branch contains a commit ahead of local main; no remote merge state was inferred. No executable checks were run for this requirements review.
- **Evidence:** Local spec/feat-5 branch and the source/specification paths above. No commit, push, merge or branch-protection change was performed.
- **Led to rules-file line:** none.

## 2026-12-03 — F5 human confirmations and private drafts specification

- **Tool / model:** Codex.
- **Part of the work:** Feature F5 specification after human approval of four design proposals.
- **Task given:** Write F5 using the approved private Update draft action, explicit impossible-pin handling, acknowledged owner removal of pins and review/edit of limit-warning drafts; provide an English commit name.
- **Sources read:** AGENTS.md; F4 candidate confirmation, schema/reference guarantees, run results and execution limits; F6 Save request, revisions, validation, persistence and visibility; F8 saved-only collaboration boundary; brief/PA3/final requirements examined during F5 preparation.
- **What the assistant produced:** docs/Specs/feature-5-human-confirmations-and-private-drafts.md with the two gates, private read/update routes, run-to-schedule identity handoff, revision checks, pin-removal acknowledgment, per-person spending review, warning semantics, retry/publication rules, error catalog and nine acceptance sections. Reused F4 confirmation and F6 Save rather than proposing duplicate generation/publication endpoints. Marked additive F4 handoff fields and F6 lifecycle/content guards as contract reconciliation work before implementation.
- **Changed:** None reported for this task.
- **Rejected:** None reported for this task.
- **How we found the problem:** Compared the approved interaction with F4's runId result and F6's scheduleId/revision Save requirements. Reviewed private-versus-saved storage, owner-only access including group creators, selection guarantees, limit handling and duplicate Save behavior. Documentation only; no API, existing specification, contract, assertion, dependency or database change and no executable tests were run.
- **Evidence:** Local docs/Specs/feature-5-human-confirmations-and-private-drafts.md on spec/feat-5. No commit, push, merge or PR was performed by the assistant for this task.
- **Led to rules-file line:** none.

## 2026-12-03 — F7 manual planning requirements review

- **Tool / model:** Codex.
- **Part of the work:** F7 specification preparation before human design review.
- **Task given:** Move to the manual-planning feature using the established explain-and-review workflow.
- **Sources read:** AGENTS.md; knowledge/project/ai-travel-planner-brief.vi.md manual-mode requirement; knowledge/project/final-project.vi.md F7; knowledge/project/pa5-rubric.vi.md criteria 2 and 4; F1 planning eligibility, F5 private draft lifecycle, F6 schedule shape/Save and F8 saved-only collaboration.
- **What the assistant produced:** Created spec/feat-7 from clean spec/feat-5 at 33008e5. Explained manual selection, drag/drop, menu allocations, shared backend validation and system-event timing for the later agent/manual comparison. Proposed scope and interaction decisions for review before writing the F7 specification.
- **Changed:** The user accepted the proposed F7 direction and requested the specification and a commit name.
- **Rejected:** None reported for this task.
- **How we found the problem:** F5 currently assumes an agent run, confirmed candidate set and nonempty F6-shaped drafts. Manual creation needs an explicit mode-aware lifecycle, no fabricated run/confirmation, and a decision about incomplete private drafts. Identified this cross-spec integration work without editing F5/F6 or weakening Save. No executable checks or implementation work performed.
- **Evidence:** Local spec/feat-7 branch and the source/specification paths above. The branch includes committed F3/F5 work ahead of local main; no remote merge state was claimed. No commit, push, merge, dependency or protection changes performed.
- **Led to rules-file line:** none.

## 2026-12-03 — F7 manual planning specification

- **Tool / model:** Codex.
- **Part of the work:** Feature F7 specification after human approval of the four proposed choices.
- **Task given:** Write F7 for individual/group manual planning, drag/drop without automatic time changes, explicit member allocations and incomplete private drafts; provide an English commit name.
- **Sources read:** AGENTS.md; F1/F3/F5/F6/F8 integration boundaries reviewed during preparation; F6 request shape and Save statuses; knowledge/project/pa5-rubric.vi.md criterion 4 system-event measurement requirements; existing specification structure and AI log.
- **What the assistant produced:** docs/Specs/feature-7-manual-planning.md covering manual creation, shared private-draft route extensions, incomplete persistence, member item quantities, source eligibility, costs, reorder behavior, final F6 Save and nine acceptance sections. Specified measurement requirements without claiming an experiment. Explicitly identified contract reconciliation for manual origin/null runId, incomplete schemas, final context guards and later F9 event ingestion.
- **Changed:** None reported for this task.
- **Rejected:** None reported for this task.
- **How we found the problem:** Compared manual creation from empty content with F5's agent-derived complete draft and F6's complete-only Save. Kept incomplete data private, retained all final V1–V5 requirements, distinguished partial cost estimates from successful budget validation, and reviewed no-model/ownership/retry boundaries. No API, existing spec, test, dependency, dataset or database change; executable checks were not run for this documentation task.
- **Evidence:** Local docs/Specs/feature-7-manual-planning.md on spec/feat-7. No commit, push, merge, PR or deployment/measurement was performed by the assistant.
- **Led to rules-file line:** none.

## 2026-12-03 — F9 problem reporting and observability review

- **Tool / model:** Codex.
- **Part of the work:** Feature F9 specification preparation before human design review.
- **Task given:** Continue to F9 using the established explain-and-review workflow.
- **Sources read:** AGENTS.md; knowledge/project/ai-travel-planner-brief.vi.md section 4.8; knowledge/project/final-project.vi.md F9/R5; knowledge/project/pa5-rubric.vi.md criteria 2, 3 and 4; F4 run log/privacy and F7 measurement hooks; current WebApi project references and logging configuration; specification inventory and AI log.
- **What the assistant produced:** Created spec/feat-9 from clean spec/feat-7 at b402650. Explained stop reports, correlated structured logs, nested traces, dashboard metrics, SLO/alert evidence and integration with manual timing. Proposed report scope/privacy, no automatic catalog corrections, restricted operational access and an active-time SLO for review before drafting.
- **Changed:** The user accepted the proposed F9 direction and requested the specification and a commit name.
- **Rejected:** None reported for this task.
- **How we found the problem:** Existing specs require per-run records and timing hooks but no F9 spec exists. The inspected WebApi has basic logging configuration without an observability package reference; this is not claimed as a completed telemetry system. Distinguished access to shared schedule/report context from owner/operations-only raw run logs, and manual planning sessions from agent run IDs. No executable checks, feature implementation, dependency or CI changes performed.
- **Evidence:** Local spec/feat-9 branch, src/WebApi/AITravelPlanner.WebApi.csproj, src/WebApi/appsettings.json and source/spec paths above. No remote PR/merge state was verified; no commit, push or merge performed.
- **Led to rules-file line:** none.

## 2026-12-03 — F9 problem reports and observability specification

- **Tool / model:** Codex.
- **Part of the work:** Feature F9 specification after human approval of the four proposed choices.
- **Task given:** Complete F9 with access-controlled stop reports, no automatic catalog corrections, restricted raw diagnostics and an active-time SLO; provide an English commit name.
- **Sources read:** AGENTS.md; existing spec structure; knowledge/project/pa5-rubric.vi.md criteria 3 and 4; F4 run-log/privacy conventions; F7 system-event timing hooks; brief/final/reporting requirements reviewed during F9 preparation.
- **What the assistant produced:** docs/Specs/feature-9-problem-reports-and-observability.md covering snapshot-based stop reports, visibility, submission deduplication and pagination, correlation IDs, safe structured logs/nested traces, dashboard definitions, known/unknown cost handling, SLO evaluation/alert history, planning-session timing and eight acceptance sections. Explicitly marked integration work and deployment/vendor selection as future work, with no fabricated live evidence.
- **Changed:** None reported for this task.
- **Rejected:** None reported for this task.
- **How we found the problem:** Reviewed report access against F5 private drafts and F4 owner/operator diagnostics; separated active execution from request-open-to-Save wall time and model-spend caps from trip budgets. Checked retry/event deduplication, missing-data states, exact SLO boundaries and safe source/log handling. Documentation only; no API, existing spec, test, contract, dependency, telemetry service or migration changed and no executable quality checks were run.
- **Evidence:** Local docs/Specs/feature-9-problem-reports-and-observability.md on spec/feat-9. No commit, push, PR, merge, live alert exercise or measurement was performed by the assistant.
- **Led to rules-file line:** none.

## 2026-12-03 — F11 CLI and evaluation gate requirements review

- **Tool / model:** Codex.
- **Part of the work:** Feature F11 specification preparation before human design review.
- **Task given:** Move to F11 using the established explain-and-review workflow.
- **Sources read:** AGENTS.md and AI-PERMISSIONS.md; knowledge/project brief section 6, final F11, PA3 criterion 5 and PA4 criteria 1/2; existing CI workflow, test script, README, specification/file inventory, supplied dataset inventory and AI log.
- **What the assistant produced:** Created spec/feat-11 from clean spec/feat-9 at fb53ef4. Explained a shared-agent CLI and fresh-output evaluation gate, distinguishing fake-based tests from real-model assessment runs. Identified missing local evaluator/dev requests/weather inputs and the need to read the published CLI schema/confirmation protocol before asserting compliance. Proposed CLI reuse, a separate evaluation job, fixed supplied-data inputs and fail-visible behavior for review.
- **Changed:** The user accepted the proposed F11 direction and requested the specification and a commit name.
- **Rejected:** None reported for this task.
- **How we found the problem:** The inspected CI has four quality jobs but no evaluation job, and the supplied data folder contains only places, menu and travel matrix files. Searches did not locate travel-eval/eval.mjs or official request schemas in the inspected workspace. Distinguished official evaluator behavior still unknown from team proposals, including thresholds and automated evaluation versus live human confirmation. No official files, code, tests, workflows, dependencies or branch protection were changed; no model was called and no executable quality checks run.
- **Evidence:** Local spec/feat-11 branch, .github/workflows/ci.yml, scripts/check-tests.sh, README.md and atp-data-export inventory. No commit, push, merge or PR performed; no remote publication or CI result claimed.
- **Led to rules-file line:** none.

## 2026-12-03 — F11 agent CLI and evaluation gate specification

- **Tool / model:** Codex.
- **Part of the work:** Feature F11 specification after human approval of the four proposed directions.
- **Task given:** Complete the shared-agent CLI/eval-gate specification and provide an English commit name; mark official formats pending verification rather than inventing compatibility.
- **Sources read:** AGENTS.md; AI log and existing spec conventions; knowledge/project/pa3-rubric.vi.md criterion 5 and knowledge/project/pa4-rubric.vi.md criteria 1/2; previously reviewed brief/final F11, permissions, current four-check CI and dataset inventory. Repeated workspace search did not locate the official evaluator/schema.
- **What the assistant produced:** docs/Specs/feature-11-agent-cli-and-evaluation-gate.md with proposed command interfaces, shared Application hosting, immutable input policy, honest output/counter/cost records, independent real-model evaluation, failure propagation, required-check evidence, repeated runs, container constraints and eight acceptance sections. Marked official serialization/scorer/weather/confirmation details as pending; did not assert guessed schemas or current compatibility. Clarified that grading performance targets are not automatically official pass thresholds.
- **Changed:** None reported for this task.
- **Rejected:** None reported for this task.
- **How we found the problem:** Compared the existing PA2-style four-check workflow with PA3/PA4 requirements for fresh real-model output and the missing local evaluator/weather bundle. Reviewed output isolation, secrets/fork handling, complete-request coverage, no production publication and fake-versus-live evidence boundaries. No script, workflow, existing spec, test, dependency, dataset or protection change; no executable quality checks or model calls were run.
- **Evidence:** Local docs/Specs/feature-11-agent-cli-and-evaluation-gate.md on spec/feat-11. No commit, push, PR, merge, cost measurement, evaluator execution or CI result performed/claimed by the assistant.
- **Led to rules-file line:** none.

## 2026-12-04 — Local Vietnamese specification reading copies

- **Tool / model:** Codex.
- **Part of the work:** Learning documentation for the existing feature specifications.
- **Task given:** Provide Vietnamese versions of every specification in docs/Specs and store them under knowledge.
- **Sources read:** AGENTS.md, all 15 docs/Specs Markdown files and the existing specification AI log; checked that knowledge is already ignored by Git.
- **What the assistant produced:** Fifteen Vietnamese reading adaptations in knowledge/Specs, with a Vietnamese index/glossary, links to English sources, source fingerprints and unchanged fenced technical examples. Repeated prose is consolidated; these are explanatory reading copies rather than line-by-line translations. English specifications remain authoritative. Draft/proposed states, cross-spec reconciliation issues and F11 pending verification are retained.
- **Changed:** None reported for this task.
- **Rejected:** None reported for this task.
- **How we found the problem:** Reviewed source-to-copy coverage and acceptance identifiers, preserved original code examples, checked local links/UTF-8 and corrected a PowerShell pipe encoding issue detected during inspection. No source specification, application, test, dependency, workflow or ignore rule changed. No executable application quality checks were needed for these local reading documents.
- **Evidence:** Local ignored knowledge/Specs/README.md and 15 matching *.vi.md files. The files are not committed or pushed; no commit or PR was created for this task.
- **Led to rules-file line:** none.

## 2026-12-05 — Vietnamese odd-feature spec and operation-contract review drafts

- **Tool / model:** Codex.
- **Part of the work:** Local review drafts for F1, F3, F5, F7, F9 and F11 before approval of English changes.
- **Task given:** Restructure the six Vietnamese specs using the agreed template plus Dependencies / Integration and Decisions / Open Questions; separate each API operation into a Request / Responses / Errors / Lists / Retries / Versions contract. Use Nhan as feature owner and wait for review before changing English specifications/contracts.
- **Sources read:** AGENTS.md; the existing English F1/F3/F5/F7/F9/F11 specs and PA2 Places contract; current Vietnamese reading copies and prior review decisions. Existing dirty AI log content was preserved.
- **What the assistant produced:** Six ten-section Vietnamese specs in ignored knowledge/Specs; 24 unique HTTP-operation drafts and two CLI-command drafts in knowledge/contract/endpoints; shared schema/business-rule references and a contract review index. Replaced the former multi-endpoint local F1 draft with migration-only notes. Marked newly concrete wire fields, type mappings, integration guards and unresolved official evaluator details as proposals/open questions rather than approved behavior. HTTP and CLI contracts distinguish applicable headers/statuses from process exit behavior.
- **Changed:** The user requested the supplied spec structure, separate operation contracts, Dependencies / Integration and Decisions / Open Questions, and Nhan as owner; Vietnamese drafts were requested before English changes.
- **Rejected:** The user requested separate operation contracts rather than embedding all endpoint details in each feature specification.
- **How we found the problem:** Checked the new structure against all source acceptance identifiers and reviewed shared ownership so F5/F7 reuse draft/Save contracts instead of defining competing APIs. Preserved observability and evaluation rules in shared references. Local document checks verified section order, happy-path numbering, unique operations, response/error status coverage, relative links/anchors and UTF-8. No executable application checks, live model calls, dependency, migration, workflow, protection or implementation changes were performed. These drafts still require human/content review and are not claimed implementation-ready in pending areas.
- **Evidence:** Local ignored knowledge/contract/README.md, six Vietnamese spec paths and 26 operation/command documents. English docs/Specs and docs/contract have no task diff. No commit, push, PR or merge was performed.
- **Led to rules-file line:** none.

## 2026-12-05 — Falsifiable acceptance examples for Vietnamese odd-feature specs

- **Tool / model:** Codex.
- **Part of the work:** Acceptance sections of the local Vietnamese F1/F3/F5/F7/F9/F11 review drafts.
- **Task given:** Replace vague acceptance descriptions with concrete scenarios that can fail, following the user's examples of exact arithmetic, preserved failure state and concurrent-request outcomes.
- **Sources read:** AGENTS.md; all six current Vietnamese Acceptance sections; the existing per-operation/shared contracts and prior design decisions; supplied dataset counts and optional-field values used in F1 examples; the existing AI log.
- **What the assistant produced:** Rewrote 55 numbered AC groups with controlled initial fixtures, explicit requests/actions, exact IDs/amounts/times/statuses where defined, and assertions about persisted/private/shared state. Included simultaneous cap writes and Save/report retries, fixed pagination, code-only costs, SLO sample/boundary arithmetic, provider/scorer failure injection and actual Required-check evidence conditions. Official F11 schemas and unresolved integration status mappings remain explicitly conditional rather than invented.
- **Changed:** The user supplied arithmetic, failure-state and simultaneous-request examples and requested observable acceptance criteria for the odd features.
- **Rejected:** Vague acceptance wording without a concrete observable outcome was rejected by the user.
- **How we found the problem:** The previous ACs listed coverage topics without consistently specifying observable outcomes. Compared revised cases with the draft contracts, checked fixture totals and supplied dataset facts, and verified all changes in the six files are confined to Acceptance while AC numbering remains contiguous. No English spec, API contract, assertion in executable tests, validator, implementation, dependency or workflow changed; no application tests or live model/evaluator/CI runs were performed.
- **Evidence:** Local ignored knowledge/Specs/feature-{1,3,5,7,9,11}-*.vi.md files, with 11/10/9/9/8/8 numbered AC groups respectively. Documentation checks passed; no commit, push, PR or merge performed.
- **Led to rules-file line:** none.

## 2026-12-05 — Concise Vietnamese acceptance criteria before English review

- **Tool / model:** Codex.
- **Part of the work:** Acceptance wording for the six odd-numbered feature review drafts.
- **Task given:** Express acceptance as concise observable pass/fail conditions, revising Vietnamese F1/F3/F5/F7/F9/F11 before any English conversion; work on a spec/contract branch.
- **Sources read:** AGENTS.md; current branch/status; the six Vietnamese Acceptance sections and their reviewed contract context; existing specification AI log.
- **What the assistant produced:** Reused docs/odd-features-contract-review, already created for this work. Replaced the 55 long AC groups with short behavior/outcome criteria, retaining exact examples for filters, time boundaries, budgets, conflicts, retries and metrics. Preserved the earlier fixture/procedure details separately in ignored knowledge/test-plans/odd-features-acceptance-details.vi.md as non-authoritative draft test notes. Explicitly distinguished a failed criterion from permission to waive requirements, and kept F11 official-format prerequisites pending.
- **Changed:** The user requested another Vietnamese acceptance revision before English conversion; concise criteria were separated from detailed test-plan notes.
- **Rejected:** None reported for this task.
- **How we found the problem:** The user clarified that the previous wording resembled a test plan rather than feature acceptance. Compared pre/post files to confirm that only Acceptance changed in the six specs, checked contiguous AC identifiers, local links and UTF-8, and verified no task changes in English docs/Specs or docs/contract. No application check, executable test, model call, CI/dependency or implementation change was performed.
- **Evidence:** Local ignored knowledge/Specs files with 11/10/9/9/8/8 criteria, the linked local test-plan notes and branch docs/odd-features-contract-review. No commit, push, PR or merge performed.
- **Led to rules-file line:** none.

## 2026-12-05 — English odd-feature specs and separate operation contracts

- **Tool / model:** Codex.
- **Part of the work:** Replace English F1/F3/F5/F7/F9/F11 specifications with the reviewed structure and concise acceptance criteria; add their referenced English contract drafts.
- **Task given:** Continue on the spec/contract branch, translate the reviewed Vietnamese version into English, replace the six older specs, keep review work open and provide a commit name without automatically committing, pushing or opening a PR.
- **Sources read:** AGENTS.md and AI-PERMISSIONS.md; current branch/status; six Vietnamese review specs and per-operation/shared contract drafts; existing English odd-feature specs, PA2 Places contract and prior review decisions; existing AI log, whose prior uncommitted entries were preserved.
- **What the assistant produced:** Replaced six docs/Specs files with the ten-section template, owner Nhan, dependency/decision sections and 55 concise observable acceptance criteria. Added 24 HTTP-operation and two CLI-command contracts under docs/contract/endpoints, with shared schemas, observability/evaluation rules, a PA2 migration record and an English index. Contracts retain explicit proposals/open questions for cross-feature mappings and official evaluator compatibility. Existing PA2 contract/code/tests and even-feature specs were not rewritten.
- **Changed:** The user requested replacing the older odd-feature English specs with the reviewed version; later explicitly deferred and removed the non-PA2 contract drafts during database review.
- **Rejected:** In later review, the user rejected retaining the non-PA2 draft contract files at this stage; the PA2 files were preserved.
- **How we found the problem:** Verified section order, AC counts, happy-path numbering, unique method/path pairs, response/error status coverage, relative links/anchors, English prose, UTF-8 and whitespace across 37 English documents. Inspection caught PowerShell pipe punctuation substitutions; corrected those before the checks passed. These are document checks, not executable API/agent tests. No application, test, dependency, migration, workflow, branch-protection or deployment change and no live model/evaluator call was made.
- **Evidence:** Working tree on docs/odd-features-contract-review; six docs/Specs/feature-{1,3,5,7,9,11}-*.md files and docs/contract/README.md with 26 operation/command links. Documentation checks passed. No commit, push, PR or merge was performed; no future CI or implementation success is claimed.
- **Led to rules-file line:** none.

## 2026-12-05 - F1 incremental database design and menu-rule alignment

- **Tool / model:** Codex.
- **Part of the work:** Feature-by-feature database design, starting with F1 only.
- **Task given:** Explain each feature's storage needs, accumulate proposed tables/fields in one Markdown document, and resolve or identify decisions and cross-spec inconsistencies before continuing to another feature.
- **Sources read:** AGENTS.md and AI-PERMISSIONS.md; current F1 spec and list/detail/filter contracts, shared API rules and migration proposal; F4 menu contract and related feature integration sections; knowledge/project brief/feature requirements; atp-data-export README and places/menu/matrix structures; current Domain, project references and WebApi catalog configuration; PostgreSQL official constraint/locking documentation.
- **What the assistant produced:** Added docs/database/schema.md with F1 requirements-to-storage mapping, ten proposed table dictionaries, ERD, keys/types/nullability, derived API projections, opening-day/extended-minute examples, read/import transaction boundaries, initial index candidates, decision statuses and future implementation checks. Explicitly separated existing product rules from storage proposals and API schemas from database schemas. Linked the design from F1 and the contract index. Aligned F4 get_menu with the existing PO attraction minimum-one exception without changing the PA2 contract or executable tests.
- **Changed:** In later review, the user requested feature-specific documents and selected a simpler current-catalog design instead of the initial versioned proposal.
- **Rejected:** The user later rejected the unnecessary place-version/history complexity for the fixed-dataset project scope.
- **How we found the problem:** Existing shared schemas describe wire objects rather than persistent tables. Inspection found no DbContext, EF/Npgsql package or migration to treat as implemented storage. Found and corrected the F4 universal 3-8 menu wording using the PO README. Local document verification passed for ten table dictionaries, thirteen sections, relative links and UTF-8; independently checked 150 places, 602 unique menu item IDs, valid place associations, twelve categories and twenty district labels. git diff --check passed. These are documentation/data checks, not executed API/database/CI tests.
- **Evidence:** docs/database/schema.md, docs/Specs/feature-1-places-search-and-details.md, docs/Specs/feature-4-agent-through-seven-tools.md and docs/contract/README.md on docs/odd-features-contract-review. No application/test/dependency/workflow changes, migrations, database operations, live model calls, commit, push or PR were performed for this task. Later features and new storage proposals remain pending review.
- **Led to rules-file line:** none.

## 2026-12-05 - Separate F1 schema and Vietnamese reading version

- **Tool / model:** Codex.
- **Part of the work:** F1 database-design documentation and local learning copy.
- **Task given:** Provide a Vietnamese version, rename schema.md to identify F1, and defer project-wide consolidation until feature reviews are complete.
- **Sources read:** Existing docs/database/schema.md, F1/index references, current specification AI log, Git status and knowledge ignore rule.
- **What the assistant produced:** Renamed the English design to docs/database/schema-f1.md; updated its title/scope and F1/contract-index links to use separate feature reviews before consolidation. Added a Vietnamese reading adaptation in ignored knowledge/database/schema-f1.vi.md, retaining all ten table dictionaries, columns, technical identifiers, thirteen main sections and twelve decision IDs. Prior log entries retain their historical paths; this entry records the rename.
- **Changed:** The user requested the F1-specific filename and Vietnamese version, deferring consolidation until feature reviews; later requested the consolidated design.
- **Rejected:** The initial single cumulative-document framing was replaced at the user's request with feature-specific review documents before consolidation.
- **How we found the problem:** The previous cumulative-document framing differed from the user's preferred feature-by-feature review. Documentation checks passed for the renamed path, section/table/column coverage, matching decision IDs, UTF-8 and local links; git check-ignore confirmed the Vietnamese copy is ignored, and git diff --check passed. No application/database/CI tests ran because this task only changes documentation.
- **Evidence:** docs/database/schema-f1.md, local knowledge/database/schema-f1.vi.md, docs/Specs/feature-1-places-search-and-details.md and docs/contract/README.md. Existing working-tree changes, including .vscode, were preserved. No code, tests, dependencies, migrations, workflow, commit or push were changed/performed for this task.
- **Led to rules-file line:** none.

## 2026-12-05 - F6 cross-feature consistency review

- **Tool / model:** Codex.
- **Part of the work:** Read-only specification review, with this log entry as the only task edit.
- **Task given:** Assess F6 and identify conflicts with the odd-numbered feature specifications before changing behavior.
- **Sources read:** F6 backend-validator specification; F1/F3/F5/F7/F9/F11 specifications; F5 update-draft and F6 Save operation contracts; shared schemas and contract review index; current workflow and F11 rules read in the preceding explanation.
- **What the assistant produced:** Vietnamese review distinguishing aligned owner/retry/budget/atomic-publication rules from unresolved origin/confirmation/content guards, previous-day opening coverage, submitted order/window guards, individual visibility and F9 event integration. Identified incomplete F1 eligibility coverage, an internal hourly-weather ambiguity, broad structural-limit status wording, overlapping access-denial conditions and a forged-field acceptance alternative inconsistent with strict unknown-field rejection. Proposed review directions without selecting new error mappings or rewriting specifications.
- **Changed:** After the review, the user requested aligning F6 and F8 first, deferring contracts and then proceeding to draft database design.
- **Rejected:** None reported for this task.
- **How we found the problem:** Compared explicit F6 rules and acceptance wording with linked operation/shared contracts and odd-feature scenarios. Findings are document-level conflicts or gaps, not observed implementation failures; no application/database/CI tests ran.
- **Evidence:** docs/Specs/feature-6-backend-validator.md, related specs and docs/contract/endpoints/f6-save-schedule.md. Existing working-tree changes were preserved; no spec, contract, code, test, workflow, dependency or migration changed and no commit/push was performed.
- **Led to rules-file line:** none.

## 2026-12-06 - Align F6 and F8 before draft database design

- **Tool / model:** Codex.
- **Part of the work:** Schedule Save and collaborative-editing behavioral specifications.
- **Task given:** Defer separate contracts, align F6/F8 first, then use the specifications as input to draft database design.
- **Sources read:** Current F6/F8 specs, prior cross-feature review and F1/F3/F5/F7/F9/F11 integration context; current Git status and existing AI log.
- **What the assistant produced:** Updated only F6/F8 specs plus this entry. Replaced embedded detailed HTTP examples with behavioral rules while retaining operation identity and existing outcome/limit semantics. Clarified private/working/saved separation, personal visibility, owner-only publication, origin/pin/context guards, exact persisted content, F1 eligibility/carry-over, submitted order and hourly forecast overlap. Aligned monotonic revisions, authorized retry receipts, both Save/edit race orders, source/membership change checks, durable deduplicated event intent and dirty-editor polling recovery. Added seven F6 and six F8 acceptance cases. New storage coordination choices and unresolved mappings remain explicitly reviewable.
- **Changed:** At the user's request, F6/F8 behavior was aligned before database design while separate contract work was deferred.
- **Rejected:** None reported for this task.
- **How we found the problem:** Applied the preceding consistency review, distinguished structural validation from Save-time business validation, and corrected the hard polling-delivery promise. Documentation checks cover AC numbering, links, section placement, UTF-8 and whitespace. These are spec edits, not implemented/tested concurrency, API or database behavior.
- **Evidence:** docs/Specs/feature-6-backend-validator.md and docs/Specs/feature-8-collaborative-schedule-editing.md. Separate contract files and all pre-existing changes were preserved; no code, executable test, dependency, migration, workflow, database operation, commit or push was performed. Physical draft database design is the next step, not completed in this task.
- **Led to rules-file line:** none.

## 2026-12-06 - Simplify the F1 schema for a fixed current catalog

- **Tool / model:** Codex.
- **Part of the work:** English F1 database proposal and local Vietnamese learning copy.
- **Task given:** Adopt a simpler current-place model, simplify other unnecessary F1 storage, and update both language versions.
- **Sources read:** Current English/Vietnamese F1 schemas, F1 Data/spec context, previous F6/F8 review and specification AI log; current Git status.
- **What the assistant produced:** Replaced the ten-table proposal with four tables: places, menu_items, place_photos and catalog_metadata. Merged current details into places, stored seven-day hours/source attribution as validated JSONB, removed historical import/version/issue tables from the design and reduced redundant validity states. Preserved typed linked menu prices, invalid-whole-menu protection, source identity, licensed optional photos and an atomic current manifest. Documented current-only limitations, failed-import rollback, conservative handling of referenced removals and future saved-price evidence responsibilities. Explained that PO supplies one inspected snapshot, not the illustrative A/B historical prices. Separate API contracts remain deferred and unchanged.
- **Changed:** The user selected the simpler current-place model and requested simplifying other F1 storage and updating both English and Vietnamese versions.
- **Rejected:** The user rejected the earlier historical place-version approach as unnecessary for the current project scope; the design was reduced from ten to four tables.
- **How we found the problem:** The user identified version history as unnecessary complexity for the current fixed-dataset project scope. Verified that both documents have four matching table dictionaries and identical column identifiers, seven main sections, valid local links, UTF-8 and balanced fences. git check-ignore confirms the Vietnamese copy remains local; git diff --check passed. No application/database/CI tests ran.
- **Evidence:** docs/database/schema-f1.md and ignored knowledge/database/schema-f1.vi.md. Existing working-tree edits were preserved. No code, executable tests, migrations, dependencies, database operations, workflow, contract edit, commit or push was performed in this task. Schedule snapshots and concrete source-change coordination are explicitly future design work.
- **Led to rules-file line:** none.

## 2026-12-06 - Integrated F2-F9 database review draft

- **Tool / model:** Codex.
- **Part of the work:** Shared storage design for accounts, groups, agent/manual planning, Save/collaboration and observability.
- **Task given:** Expand the interrupted F2-only investigation to all F2-F9 schemas, defer F10 to PA5 and clarify whether F11 needs database storage.
- **Sources read:** AGENTS.md, AI-PERMISSIONS.md, F2-F9 specs including F6/F8 alignment, simplified F1 schema, prior observability rules, supplied project brief/feature notes, current code searches for existing auth/persistence and Git status. No implementation of the proposed storage was found in those searches.
- **What the assistant produced:** docs/database/schema-f2-f9.md and a local Vietnamese explanation in knowledge/database/schema-f2-f9.vi.md, plus docs/database/README.md. Proposed nineteen new shared tables, twenty-three including F1, with columns/types/keys, feature mappings, relationship diagrams, JSON validation boundaries, Save evidence, concurrency/transaction plans, query-index candidates and planned verification. Simplified profile/interests, bounded candidate and itinerary content; reused schedule revisions across F5-F8 and events as durable outbox. F10 remains out of scope and current file-based F11 needs no new application table. Thirteen explicit decisions retain unresolved review-update, participant-change, auth/worker/telemetry/interface questions without silently changing contracts or specs.
- **Changed:** The user expanded the F2-only task to F2-F9, deferred F10 to PA5 and asked whether F11 needs database storage.
- **Rejected:** None reported for this task.
- **How we found the problem:** Compared feature storage responsibilities and removed duplicate draft/profile/visited/candidate storage where bounded JSON or derivation suffices. Documentation checks passed for nineteen matching English/Vietnamese table dictionaries and column lists, ten main sections, thirteen decision IDs, total count with F1, relative links, UTF-8 and balanced fences. git check-ignore confirmed the Vietnamese copy is local; git diff --check passed. An initial oversized shell write was rejected by the Windows command-length limit before execution; the document was then created with apply_patch. No application/database/CI tests or live model/provider calls ran.
- **Evidence:** docs/database/schema-f2-f9.md, docs/database/README.md and ignored knowledge/database/schema-f2-f9.vi.md. Existing working-tree edits were preserved. No code, executable test, migration, dependency, workflow, contract/spec behavior, database operation, commit or push was changed/performed by this task. This is a review draft, not production-readiness or executed concurrency evidence.
- **Led to rules-file line:** none.

## 2026-12-06 - Consolidated initial schema and complete Mermaid ERD

- **Tool / model:** Codex.
- **Part of the work:** Single F1-F9 database design baseline and diagram.
- **Task given:** Consolidate and complete the initial schema design and provide Mermaid diagram code.
- **Sources read:** Existing English/Vietnamese F1 and F2-F9 schema drafts, database index, decision lists and current Git status. Retained all pre-existing work.
- **What the assistant produced:** docs/database/schema.md combining twenty-three table dictionaries, a complete Mermaid ERD, explicit composite-key/uniqueness registry, transaction/privacy plan, actual-column index candidates and unresolved decisions/verification checklist. Added standalone docs/database/schema-erd.mmd and ignored knowledge/database/schema.vi.md; updated the database index to identify the consolidated review baseline. Scope remains F1-F9, F10 deferred and no new F11 application table. Kept per-feature rationale files and did not invent approval of open decisions.
- **Changed:** The user requested one consolidated initial schema and Mermaid diagram code; later requested separate feature views as well.
- **Rejected:** None reported for this task.
- **How we found the problem:** The preceding feature drafts needed one navigable design and an ERD that distinguishes same-schedule composite revision references from globally unique revision numbers. Static checks passed for twenty-three entities, 208 column attributes matching both language dictionaries, thirty-five relationship endpoints, primary-key presence, identical standalone/embedded Mermaid, matching decision IDs, relative links and UTF-8. git check-ignore confirms the Vietnamese file is local; git diff --check passed. A whitespace assumption in the temporary static checker was corrected before rerunning it. Mermaid rendering, migrations, database constraints and application/concurrency behavior were not executed or claimed verified.
- **Evidence:** docs/database/schema.md, docs/database/schema-erd.mmd, docs/database/README.md and ignored knowledge/database/schema.vi.md. No application/test, package, migration, workflow, separate contract/spec behavior, database operation, model call, commit or push changed/performed for this task. This completes the initial documentation artifact, not deployment or production-readiness approval.
- **Led to rules-file line:** none.

## 2026-12-06 - Feature-specific Mermaid database views

- **Tool / model:** Codex.
- **Part of the work:** Readable database diagrams for each feature.
- **Task given:** Add Mermaid diagrams corresponding to individual features.
- **Sources read:** Consolidated schema/ERD, database index, prior F1-F9 feature mappings and current Git status.
- **What the assistant produced:** Nine standalone docs/database/features/f1.mmd through f9.mmd files and an English feature guide with embedded diagrams; a Vietnamese guide in ignored knowledge/database/feature-diagrams.vi.md; navigation links from the database index and consolidated language versions. Each view preserves full baseline column definitions and exact relationships whose endpoints are both visible. Notes explain shared tables, omitted external FK targets, JSON/read dependencies and separate SLO aggregation. No F10 schema or F11 application table was invented.
- **Changed:** The user requested diagrams for each feature; later requested that these be embedded in one English companion document rather than retained as separate files.
- **Rejected:** In later cleanup, the user rejected retaining multiple standalone diagram/helper files and requested only two consolidated English database documents.
- **How we found the problem:** A complete twenty-three-table ERD is difficult to review feature by feature. Static checks passed for nine embedded/source diagrams, exact baseline entity/attribute/relationship subsets, coverage of all twenty-three baseline tables, manual view without agent_runs, local links, UTF-8 and fenced blocks. git check-ignore confirmed the Vietnamese guide remains local; git diff --check passed. Mermaid rendering and application/database tests were not executed.
- **Evidence:** docs/database/features/README.md, nine adjacent f*.mmd files and ignored knowledge/database/feature-diagrams.vi.md. Schema structure, baseline ERD, contracts, specs, code, dependencies, migrations and workflows were not changed by this task; prior working-tree edits were preserved. No commit, push or database/model operation was performed.
- **Led to rules-file line:** none.

## 2026-12-06 - Retain two self-contained English database documents

- **Tool / model:** Codex.
- **Part of the work:** Database documentation consolidation and authorized auxiliary-file removal.
- **Task given:** Keep the two consolidated documents corresponding to the knowledge versions in English under database, and delete the other database files.
- **Sources read:** Existing consolidated schema, feature diagram guide, full and per-feature Mermaid sources, navigation references, current Git status and AI log.
- **What the assistant produced:** Retained docs/database/schema.md and created docs/database/feature-diagrams.md as the only two files in docs/database, embedding the complete ERD and all nine feature diagrams. Preserved all Mermaid source before removing fourteen auxiliary files and their empty features directory as explicitly requested. Updated navigation-only references in F1 spec, contract index and local knowledge copies; repaired heading anchors. Historical log entries remain unchanged. Knowledge learning copies remain local; the deletion scope was docs/database.
- **Changed:** The user requested exactly two English documents corresponding to the consolidated knowledge copies, retained under docs/database with all diagrams embedded.
- **Rejected:** The user requested removal of the remaining auxiliary database files; fourteen files and the empty features directory were removed after source preservation checks.
- **How we found the problem:** The user wanted two self-contained documents instead of duplicated per-feature drafts and external Mermaid files. Verified every auxiliary deletion target resolved inside docs/database, and compared all ten embedded Mermaid blocks with their original source before deletion. Final static checks passed for exactly two remaining files, twenty-three entities, one full/nine feature diagrams, exact entity subsets, relative links/anchors and UTF-8; git diff --check passed. No renderer, application or database tests ran.
- **Evidence:** docs/database/schema.md and docs/database/feature-diagrams.md. No schema behavior, code, executable test, dependency, migration, workflow, database operation, commit or push changed/performed in this task. Existing unrelated working-tree changes were preserved.
- **Led to rules-file line:** none.

## 2026-12-06 - Remove deferred contract drafts and preserve PA2

- **Tool / model:** Codex.
- **Part of the work:** Authorized documentation cleanup while prioritizing database design.
- **Task given:** Remove contract files for a cleaner repository while retaining the two PA2 files.
- **Sources read:** Contract directory contents, PA2/readme/evidence references, six affected feature specs, current database navigation, historical log and Git status.
- **What the assistant produced:** Retained docs/contract/get-places.md and docs/contract/get-places-implementation-plan.md; removed thirty-one deferred endpoint/shared/index/migration/evaluation/observability draft files and the empty endpoints directory. Preserved docs/CONTRACT_IA#3.md outside the cleanup directory. Replaced deleted-file links in F1/F3/F5/F7/F9/F11 Contract sections with explicit deferred-contract notes and plain planned-operation lists, retaining existing feature behavioral requirements. Historical log entries and PA2 evidence remain unchanged.
- **Changed:** The user requested removing the contract drafts for a cleaner repository while retaining the two PA2 files.
- **Rejected:** The thirty-one non-PA2 deferred draft files were removed at the user's request; PA2 contract files and the IA#3 template were preserved.
- **How we found the problem:** The user deferred detailed contracts until after schema review and requested removal. Verified every deletion target resolved under docs/contract before removal. SHA256 checks confirm both PA2 files and IA#3 template remain byte-identical. Static checks passed for exactly two remaining contract files, active spec/database links, UTF-8 and git diff --check; database still contains only its two consolidated documents. No executable tests, CI run or API behavior verification occurred.
- **Evidence:** docs/contract/get-places.md, docs/contract/get-places-implementation-plan.md and working-tree deletions of the thirty-one deferred drafts, with six spec navigation updates. No code/test, package, migration, workflow, branch protection, database/model operation, commit or push changed/performed. Contract reauthoring remains future work; this cleanup does not approve new endpoint behavior.
- **Led to rules-file line:** none.
