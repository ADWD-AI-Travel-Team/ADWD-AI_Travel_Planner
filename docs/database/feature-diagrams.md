# Feature-specific database diagrams

Status: derived views of the [consolidated initial schema](schema.md), for review.
These are subsets of one shared database, not nine separate schemas/databases.
Every displayed column and relationship is copied from [the complete ERD](schema.md#2-complete-mermaid-erd).
Open decisions and all composite/UQ/CHECK details remain in the consolidated document.

Full columns are retained for each selected table. Relations whose other endpoint
is outside a view are omitted, even when an FK column remains visible. This does
not remove that FK from the full design. Logical read/aggregation dependencies
without a declared FK are explained in prose, not invented as relationship lines.

F10 is deferred to PA5; F11 currently uses files and adds no application table.
No migration, live database or rendered-layout verification is claimed here.

| Feature | Embedded diagram |
| --- | --- |
| F1 - Place search and details | [F1 diagram](#f1---place-search-and-details) |
| F2 - Identity user, profile and personal places | [F2 diagram](#f2---identity-user-profile-and-personal-places) |
| F3 - Groups, invitations and budgets | [F3 diagram](#f3---groups-invitations-and-budgets) |
| F4 - Agent execution and confirmation | [F4 diagram](#f4---agent-execution-and-confirmation) |
| F5 - Private drafts, review and Save | [F5 diagram](#f5---private-drafts-review-and-save) |
| F6 - Final validation and atomic Save | [F6 diagram](#f6---final-validation-and-atomic-save) |
| F7 - Manual itinerary planning | [F7 diagram](#f7---manual-itinerary-planning) |
| F8 - Collaborative working-copy editing | [F8 diagram](#f8---collaborative-working-copy-editing) |
| F9 - Reports, observability and alerts | [F9 diagram](#f9---reports-observability-and-alerts) |

## F1 - Place search and details

Focus: places, menu_items, place_photos.

The single PO dataset is stored in places and menu_items; optional licensed photos
use place_photos. Hours/sources are validated JSON inside places. There is no
catalog metadata/history table.

Copy the Mermaid block below; all source is embedded in this document.

```mermaid
erDiagram
    places {
        uuid id PK "required"
        text name "required"
        text name_en "nullable"
        text category_code "required"
        text category_label "required"
        text district_name "required"
        text address "required"
        text description "required"
        numeric latitude "required"
        numeric longitude "required"
        text coordinate_precision "required"
        smallint price_level "nullable"
        bigint ticket_price_vnd "nullable"
        text indoor_outdoor "nullable"
        integer typical_duration_min "nullable"
        jsonb opening_hours "nullable"
        text opening_hours_note "nullable"
        text_array interests "required"
        jsonb sources "required"
        text publication_state "required"
        boolean planning_restricted "required"
        text menu_data_state "required"
        text source_place_id UQ "required"
        timestamptz created_at "required"
        timestamptz updated_at "nullable"
        timestamptz deleted_at "nullable"
    }
    menu_items {
        uuid id PK "required"
        uuid place_id FK "required"
        text name "required"
        text kind "required"
        bigint price_vnd "required"
        text source_item_id "required"
        timestamptz created_at "required"
        timestamptz updated_at "nullable"
        timestamptz deleted_at "nullable"
    }
    place_photos {
        uuid id PK "required"
        uuid place_id FK "required"
        text url "required"
        text alt_text "required"
        text source_url "required"
        text license "required"
        text attribution "required"
        integer display_order "required"
        timestamptz created_at "required"
        timestamptz updated_at "nullable"
        timestamptz deleted_at "nullable"
    }
    places ||--o{ menu_items : contains
    places ||--o{ place_photos : has
```

## F2 - Identity user, profile and personal places

Focus: AspNetUsers, sessions, want_to_go, check_ins, reviews.

Profile/interests are fields on the Identity user; there is no separate accounts
table. The visited map is derived from check-ins. Review requires a prior check-in
by application validation, not an invented direct FK. sessions.active_group_id
points to groups outside this view.

Copy the Mermaid block below; all source is embedded in this document.

```mermaid
erDiagram
    AspNetUsers {
        uuid id PK "required"
        text normalized_email "required"
        text password_hash "required"
        text display_name "required"
        text status "required"
        jsonb interests "required"
        boolean diagnostics_access "required"
        timestamptz created_at "required"
        timestamptz updated_at "required"
    }
    sessions {
        uuid id PK "required"
        uuid account_id FK "required"
        bytea token_hash "required"
        timestamptz created_at "required"
        timestamptz expires_at "required"
        timestamptz revoked_at "nullable"
        uuid active_group_id FK "nullable"
        timestamptz updated_at "nullable"
        timestamptz deleted_at "nullable"
    }
    want_to_go {
        uuid id PK "required"
        uuid account_id FK "required"
        uuid place_id FK "required"
        timestamptz saved_at "required"
        timestamptz created_at "required"
        timestamptz updated_at "nullable"
        timestamptz deleted_at "nullable"
    }
    check_ins {
        uuid id PK "required"
        uuid account_id FK "required"
        uuid place_id FK "required"
        timestamptz checked_in_at "required"
        date local_date "required"
        timestamptz created_at "required"
        timestamptz updated_at "nullable"
        timestamptz deleted_at "nullable"
    }
    reviews {
        uuid id PK "required"
        uuid account_id FK "required"
        uuid place_id FK "required"
        smallint rating "required"
        integer revision "required"
        timestamptz created_at "required"
        timestamptz updated_at "required"
        timestamptz deleted_at "nullable"
    }
    places {
        uuid id PK "required"
        text name "required"
        text name_en "nullable"
        text category_code "required"
        text category_label "required"
        text district_name "required"
        text address "required"
        text description "required"
        numeric latitude "required"
        numeric longitude "required"
        text coordinate_precision "required"
        smallint price_level "nullable"
        bigint ticket_price_vnd "nullable"
        text indoor_outdoor "nullable"
        integer typical_duration_min "nullable"
        jsonb opening_hours "nullable"
        text opening_hours_note "nullable"
        text_array interests "required"
        jsonb sources "required"
        text publication_state "required"
        boolean planning_restricted "required"
        text menu_data_state "required"
        text source_place_id UQ "required"
        timestamptz created_at "required"
        timestamptz updated_at "nullable"
        timestamptz deleted_at "nullable"
    }
    AspNetUsers ||--o{ sessions : authenticates
    AspNetUsers ||--o{ want_to_go : owns
    places ||--o{ want_to_go : saved_place
    AspNetUsers ||--o{ check_ins : checks_in
    places ||--o{ check_ins : visited_place
    AspNetUsers ||--o{ reviews : rates
    places ||--o{ reviews : rated_place
```

## F3 - Groups, invitations and budgets

Focus: groups, group_memberships, group_invitations, group_mutation_receipts.

Creator also being a member requires an atomic creation transaction. Role/readiness/minimum cap are derived. Active group is a session choice, not authorization. Mutation receipts are scoped to the authenticated account and retain encrypted responses for 24 hours; their encryption key is held outside the database.

Copy the Mermaid block below; all source is embedded in this document.

```mermaid
erDiagram
    AspNetUsers {
        uuid id PK "required"
        text normalized_email "required"
        text password_hash "required"
        text display_name "required"
        text status "required"
        jsonb interests "required"
        boolean diagnostics_access "required"
        timestamptz created_at "required"
        timestamptz updated_at "required"
    }
    sessions {
        uuid id PK "required"
        uuid account_id FK "required"
        bytea token_hash "required"
        timestamptz created_at "required"
        timestamptz expires_at "required"
        timestamptz revoked_at "nullable"
        uuid active_group_id FK "nullable"
        timestamptz updated_at "nullable"
        timestamptz deleted_at "nullable"
    }
    groups {
        uuid group_id PK "required"
        uuid creator_account_id FK "required"
        text name "required"
        bigint total_budget_vnd "nullable"
        bigint revision "required"
        timestamptz created_at "required"
    }
    group_memberships {
        uuid group_id PK,FK "required"
        uuid account_id PK,FK "required"
        bigint cap_vnd "nullable"
        timestamptz joined_at "required"
    }
    group_invitations {
        uuid invitation_id PK "required"
        uuid group_id FK "required"
        bytea token_hash "required"
        timestamptz created_at "required"
        timestamptz expires_at "required"
        timestamptz revoked_at "nullable"
    }
    group_mutation_receipts {
        uuid receipt_id PK "required"
        uuid account_id FK "required"
        text operation_scope "required"
        uuid idempotency_key "required"
        bytea request_fingerprint "required"
        smallint response_status "required"
        bytea response_body_ciphertext "required"
        timestamptz created_at "required"
        timestamptz expires_at "required"
    }
    AspNetUsers ||--o{ sessions : authenticates
    groups |o--o{ sessions : active_selection
    AspNetUsers ||--o{ groups : creates
    groups ||--|{ group_memberships : has_members
    AspNetUsers ||--o{ group_memberships : joins
    groups ||--o{ group_invitations : invites
    AspNetUsers ||--o{ group_mutation_receipts : owns_receipts
```

## F4 - Agent execution and confirmation

Focus: planning context and agent_runs; shared execution_steps/planning_events.

The search candidate pool, scored candidate proposal, and confirmation live in agent_runs JSON. Drafts use the same schedule identity as later features. Alias/source/counter validation is Application logic. External catalog/file/provider data is read through tools; JSON references are not new FKs.

Copy the Mermaid block below; all source is embedded in this document.

```mermaid
erDiagram
    AspNetUsers {
        uuid id PK "required"
        text normalized_email "required"
        text password_hash "required"
        text display_name "required"
        text status "required"
        jsonb interests "required"
        boolean diagnostics_access "required"
        timestamptz created_at "required"
        timestamptz updated_at "required"
    }
    groups {
        uuid group_id PK "required"
        uuid creator_account_id FK "required"
        text name "required"
        bigint total_budget_vnd "nullable"
        bigint revision "required"
        timestamptz created_at "required"
    }
    planning_sessions {
        uuid planning_session_id PK "required"
        uuid owner_account_id FK "required"
        text creation_mode "required"
        text budget_mode "required"
        uuid group_id FK "nullable"
        bigint personal_budget_vnd "nullable"
        jsonb dates "required"
        time daily_start "required"
        time daily_end "required"
        text starting_place_id "required"
        uuid client_submission_id "required"
        text creation_fingerprint "required"
        text comparison_request_key "nullable"
        timestamptz opened_at "required"
        timestamptz first_saved_at "nullable"
    }
    planning_members {
        uuid planning_session_id PK,FK "required"
        uuid account_id PK,FK "required"
        text traveler_alias "required"
        jsonb profile_snapshot "required"
        bigint initial_cap_vnd "nullable"
    }
    agent_runs {
        uuid run_id PK "required"
        uuid planning_session_id FK "required"
        text state "required"
        jsonb candidate_pool "required"
        jsonb candidates "required"
        jsonb confirmed_selection "nullable"
        timestamptz confirmed_at "nullable"
        smallint tool_calls "required"
        smallint repair_rounds "required"
        bigint active_ms "required"
        timestamptz active_started_at "nullable"
        timestamptz started_at "required"
        timestamptz ended_at "nullable"
        text warning_code "nullable"
        jsonb best_result "nullable"
        jsonb validation_summary "nullable"
        jsonb provider_config "required"
        jsonb source_snapshot "required"
        bigint run_revision "required"
    }
    schedules {
        uuid schedule_id PK,FK "required"
        uuid planning_session_id FK "required"
        bigint current_revision FK "required"
        bigint saved_revision FK "nullable"
        timestamptz created_at "required"
        timestamptz updated_at "required"
    }
    schedule_revisions {
        uuid schedule_id PK,FK "required"
        bigint revision PK "required"
        jsonb days "required"
        jsonb removed_pinned_place_ids "required"
        text content_hash "required"
        uuid edited_by_account_id FK "required"
        timestamptz created_at "required"
        jsonb preview "nullable"
        timestamptz saved_at "nullable"
        jsonb saved_evidence "nullable"
    }
    execution_steps {
        uuid step_id PK "required"
        uuid planning_session_id FK "required"
        uuid run_id FK "nullable"
        bigint sequence "required"
        uuid parent_step_id FK "nullable"
        text kind "required"
        text name "required"
        timestamptz started_at "required"
        timestamptz ended_at "nullable"
        bigint active_ms "nullable"
        text outcome "required"
        boolean schema_valid "nullable"
        jsonb arguments "nullable"
        jsonb result "nullable"
        jsonb usage_cost "nullable"
        text error_code "nullable"
    }
    planning_events {
        uuid event_id PK "required"
        uuid planning_session_id FK "required"
        text event_key "required"
        text event_name "required"
        text level "required"
        text environment "required"
        timestamptz occurred_at "required"
        jsonb payload "required"
        timestamptz delivered_at "nullable"
        integer delivery_attempts "required"
        timestamptz next_attempt_at "nullable"
        text last_error_code "nullable"
    }
    AspNetUsers ||--o{ groups : creates
    AspNetUsers ||--o{ planning_sessions : owns
    groups |o--o{ planning_sessions : bound_group
    planning_sessions ||--|{ planning_members : binds
    AspNetUsers ||--o{ planning_members : mapped_identity
    planning_sessions ||--o| agent_runs : executes
    planning_sessions ||--o| schedules : creates
    schedules ||--|{ schedule_revisions : contains
    AspNetUsers ||--o{ schedule_revisions : edits
    schedule_revisions ||--o| schedules : current_pointer
    schedule_revisions |o--o| schedules : saved_pointer
    planning_sessions ||--o{ planning_events : emits
    planning_sessions ||--o{ execution_steps : traces
    agent_runs |o--o{ execution_steps : optional_run
    execution_steps |o--o{ execution_steps : parent_span
```

## F5 - Private drafts, review and Save

Focus: shared schedules and schedule_revisions; no F5-only draft table.

Never-saved content is owner-only. Agent confirmation is recorded on the run, owner pin-removal acknowledgment on a revision. Save changes only the validated saved pointer; event intent commits with Save.

Copy the Mermaid block below; all source is embedded in this document.

```mermaid
erDiagram
    AspNetUsers {
        uuid id PK "required"
        text normalized_email "required"
        text password_hash "required"
        text display_name "required"
        text status "required"
        jsonb interests "required"
        boolean diagnostics_access "required"
        timestamptz created_at "required"
        timestamptz updated_at "required"
    }
    groups {
        uuid group_id PK "required"
        uuid creator_account_id FK "required"
        text name "required"
        bigint total_budget_vnd "nullable"
        bigint revision "required"
        timestamptz created_at "required"
    }
    planning_sessions {
        uuid planning_session_id PK "required"
        uuid owner_account_id FK "required"
        text creation_mode "required"
        text budget_mode "required"
        uuid group_id FK "nullable"
        bigint personal_budget_vnd "nullable"
        jsonb dates "required"
        time daily_start "required"
        time daily_end "required"
        text starting_place_id "required"
        uuid client_submission_id "required"
        text creation_fingerprint "required"
        text comparison_request_key "nullable"
        timestamptz opened_at "required"
        timestamptz first_saved_at "nullable"
    }
    agent_runs {
        uuid run_id PK "required"
        uuid planning_session_id FK "required"
        text state "required"
        jsonb candidate_pool "required"
        jsonb candidates "required"
        jsonb confirmed_selection "nullable"
        timestamptz confirmed_at "nullable"
        smallint tool_calls "required"
        smallint repair_rounds "required"
        bigint active_ms "required"
        timestamptz active_started_at "nullable"
        timestamptz started_at "required"
        timestamptz ended_at "nullable"
        text warning_code "nullable"
        jsonb best_result "nullable"
        jsonb validation_summary "nullable"
        jsonb provider_config "required"
        jsonb source_snapshot "required"
        bigint run_revision "required"
    }
    schedules {
        uuid schedule_id PK,FK "required"
        uuid planning_session_id FK "required"
        bigint current_revision FK "required"
        bigint saved_revision FK "nullable"
        timestamptz created_at "required"
        timestamptz updated_at "required"
    }
    schedule_revisions {
        uuid schedule_id PK,FK "required"
        bigint revision PK "required"
        jsonb days "required"
        jsonb removed_pinned_place_ids "required"
        text content_hash "required"
        uuid edited_by_account_id FK "required"
        timestamptz created_at "required"
        jsonb preview "nullable"
        timestamptz saved_at "nullable"
        jsonb saved_evidence "nullable"
    }
    planning_events {
        uuid event_id PK "required"
        uuid planning_session_id FK "required"
        text event_key "required"
        text event_name "required"
        text level "required"
        text environment "required"
        timestamptz occurred_at "required"
        jsonb payload "required"
        timestamptz delivered_at "nullable"
        integer delivery_attempts "required"
        timestamptz next_attempt_at "nullable"
        text last_error_code "nullable"
    }
    AspNetUsers ||--o{ groups : creates
    AspNetUsers ||--o{ planning_sessions : owns
    groups |o--o{ planning_sessions : bound_group
    planning_sessions ||--o| agent_runs : executes
    planning_sessions ||--o| schedules : creates
    schedules ||--|{ schedule_revisions : contains
    AspNetUsers ||--o{ schedule_revisions : edits
    schedule_revisions ||--o| schedules : current_pointer
    schedule_revisions |o--o| schedules : saved_pointer
    planning_sessions ||--o{ planning_events : emits
```

## F6 - Final validation and atomic Save

Focus: shared schedule revisions, saved evidence and events; no separate validator table.

Catalog/group/reference inputs feed code validation, not direct SQL FKs from every JSON item. saved_evidence retains used prices and rule inputs. Recheck authorization/source/group/content generations before atomic commit. This view is larger because Save crosses features.

Copy the Mermaid block below; all source is embedded in this document.

```mermaid
erDiagram
    AspNetUsers {
        uuid id PK "required"
        text normalized_email "required"
        text password_hash "required"
        text display_name "required"
        text status "required"
        jsonb interests "required"
        boolean diagnostics_access "required"
        timestamptz created_at "required"
        timestamptz updated_at "required"
    }
    groups {
        uuid group_id PK "required"
        uuid creator_account_id FK "required"
        text name "required"
        bigint total_budget_vnd "nullable"
        bigint revision "required"
        timestamptz created_at "required"
    }
    group_memberships {
        uuid group_id PK,FK "required"
        uuid account_id PK,FK "required"
        bigint cap_vnd "nullable"
        timestamptz joined_at "required"
    }
    planning_sessions {
        uuid planning_session_id PK "required"
        uuid owner_account_id FK "required"
        text creation_mode "required"
        text budget_mode "required"
        uuid group_id FK "nullable"
        bigint personal_budget_vnd "nullable"
        jsonb dates "required"
        time daily_start "required"
        time daily_end "required"
        text starting_place_id "required"
        uuid client_submission_id "required"
        text creation_fingerprint "required"
        text comparison_request_key "nullable"
        timestamptz opened_at "required"
        timestamptz first_saved_at "nullable"
    }
    planning_members {
        uuid planning_session_id PK,FK "required"
        uuid account_id PK,FK "required"
        text traveler_alias "required"
        jsonb profile_snapshot "required"
        bigint initial_cap_vnd "nullable"
    }
    agent_runs {
        uuid run_id PK "required"
        uuid planning_session_id FK "required"
        text state "required"
        jsonb candidate_pool "required"
        jsonb candidates "required"
        jsonb confirmed_selection "nullable"
        timestamptz confirmed_at "nullable"
        smallint tool_calls "required"
        smallint repair_rounds "required"
        bigint active_ms "required"
        timestamptz active_started_at "nullable"
        timestamptz started_at "required"
        timestamptz ended_at "nullable"
        text warning_code "nullable"
        jsonb best_result "nullable"
        jsonb validation_summary "nullable"
        jsonb provider_config "required"
        jsonb source_snapshot "required"
        bigint run_revision "required"
    }
    schedules {
        uuid schedule_id PK,FK "required"
        uuid planning_session_id FK "required"
        bigint current_revision FK "required"
        bigint saved_revision FK "nullable"
        timestamptz created_at "required"
        timestamptz updated_at "required"
    }
    schedule_revisions {
        uuid schedule_id PK,FK "required"
        bigint revision PK "required"
        jsonb days "required"
        jsonb removed_pinned_place_ids "required"
        text content_hash "required"
        uuid edited_by_account_id FK "required"
        timestamptz created_at "required"
        jsonb preview "nullable"
        timestamptz saved_at "nullable"
        jsonb saved_evidence "nullable"
    }
    places {
        uuid id PK "required"
        text name "required"
        text name_en "nullable"
        text category_code "required"
        text category_label "required"
        text district_name "required"
        text address "required"
        text description "required"
        numeric latitude "required"
        numeric longitude "required"
        text coordinate_precision "required"
        smallint price_level "nullable"
        bigint ticket_price_vnd "nullable"
        text indoor_outdoor "nullable"
        integer typical_duration_min "nullable"
        jsonb opening_hours "nullable"
        text opening_hours_note "nullable"
        text_array interests "required"
        jsonb sources "required"
        text publication_state "required"
        boolean planning_restricted "required"
        text menu_data_state "required"
        text source_place_id UQ "required"
        timestamptz created_at "required"
        timestamptz updated_at "nullable"
        timestamptz deleted_at "nullable"
    }
    menu_items {
        uuid id PK "required"
        uuid place_id FK "required"
        text name "required"
        text kind "required"
        bigint price_vnd "required"
        text source_item_id "required"
        timestamptz created_at "required"
        timestamptz updated_at "nullable"
        timestamptz deleted_at "nullable"
    }
    planning_events {
        uuid event_id PK "required"
        uuid planning_session_id FK "required"
        text event_key "required"
        text event_name "required"
        text level "required"
        text environment "required"
        timestamptz occurred_at "required"
        jsonb payload "required"
        timestamptz delivered_at "nullable"
        integer delivery_attempts "required"
        timestamptz next_attempt_at "nullable"
        text last_error_code "nullable"
    }
    execution_steps {
        uuid step_id PK "required"
        uuid planning_session_id FK "required"
        uuid run_id FK "nullable"
        bigint sequence "required"
        uuid parent_step_id FK "nullable"
        text kind "required"
        text name "required"
        timestamptz started_at "required"
        timestamptz ended_at "nullable"
        bigint active_ms "nullable"
        text outcome "required"
        boolean schema_valid "nullable"
        jsonb arguments "nullable"
        jsonb result "nullable"
        jsonb usage_cost "nullable"
        text error_code "nullable"
    }
    places ||--o{ menu_items : contains
    AspNetUsers ||--o{ groups : creates
    groups ||--|{ group_memberships : has_members
    AspNetUsers ||--o{ group_memberships : joins
    AspNetUsers ||--o{ planning_sessions : owns
    groups |o--o{ planning_sessions : bound_group
    planning_sessions ||--|{ planning_members : binds
    AspNetUsers ||--o{ planning_members : mapped_identity
    planning_sessions ||--o| agent_runs : executes
    planning_sessions ||--o| schedules : creates
    schedules ||--|{ schedule_revisions : contains
    AspNetUsers ||--o{ schedule_revisions : edits
    schedule_revisions ||--o| schedules : current_pointer
    schedule_revisions |o--o| schedules : saved_pointer
    planning_sessions ||--o{ planning_events : emits
    planning_sessions ||--o{ execution_steps : traces
    agent_runs |o--o{ execution_steps : optional_run
    execution_steps |o--o{ execution_steps : parent_span
```

## F7 - Manual itinerary planning

Focus: shared planning context and schedule revisions.

Manual mode has no agent_runs row. Partial private days can be persisted; final Save uses the same F6 rules. JSON place/item/member references require validation. No new manual-schedule table.

Copy the Mermaid block below; all source is embedded in this document.

```mermaid
erDiagram
    AspNetUsers {
        uuid id PK "required"
        text normalized_email "required"
        text password_hash "required"
        text display_name "required"
        text status "required"
        jsonb interests "required"
        boolean diagnostics_access "required"
        timestamptz created_at "required"
        timestamptz updated_at "required"
    }
    groups {
        uuid group_id PK "required"
        uuid creator_account_id FK "required"
        text name "required"
        bigint total_budget_vnd "nullable"
        bigint revision "required"
        timestamptz created_at "required"
    }
    planning_sessions {
        uuid planning_session_id PK "required"
        uuid owner_account_id FK "required"
        text creation_mode "required"
        text budget_mode "required"
        uuid group_id FK "nullable"
        bigint personal_budget_vnd "nullable"
        jsonb dates "required"
        time daily_start "required"
        time daily_end "required"
        text starting_place_id "required"
        uuid client_submission_id "required"
        text creation_fingerprint "required"
        text comparison_request_key "nullable"
        timestamptz opened_at "required"
        timestamptz first_saved_at "nullable"
    }
    planning_members {
        uuid planning_session_id PK,FK "required"
        uuid account_id PK,FK "required"
        text traveler_alias "required"
        jsonb profile_snapshot "required"
        bigint initial_cap_vnd "nullable"
    }
    schedules {
        uuid schedule_id PK,FK "required"
        uuid planning_session_id FK "required"
        bigint current_revision FK "required"
        bigint saved_revision FK "nullable"
        timestamptz created_at "required"
        timestamptz updated_at "required"
    }
    schedule_revisions {
        uuid schedule_id PK,FK "required"
        bigint revision PK "required"
        jsonb days "required"
        jsonb removed_pinned_place_ids "required"
        text content_hash "required"
        uuid edited_by_account_id FK "required"
        timestamptz created_at "required"
        jsonb preview "nullable"
        timestamptz saved_at "nullable"
        jsonb saved_evidence "nullable"
    }
    places {
        uuid id PK "required"
        text name "required"
        text name_en "nullable"
        text category_code "required"
        text category_label "required"
        text district_name "required"
        text address "required"
        text description "required"
        numeric latitude "required"
        numeric longitude "required"
        text coordinate_precision "required"
        smallint price_level "nullable"
        bigint ticket_price_vnd "nullable"
        text indoor_outdoor "nullable"
        integer typical_duration_min "nullable"
        jsonb opening_hours "nullable"
        text opening_hours_note "nullable"
        text_array interests "required"
        jsonb sources "required"
        text publication_state "required"
        boolean planning_restricted "required"
        text menu_data_state "required"
        text source_place_id UQ "required"
        timestamptz created_at "required"
        timestamptz updated_at "nullable"
        timestamptz deleted_at "nullable"
    }
    menu_items {
        uuid id PK "required"
        uuid place_id FK "required"
        text name "required"
        text kind "required"
        bigint price_vnd "required"
        text source_item_id "required"
        timestamptz created_at "required"
        timestamptz updated_at "nullable"
        timestamptz deleted_at "nullable"
    }
    planning_events {
        uuid event_id PK "required"
        uuid planning_session_id FK "required"
        text event_key "required"
        text event_name "required"
        text level "required"
        text environment "required"
        timestamptz occurred_at "required"
        jsonb payload "required"
        timestamptz delivered_at "nullable"
        integer delivery_attempts "required"
        timestamptz next_attempt_at "nullable"
        text last_error_code "nullable"
    }
    execution_steps {
        uuid step_id PK "required"
        uuid planning_session_id FK "required"
        uuid run_id FK "nullable"
        bigint sequence "required"
        uuid parent_step_id FK "nullable"
        text kind "required"
        text name "required"
        timestamptz started_at "required"
        timestamptz ended_at "nullable"
        bigint active_ms "nullable"
        text outcome "required"
        boolean schema_valid "nullable"
        jsonb arguments "nullable"
        jsonb result "nullable"
        jsonb usage_cost "nullable"
        text error_code "nullable"
    }
    places ||--o{ menu_items : contains
    AspNetUsers ||--o{ groups : creates
    AspNetUsers ||--o{ planning_sessions : owns
    groups |o--o{ planning_sessions : bound_group
    planning_sessions ||--|{ planning_members : binds
    AspNetUsers ||--o{ planning_members : mapped_identity
    planning_sessions ||--o| schedules : creates
    schedules ||--|{ schedule_revisions : contains
    AspNetUsers ||--o{ schedule_revisions : edits
    schedule_revisions ||--o| schedules : current_pointer
    schedule_revisions |o--o| schedules : saved_pointer
    planning_sessions ||--o{ planning_events : emits
    planning_sessions ||--o{ execution_steps : traces
    execution_steps |o--o{ execution_steps : parent_span
```

## F8 - Collaborative working-copy editing

Focus: schedule_mutations; reuse schedules/revisions and events.

Only saved group schedules enter F8. Members update work; owner publishes through F6. Both pointers reference (schedule_id,revision). Retry receipt and edit commit atomically; the graph alone does not enforce access or expected revision.

Copy the Mermaid block below; all source is embedded in this document.

```mermaid
erDiagram
    AspNetUsers {
        uuid id PK "required"
        text normalized_email "required"
        text password_hash "required"
        text display_name "required"
        text status "required"
        jsonb interests "required"
        boolean diagnostics_access "required"
        timestamptz created_at "required"
        timestamptz updated_at "required"
    }
    groups {
        uuid group_id PK "required"
        uuid creator_account_id FK "required"
        text name "required"
        bigint total_budget_vnd "nullable"
        bigint revision "required"
        timestamptz created_at "required"
    }
    group_memberships {
        uuid group_id PK,FK "required"
        uuid account_id PK,FK "required"
        bigint cap_vnd "nullable"
        timestamptz joined_at "required"
    }
    planning_sessions {
        uuid planning_session_id PK "required"
        uuid owner_account_id FK "required"
        text creation_mode "required"
        text budget_mode "required"
        uuid group_id FK "nullable"
        bigint personal_budget_vnd "nullable"
        jsonb dates "required"
        time daily_start "required"
        time daily_end "required"
        text starting_place_id "required"
        uuid client_submission_id "required"
        text creation_fingerprint "required"
        text comparison_request_key "nullable"
        timestamptz opened_at "required"
        timestamptz first_saved_at "nullable"
    }
    schedules {
        uuid schedule_id PK,FK "required"
        uuid planning_session_id FK "required"
        bigint current_revision FK "required"
        bigint saved_revision FK "nullable"
        timestamptz created_at "required"
        timestamptz updated_at "required"
    }
    schedule_revisions {
        uuid schedule_id PK,FK "required"
        bigint revision PK "required"
        jsonb days "required"
        jsonb removed_pinned_place_ids "required"
        text content_hash "required"
        uuid edited_by_account_id FK "required"
        timestamptz created_at "required"
        jsonb preview "nullable"
        timestamptz saved_at "nullable"
        jsonb saved_evidence "nullable"
    }
    schedule_mutations {
        uuid schedule_id PK,FK "required"
        uuid actor_account_id PK,FK "required"
        uuid mutation_id PK "required"
        bigint expected_revision "required"
        text request_fingerprint "required"
        bigint result_revision FK "required"
        timestamptz created_at "required"
    }
    planning_events {
        uuid event_id PK "required"
        uuid planning_session_id FK "required"
        text event_key "required"
        text event_name "required"
        text level "required"
        text environment "required"
        timestamptz occurred_at "required"
        jsonb payload "required"
        timestamptz delivered_at "nullable"
        integer delivery_attempts "required"
        timestamptz next_attempt_at "nullable"
        text last_error_code "nullable"
    }
    AspNetUsers ||--o{ groups : creates
    groups ||--|{ group_memberships : has_members
    AspNetUsers ||--o{ group_memberships : joins
    AspNetUsers ||--o{ planning_sessions : owns
    groups |o--o{ planning_sessions : bound_group
    planning_sessions ||--o| schedules : creates
    schedules ||--|{ schedule_revisions : contains
    AspNetUsers ||--o{ schedule_revisions : edits
    schedule_revisions ||--o| schedules : current_pointer
    schedule_revisions |o--o| schedules : saved_pointer
    schedules ||--o{ schedule_mutations : deduplicates
    AspNetUsers ||--o{ schedule_mutations : submits
    schedule_revisions ||--o{ schedule_mutations : applied_revision
    planning_sessions ||--o{ planning_events : emits
```

## F9 - Reports, observability and alerts

Focus: problem_reports, planning_events, execution_steps, slo_evaluations, alert_deliveries.

Report scope is fixed and never grants raw-log access. Events also serve as outbox. SLO windows aggregate ended runs/steps but have no per-run FK list; alert delivery references its evaluation. Disconnected SLO nodes reflect this aggregation boundary.

Copy the Mermaid block below; all source is embedded in this document.

```mermaid
erDiagram
    AspNetUsers {
        uuid id PK "required"
        text normalized_email "required"
        text password_hash "required"
        text display_name "required"
        text status "required"
        jsonb interests "required"
        boolean diagnostics_access "required"
        timestamptz created_at "required"
        timestamptz updated_at "required"
    }
    planning_sessions {
        uuid planning_session_id PK "required"
        uuid owner_account_id FK "required"
        text creation_mode "required"
        text budget_mode "required"
        uuid group_id FK "nullable"
        bigint personal_budget_vnd "nullable"
        jsonb dates "required"
        time daily_start "required"
        time daily_end "required"
        text starting_place_id "required"
        uuid client_submission_id "required"
        text creation_fingerprint "required"
        text comparison_request_key "nullable"
        timestamptz opened_at "required"
        timestamptz first_saved_at "nullable"
    }
    agent_runs {
        uuid run_id PK "required"
        uuid planning_session_id FK "required"
        text state "required"
        jsonb candidate_pool "required"
        jsonb candidates "required"
        jsonb confirmed_selection "nullable"
        timestamptz confirmed_at "nullable"
        smallint tool_calls "required"
        smallint repair_rounds "required"
        bigint active_ms "required"
        timestamptz active_started_at "nullable"
        timestamptz started_at "required"
        timestamptz ended_at "nullable"
        text warning_code "nullable"
        jsonb best_result "nullable"
        jsonb validation_summary "nullable"
        jsonb provider_config "required"
        jsonb source_snapshot "required"
        bigint run_revision "required"
    }
    schedules {
        uuid schedule_id PK,FK "required"
        uuid planning_session_id FK "required"
        bigint current_revision FK "required"
        bigint saved_revision FK "nullable"
        timestamptz created_at "required"
        timestamptz updated_at "required"
    }
    schedule_revisions {
        uuid schedule_id PK,FK "required"
        bigint revision PK "required"
        jsonb days "required"
        jsonb removed_pinned_place_ids "required"
        text content_hash "required"
        uuid edited_by_account_id FK "required"
        timestamptz created_at "required"
        jsonb preview "nullable"
        timestamptz saved_at "nullable"
        jsonb saved_evidence "nullable"
    }
    problem_reports {
        uuid report_id PK "required"
        uuid reporter_account_id FK "required"
        uuid schedule_id FK "required"
        bigint revision FK "required"
        integer day_index "required"
        integer stop_index "required"
        text scope "required"
        text category "required"
        text description "nullable"
        jsonb stop_snapshot "required"
        uuid submission_id "required"
        text request_fingerprint "required"
        timestamptz created_at "required"
    }
    planning_events {
        uuid event_id PK "required"
        uuid planning_session_id FK "required"
        text event_key "required"
        text event_name "required"
        text level "required"
        text environment "required"
        timestamptz occurred_at "required"
        jsonb payload "required"
        timestamptz delivered_at "nullable"
        integer delivery_attempts "required"
        timestamptz next_attempt_at "nullable"
        text last_error_code "nullable"
    }
    execution_steps {
        uuid step_id PK "required"
        uuid planning_session_id FK "required"
        uuid run_id FK "nullable"
        bigint sequence "required"
        uuid parent_step_id FK "nullable"
        text kind "required"
        text name "required"
        timestamptz started_at "required"
        timestamptz ended_at "nullable"
        bigint active_ms "nullable"
        text outcome "required"
        boolean schema_valid "nullable"
        jsonb arguments "nullable"
        jsonb result "nullable"
        jsonb usage_cost "nullable"
        text error_code "nullable"
    }
    slo_evaluations {
        uuid evaluation_id PK "required"
        text environment "required"
        text rule_key "required"
        timestamptz evaluated_at "required"
        timestamptz window_start "required"
        timestamptz window_end "required"
        integer good_count "required"
        integer total_count "required"
        text state "required"
        uuid previous_evaluation_id FK "nullable"
    }
    alert_deliveries {
        uuid alert_delivery_id PK "required"
        uuid evaluation_id FK "required"
        text channel_key "required"
        text transition "required"
        integer attempts "required"
        timestamptz next_attempt_at "nullable"
        timestamptz delivered_at "nullable"
        text last_error_code "nullable"
    }
    AspNetUsers ||--o{ planning_sessions : owns
    planning_sessions ||--o| agent_runs : executes
    planning_sessions ||--o| schedules : creates
    schedules ||--|{ schedule_revisions : contains
    AspNetUsers ||--o{ schedule_revisions : edits
    schedule_revisions ||--o| schedules : current_pointer
    schedule_revisions |o--o| schedules : saved_pointer
    AspNetUsers ||--o{ problem_reports : reports
    schedule_revisions ||--o{ problem_reports : captured_revision
    planning_sessions ||--o{ planning_events : emits
    planning_sessions ||--o{ execution_steps : traces
    agent_runs |o--o{ execution_steps : optional_run
    execution_steps |o--o{ execution_steps : parent_span
    slo_evaluations |o--o{ slo_evaluations : previous_window
    slo_evaluations ||--o{ alert_deliveries : delivers
```
