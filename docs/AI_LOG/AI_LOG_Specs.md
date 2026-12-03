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