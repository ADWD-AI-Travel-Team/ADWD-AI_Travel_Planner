# AI-LOG — Feature specifications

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
- **Changed:** TODO(human)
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
- **Changed:** TODO(human)
- **Rejected:** TODO(human)
- **How we found the problem:** Parsed the supplied JSON locally and compared it with its PO README, which permits attractions with at least one item, defines extended-hour closing times and warns that ticket prices already appear in menu items. F4 currently says get_menu returns 3–8 entries without that exception; this cross-spec issue is reported, not silently changed. No freshness policy or real-world venue verification was invented. No tests, contract, dataset, API code or existing spec was modified.
- **Evidence:** Local atp-data-export/README.md, places.json, menu_items.json and travel_time_matrix.json. SHA256: places.json b2ef9a68dfea5e76dc16f535cecaf60f80e956f94b5debb6eba4499e729c6730; menu_items.json 39614f40b9ee016cd1ba3cf79878c4f6db7780c322bb644f7c0c4f0db355a26c; travel_time_matrix.json 9a00dd2ccc3e06c3c570f0761e1c9503e12f9b0cb90346dfef3d80eb08be7a46. The supplied export is currently untracked; no publication/commit is claimed.
- **Led to rules-file line:** none.

## 2026-12-03 — F1 specification draft after dataset review

- **Tool / model:** Codex.
- **Part of the work:** F1 public catalog search and details specification.
- **Task given:** Follow the PO's minimum-one menu clarification, explain extended opening hours and photo requirements, use supplied coordinates, and write F1 using the reviewed design direction.
- **Sources read:** Repository AGENTS.md; atp-data-export/README.md and the previously inspected JSON export; knowledge/project product brief, final feature table and PA3/PA5 rubrics; existing F2/F4/F6 specifications and PA2 Places contract. Existing specification headings guided the document structure.
- **What the assistant produced:** docs/Specs/feature-1-places-search-and-details.md, a draft for team review covering anonymous browse/detail/filter routes, source string IDs, dataset filters, stable pagination, browse versus planning eligibility, minimum-one menu/ticket handling, midnight carry-over, source coordinates, photo gaps, error responses and acceptance criteria. The proposed breaking API transition explicitly requires a later contract revision before tests/code changes. Clarified safe representation of an unusable menu rather than exposing invalid prices or treating a partial menu as valid.
- **Changed:** TODO(human)
- **Rejected:** TODO(human)
- **How we found the problem:** Compared the PO README with the brief/rubrics and current specifications. Recorded the F4 universal 3–8 menu wording as a cross-spec follow-up, kept F6's same-day stop rule separate, and left actual venue photos as an open delivery item. Reviewed the document for heading consistency, eligibility/response consistency and fixed-date overnight examples. No API, contract, existing specification, dataset or test was modified; no executable quality checks were run for this documentation-only change.
- **Evidence:** Local docs/Specs/feature-1-places-search-and-details.md on spec/feat-1; source photo requirements in knowledge/project/ai-travel-planner-brief.vi.md section 4.1 and knowledge/project/pa5-rubric.vi.md criterion 2. No commit or PR has been created for this task.
- **Led to rules-file line:** none.

## 2026-12-03 — F3 requirements review before drafting

- **Tool / model:** Codex.
- **Part of the work:** F3 groups, invitations and spending caps specification preparation.
- **Task given:** Move to the next odd-numbered feature after the F1 pull request, continuing the explain-and-review workflow before writing a specification.
- **Sources read:** AGENTS.md; knowledge/project/ai-travel-planner-brief.vi.md sections 3 and 4.4; knowledge/project/final-project.vi.md F3/P1; knowledge/project/pa3-rubric.vi.md criteria 1 and 4; relevant F2 authentication, F4 session/group context, F6 budget validation and F8 membership sections. Inspected the current source/test file inventory and git status.
- **What the assistant produced:** Created local branch spec/feat-3 from the clean current main. Explained the required invite-link flow, self-only cap editing and separate group-total/lowest-member-cap constraints. Presented proposed owner permissions, unset-cap handling, active-group selection and invitation behavior for human review. No F3 specification has been written yet.
- **Changed:** TODO(human)
- **Rejected:** TODO(human)
- **How we found the problem:** The sources require a usable invitation link and self-only member caps but leave several group lifecycle and permission choices to the team. F4 already requires a server-held active-group context, while F6 requires current membership and budget data at Save. Distinguished these existing design dependencies from proposed F3 choices. No implementation, test, contract, dependency or CI changes; no executable checks run.
- **Evidence:** Local branch spec/feat-3 and the source/specification paths above. No commit, push or PR was performed for this task; the user's F1 PR state was not independently verified.
- **Led to rules-file line:** none.

## 2026-12-03 — F3 groups, invitations and budgets specification

- **Tool / model:** Codex.
- **Part of the work:** Feature F3 specification after human approval of the proposed design.
- **Task given:** Write the F3 specification using the approved choices and provide an English commit name.
- **Sources read:** AGENTS.md; existing specification structure; F2 authentication/CSRF conventions; F4 authenticated active-group context; F6 budget validation and the brief/final/PA3 requirements reviewed during F3 preparation.
- **What the assistant produced:** docs/Specs/feature-3-groups-invitations-and-budgets.md, covering group creation/list/detail, creator-only total changes, self-only cap updates, nullable initial caps, reusable seven-day invitations, explicit acceptance/revocation, active-session group selection, concurrent updates, Problem Details errors and ten acceptance sections. Distinguished approved product choices from proposed API/numeric/token details. Recorded the F4 pre-run not-ready error as a cross-spec follow-up rather than silently editing that specification.
- **Changed:** TODO(human)
- **Rejected:** TODO(human)
- **How we found the problem:** Reviewed the draft against the approved F3 decisions and F2/F4/F6 boundaries. Checked that creator permissions cannot override personal caps, unset differs from zero, group total differs from the sum of caps, retries cannot duplicate memberships, and invitation/budget changes never publish private drafts. Documentation review only; no executable quality checks or HTTP tests were run.
- **Evidence:** Local docs/Specs/feature-3-groups-invitations-and-budgets.md on spec/feat-3. No commit, push, PR, API implementation, database migration, existing specification or test change was made by the assistant for this task.
- **Led to rules-file line:** none.

## 2026-12-03 — F5 confirmation and Save requirements review

- **Tool / model:** Codex.
- **Part of the work:** F5 specification preparation before human design review.
- **Task given:** Move to feature F5 using the established explain-and-review workflow.
- **Sources read:** AGENTS.md; knowledge/project/ai-travel-planner-brief.vi.md section 3; knowledge/project/pa3-rubric.vi.md criteria 3 and 4; knowledge/project/final-project.vi.md F5/R3/H1/H2; F4 agent confirmation/run routes, F6 Save contract and F8 pre-Save privacy boundaries.
- **What the assistant produced:** Created spec/feat-5 from the clean current spec/feat-3 at ebb6fd4, preserving the committed F3 specification. Explained the two human gates, private ownership and reuse of F4/F6 routes. Identified draft identity/revision handoff, private-edit persistence, pin feasibility and intentional manual removal as decisions to review before drafting F5.
- **Changed:** TODO(human)
- **Rejected:** TODO(human)
- **How we found the problem:** Compared candidate confirmation and generation in F4 with F6's persisted schedule/revision requirement and F8's saved-only collaborative access. No F5 spec, API or test was written. The F3 branch contains a commit ahead of local main; no remote merge state was inferred. No executable checks were run for this requirements review.
- **Evidence:** Local spec/feat-5 branch and the source/specification paths above. No commit, push, merge or branch-protection change was performed.
- **Led to rules-file line:** none.

## 2026-12-03 — F5 human confirmations and private drafts specification

- **Tool / model:** Codex.
- **Part of the work:** Feature F5 specification after human approval of four design proposals.
- **Task given:** Write F5 using the approved private Update draft action, explicit impossible-pin handling, acknowledged owner removal of pins and review/edit of limit-warning drafts; provide an English commit name.
- **Sources read:** AGENTS.md; F4 candidate confirmation, schema/reference guarantees, run results and execution limits; F6 Save request, revisions, validation, persistence and visibility; F8 saved-only collaboration boundary; brief/PA3/final requirements examined during F5 preparation.
- **What the assistant produced:** docs/Specs/feature-5-human-confirmations-and-private-drafts.md with the two gates, private read/update routes, run-to-schedule identity handoff, revision checks, pin-removal acknowledgment, per-person spending review, warning semantics, retry/publication rules, error catalog and nine acceptance sections. Reused F4 confirmation and F6 Save rather than proposing duplicate generation/publication endpoints. Marked additive F4 handoff fields and F6 lifecycle/content guards as contract reconciliation work before implementation.
- **Changed:** TODO(human)
- **Rejected:** TODO(human)
- **How we found the problem:** Compared the approved interaction with F4's runId result and F6's scheduleId/revision Save requirements. Reviewed private-versus-saved storage, owner-only access including group creators, selection guarantees, limit handling and duplicate Save behavior. Documentation only; no API, existing specification, contract, assertion, dependency or database change and no executable tests were run.
- **Evidence:** Local docs/Specs/feature-5-human-confirmations-and-private-drafts.md on spec/feat-5. No commit, push, merge or PR was performed by the assistant for this task.
- **Led to rules-file line:** none.

## 2026-12-03 — F7 manual planning requirements review

- **Tool / model:** Codex.
- **Part of the work:** F7 specification preparation before human design review.
- **Task given:** Move to the manual-planning feature using the established explain-and-review workflow.
- **Sources read:** AGENTS.md; knowledge/project/ai-travel-planner-brief.vi.md manual-mode requirement; knowledge/project/final-project.vi.md F7; knowledge/project/pa5-rubric.vi.md criteria 2 and 4; F1 planning eligibility, F5 private draft lifecycle, F6 schedule shape/Save and F8 saved-only collaboration.
- **What the assistant produced:** Created spec/feat-7 from clean spec/feat-5 at 33008e5. Explained manual selection, drag/drop, menu allocations, shared backend validation and system-event timing for the later agent/manual comparison. Proposed scope and interaction decisions for review before writing the F7 specification.
- **Changed:** TODO(human)
- **Rejected:** TODO(human)
- **How we found the problem:** F5 currently assumes an agent run, confirmed candidate set and nonempty F6-shaped drafts. Manual creation needs an explicit mode-aware lifecycle, no fabricated run/confirmation, and a decision about incomplete private drafts. Identified this cross-spec integration work without editing F5/F6 or weakening Save. No executable checks or implementation work performed.
- **Evidence:** Local spec/feat-7 branch and the source/specification paths above. The branch includes committed F3/F5 work ahead of local main; no remote merge state was claimed. No commit, push, merge, dependency or protection changes performed.
- **Led to rules-file line:** none.

## 2026-12-03 — F7 manual planning specification

- **Tool / model:** Codex.
- **Part of the work:** Feature F7 specification after human approval of the four proposed choices.
- **Task given:** Write F7 for individual/group manual planning, drag/drop without automatic time changes, explicit member allocations and incomplete private drafts; provide an English commit name.
- **Sources read:** AGENTS.md; F1/F3/F5/F6/F8 integration boundaries reviewed during preparation; F6 request shape and Save statuses; knowledge/project/pa5-rubric.vi.md criterion 4 system-event measurement requirements; existing specification structure and AI log.
- **What the assistant produced:** docs/Specs/feature-7-manual-planning.md covering manual creation, shared private-draft route extensions, incomplete persistence, member item quantities, source eligibility, costs, reorder behavior, final F6 Save and nine acceptance sections. Specified measurement requirements without claiming an experiment. Explicitly identified contract reconciliation for manual origin/null runId, incomplete schemas, final context guards and later F9 event ingestion.
- **Changed:** TODO(human)
- **Rejected:** TODO(human)
- **How we found the problem:** Compared manual creation from empty content with F5's agent-derived complete draft and F6's complete-only Save. Kept incomplete data private, retained all final V1–V5 requirements, distinguished partial cost estimates from successful budget validation, and reviewed no-model/ownership/retry boundaries. No API, existing spec, test, dependency, dataset or database change; executable checks were not run for this documentation task.
- **Evidence:** Local docs/Specs/feature-7-manual-planning.md on spec/feat-7. No commit, push, merge, PR or deployment/measurement was performed by the assistant.
- **Led to rules-file line:** none.

## 2026-12-03 — F9 problem reporting and observability review

- **Tool / model:** Codex.
- **Part of the work:** Feature F9 specification preparation before human design review.
- **Task given:** Continue to F9 using the established explain-and-review workflow.
- **Sources read:** AGENTS.md; knowledge/project/ai-travel-planner-brief.vi.md section 4.8; knowledge/project/final-project.vi.md F9/R5; knowledge/project/pa5-rubric.vi.md criteria 2, 3 and 4; F4 run log/privacy and F7 measurement hooks; current WebApi project references and logging configuration; specification inventory and AI log.
- **What the assistant produced:** Created spec/feat-9 from clean spec/feat-7 at b402650. Explained stop reports, correlated structured logs, nested traces, dashboard metrics, SLO/alert evidence and integration with manual timing. Proposed report scope/privacy, no automatic catalog corrections, restricted operational access and an active-time SLO for review before drafting.
- **Changed:** TODO(human)
- **Rejected:** TODO(human)
- **How we found the problem:** Existing specs require per-run records and timing hooks but no F9 spec exists. The inspected WebApi has basic logging configuration without an observability package reference; this is not claimed as a completed telemetry system. Distinguished access to shared schedule/report context from owner/operations-only raw run logs, and manual planning sessions from agent run IDs. No executable checks, feature implementation, dependency or CI changes performed.
- **Evidence:** Local spec/feat-9 branch, src/WebApi/AITravelPlanner.WebApi.csproj, src/WebApi/appsettings.json and source/spec paths above. No remote PR/merge state was verified; no commit, push or merge performed.
- **Led to rules-file line:** none.

## 2026-12-03 — F9 problem reports and observability specification

- **Tool / model:** Codex.
- **Part of the work:** Feature F9 specification after human approval of the four proposed choices.
- **Task given:** Complete F9 with access-controlled stop reports, no automatic catalog corrections, restricted raw diagnostics and an active-time SLO; provide an English commit name.
- **Sources read:** AGENTS.md; existing spec structure; knowledge/project/pa5-rubric.vi.md criteria 3 and 4; F4 run-log/privacy conventions; F7 system-event timing hooks; brief/final/reporting requirements reviewed during F9 preparation.
- **What the assistant produced:** docs/Specs/feature-9-problem-reports-and-observability.md covering snapshot-based stop reports, visibility, submission deduplication and pagination, correlation IDs, safe structured logs/nested traces, dashboard definitions, known/unknown cost handling, SLO evaluation/alert history, planning-session timing and eight acceptance sections. Explicitly marked integration work and deployment/vendor selection as future work, with no fabricated live evidence.
- **Changed:** TODO(human)
- **Rejected:** TODO(human)
- **How we found the problem:** Reviewed report access against F5 private drafts and F4 owner/operator diagnostics; separated active execution from request-open-to-Save wall time and model-spend caps from trip budgets. Checked retry/event deduplication, missing-data states, exact SLO boundaries and safe source/log handling. Documentation only; no API, existing spec, test, contract, dependency, telemetry service or migration changed and no executable quality checks were run.
- **Evidence:** Local docs/Specs/feature-9-problem-reports-and-observability.md on spec/feat-9. No commit, push, PR, merge, live alert exercise or measurement was performed by the assistant.
- **Led to rules-file line:** none.

## 2026-12-03 — F11 CLI and evaluation gate requirements review

- **Tool / model:** Codex.
- **Part of the work:** Feature F11 specification preparation before human design review.
- **Task given:** Move to F11 using the established explain-and-review workflow.
- **Sources read:** AGENTS.md and AI-PERMISSIONS.md; knowledge/project brief section 6, final F11, PA3 criterion 5 and PA4 criteria 1/2; existing CI workflow, test script, README, specification/file inventory, supplied dataset inventory and AI log.
- **What the assistant produced:** Created spec/feat-11 from clean spec/feat-9 at fb53ef4. Explained a shared-agent CLI and fresh-output evaluation gate, distinguishing fake-based tests from real-model assessment runs. Identified missing local evaluator/dev requests/weather inputs and the need to read the published CLI schema/confirmation protocol before asserting compliance. Proposed CLI reuse, a separate evaluation job, fixed supplied-data inputs and fail-visible behavior for review.
- **Changed:** TODO(human)
- **Rejected:** TODO(human)
- **How we found the problem:** The inspected CI has four quality jobs but no evaluation job, and the supplied data folder contains only places, menu and travel matrix files. Searches did not locate travel-eval/eval.mjs or official request schemas in the inspected workspace. Distinguished official evaluator behavior still unknown from team proposals, including thresholds and automated evaluation versus live human confirmation. No official files, code, tests, workflows, dependencies or branch protection were changed; no model was called and no executable quality checks run.
- **Evidence:** Local spec/feat-11 branch, .github/workflows/ci.yml, scripts/check-tests.sh, README.md and atp-data-export inventory. No commit, push, merge or PR performed; no remote publication or CI result claimed.
- **Led to rules-file line:** none.

## 2026-12-03 — F11 agent CLI and evaluation gate specification

- **Tool / model:** Codex.
- **Part of the work:** Feature F11 specification after human approval of the four proposed directions.
- **Task given:** Complete the shared-agent CLI/eval-gate specification and provide an English commit name; mark official formats pending verification rather than inventing compatibility.
- **Sources read:** AGENTS.md; AI log and existing spec conventions; knowledge/project/pa3-rubric.vi.md criterion 5 and knowledge/project/pa4-rubric.vi.md criteria 1/2; previously reviewed brief/final F11, permissions, current four-check CI and dataset inventory. Repeated workspace search did not locate the official evaluator/schema.
- **What the assistant produced:** docs/Specs/feature-11-agent-cli-and-evaluation-gate.md with proposed command interfaces, shared Application hosting, immutable input policy, honest output/counter/cost records, independent real-model evaluation, failure propagation, required-check evidence, repeated runs, container constraints and eight acceptance sections. Marked official serialization/scorer/weather/confirmation details as pending; did not assert guessed schemas or current compatibility. Clarified that grading performance targets are not automatically official pass thresholds.
- **Changed:** TODO(human)
- **Rejected:** TODO(human)
- **How we found the problem:** Compared the existing PA2-style four-check workflow with PA3/PA4 requirements for fresh real-model output and the missing local evaluator/weather bundle. Reviewed output isolation, secrets/fork handling, complete-request coverage, no production publication and fake-versus-live evidence boundaries. No script, workflow, existing spec, test, dependency, dataset or protection change; no executable quality checks or model calls were run.
- **Evidence:** Local docs/Specs/feature-11-agent-cli-and-evaluation-gate.md on spec/feat-11. No commit, push, PR, merge, cost measurement, evaluator execution or CI result performed/claimed by the assistant.
- **Led to rules-file line:** none.
