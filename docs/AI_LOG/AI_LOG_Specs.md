# AI-LOG — Feature specifications

## 2026-12-03 — Accounts, profile, and your places specification

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Part of the work:** Feature specification for check-in and personal-place behavior.
- **Task given:** Record the selected requirement that a signed-in member can check in at a catalog place, without implementing it.
- **What the assistant produced:** A draft feature specification in `docs/Specs/feature-2-accounts-profile-your-places.md`. The check-in requirement is defined as a session-owned account action against an eligible catalog place. It includes a server-generated UTC timestamp by default, duplicate handling for one check-in per account/place/UTC day, catalog-not-found behavior, visited-place derivation, and review eligibility after a successful check-in.
- **Changed:** TODO(human)
- **Rejected:** TODO(human)
- **How we found the problem:** The selected requirement is implemented in the specification as a personal data operation rather than a public place operation. This prevents callers from supplying another account's identity and makes repeated check-in requests safe. The specification has not been executed as code or tested.
- **Evidence:** Local specification `docs/Specs/feature-2-accounts-profile-your-places.md`, specifically the **In** scope item “Check in at a catalog place,” the **Check-ins** contract, and acceptance criteria AC6–AC9.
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