# AI Travel Planner — contribution map

Representative implementation commits, not exclusive ownership.

| Area | Contributor | Main commits |
| --- | --- | --- |
| F1 Places | Tran Pham Trong Nhan | [f626c4a](https://github.com/ADWD-AI-Travel-Team/ADWD-AI_Travel_Planner/commit/f626c4a65d8a378c77594637fae25683637a1181) |
| F2 Profile, check-ins and reviews | Le Gia Bao | [a965c43](https://github.com/ADWD-AI-Travel-Team/ADWD-AI_Travel_Planner/commit/a965c437ad8409974b66451090bdf896c4ed5e12), [18a3f35](https://github.com/ADWD-AI-Travel-Team/ADWD-AI_Travel_Planner/commit/18a3f355944d0f19f5d7647b3961879ee1eef811) |
| F3 Groups and budgets | Tran Pham Trong Nhan | [887de22](https://github.com/ADWD-AI-Travel-Team/ADWD-AI_Travel_Planner/commit/887de22cb22bf0646a1affb018c6dfe3640bf6aa) |
| F4 Candidate selection and MCP tools | Tran Pham Trong Nhan | [443bb23](https://github.com/ADWD-AI-Travel-Team/ADWD-AI_Travel_Planner/commit/443bb233e1184603c47682674ac27afe5ff8efac), [c3fcd6b](https://github.com/ADWD-AI-Travel-Team/ADWD-AI_Travel_Planner/commit/c3fcd6b5eaa882d05108f637fdcbaea68975c0fa) |
| F4 Graph 2 itinerary generation | Le Gia Bao | [2bbe4eb](https://github.com/ADWD-AI-Travel-Team/ADWD-AI_Travel_Planner/commit/2bbe4eb2712bc100b39438160b8198fe2248e437) |
| F5 Draft review and persistence | Tran Pham Trong Nhan | [457ab34](https://github.com/ADWD-AI-Travel-Team/ADWD-AI_Travel_Planner/commit/457ab34bd053f951ab7dd740a7233667d92a4c86) |
| F5 Read-only itinerary review | Le Gia Bao | [08c4fd4](https://github.com/ADWD-AI-Travel-Team/ADWD-AI_Travel_Planner/commit/08c4fd43786fa48b630b668ac12cc7f2c0a34af8) |
| F6 Schedule validation and Save | Tran Pham Trong Nhan | [1d4c259](https://github.com/ADWD-AI-Travel-Team/ADWD-AI_Travel_Planner/commit/1d4c259827cbdfbe023810b58814266d0d4f9424), [75c9609](https://github.com/ADWD-AI-Travel-Team/ADWD-AI_Travel_Planner/commit/75c96097d1af72f0402d532c222e130139ed0bbc) |
| F7 Manual planning | Tran Pham Trong Nhan | [2907dc1](https://github.com/ADWD-AI-Travel-Team/ADWD-AI_Travel_Planner/commit/2907dc1d98f42c8ad369e719dc630d352843d692) |
| F8 Collaborative working copy | Tran Pham Trong Nhan | [02ac216](https://github.com/ADWD-AI-Travel-Team/ADWD-AI_Travel_Planner/commit/02ac2164e8c902aa8b39dfd24595b212326af760) |
| F9 Reports and observability | Le Gia Bao | [a57a236](https://github.com/ADWD-AI-Travel-Team/ADWD-AI_Travel_Planner/commit/a57a2364e6265d96d98bb73ca386d032e1cb83ea) |
| F10 Posts, promotions and companions | Le Gia Bao | [c180094](https://github.com/ADWD-AI-Travel-Team/ADWD-AI_Travel_Planner/commit/c180094a61f2daa283a46ec11f5bcee9f7763d13), [f6bc158](https://github.com/ADWD-AI-Travel-Team/ADWD-AI_Travel_Planner/commit/f6bc15899da3235f9aea9d71808cae47f8ff4994) |
| F11 CLI and evaluation gate | Tran Pham Trong Nhan | [ad05998](https://github.com/ADWD-AI-Travel-Team/ADWD-AI_Travel_Planner/commit/ad05998480690041e21412972ca9819778d9e369), [0725405](https://github.com/ADWD-AI-Travel-Team/ADWD-AI_Travel_Planner/commit/0725405b7bfe20d3149d31a24858fcced214d986) |
| Group pin and private draft discard | Tran Pham Trong Nhan | [3656867](https://github.com/ADWD-AI-Travel-Team/ADWD-AI_Travel_Planner/commit/3656867387c0dd1371ec8ff6734fa4e18ef41ad1) |

| Beyond the brief | Where to see it | Contract test |
| --- | --- | --- |
| Pin or unpin a saved group plan, distinct from candidate pinning | Group details → Saved plans → Pin this plan / Unpin | [Pin_is_idempotent_and_supports_unpin_and_stale_revision](tests/AITravelPlanner.ContractTests/GroupPlanManagementHttpContractTests.cs#L103) |
| Discard an owner-only private draft without deleting saved history | My Plans → Discard draft | [Private_draft_archive_requires_owner_and_is_idempotent](tests/AITravelPlanner.ContractTests/GroupPlanManagementHttpContractTests.cs#L143), [Archive_rejects_a_saved_group_plan](tests/AITravelPlanner.ContractTests/GroupPlanManagementHttpContractTests.cs#L177) |
