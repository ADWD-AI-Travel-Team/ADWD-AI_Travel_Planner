# AI Travel Planner - consolidated initial database schema

Status: consolidated design baseline for team review | Owner: team | Prepared with Nhan

Scope: F1-F9. F10 is deferred to PA5. F11 currently uses files for CLI/evaluation
and introduces no application table. This is the completed initial design artifact,
not approved migrations, deployed storage or proof of executable behavior. Open
product/operational decisions remain explicit below. F1, F2, and F3 API contracts
are documented separately; later feature contracts remain deferred.

This is the single consolidated schema review document for F1-F9. The companion
[feature-diagrams.md](feature-diagrams.md) provides smaller views of the same database.
All Mermaid source is embedded in these two Markdown files; no external diagram
files are needed. Approved schema revisions must update both documents together.
The dictionaries below retain the design rationale and constraints.

## 1. Scope and table inventory

23 proposed application tables, including the configured ASP.NET Core Identity
`AspNetUsers` table but excluding its other framework tables. PostgreSQL + EF Core
remain the intended stack. No database per feature.

| Area | Tables |
| --- | --- |
| F1 current catalog | places, menu_items, place_photos |
| F2 identity/personal data | AspNetUsers, sessions, want_to_go, check_ins, reviews |
| F3 groups | groups, group_memberships, group_invitations, group_mutation_receipts |
| F4/F7/F9 planning context | planning_sessions, planning_members, agent_runs |
| F5-F8 schedules | schedules, schedule_revisions, schedule_mutations |
| F9 reports/operations | problem_reports, planning_events, execution_steps, slo_evaluations, alert_deliveries |

JSONB keeps bounded hours/sources/interests/candidates/itineraries compact; identity,
authorization links, revision pointers and retry keys remain relational. No extra
PlaceCard, visited map, profile, day/stop/item draft, dashboard or outbox tables.
The durable event table is also the outbox. Current F1 does not keep catalog history;
validated schedule evidence retains prices/inputs actually used at Save.

## 2. Complete Mermaid ERD

For smaller views, see [feature-specific F1-F9 diagrams](feature-diagrams.md).
They reuse these exact entities/attributes and show only relations inside each view.

Copy the complete fenced block below into a Mermaid-capable viewer.
The diagram is large: zoom in or inspect the dictionaries below. FK marks on revision
pointers refer to COMPOSITE keys, not revision numbers globally. PK marks together
form the table's composite primary key. UQ/CHECK details are in section 4, not all
encoded as standalone attribute labels. text_array represents PostgreSQL text[].
Relationships depict logical committed states, including creator membership; some
require application transactions.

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
    planning_sessions {
        uuid planning_session_id PK "required"
        uuid owner_account_id FK "required"
        text creation_mode "required"
        uuid group_id FK "required"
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
        jsonb candidates "nullable until proposed"
        jsonb candidate_menu_snapshot "nullable until retrieved"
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
    schedule_mutations {
        uuid schedule_id PK,FK "required"
        uuid actor_account_id PK,FK "required"
        uuid mutation_id PK "required"
        bigint expected_revision "required"
        text request_fingerprint "required"
        bigint result_revision FK "required"
        timestamptz created_at "required"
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
    places ||--o{ menu_items : contains
    places ||--o{ place_photos : has
    AspNetUsers ||--o{ sessions : authenticates
    groups |o--o{ sessions : active_selection
    AspNetUsers ||--o{ want_to_go : owns
    places ||--o{ want_to_go : saved_place
    AspNetUsers ||--o{ check_ins : checks_in
    places ||--o{ check_ins : visited_place
    AspNetUsers ||--o{ reviews : rates
    places ||--o{ reviews : rated_place
    AspNetUsers ||--o{ groups : creates
    groups ||--|{ group_memberships : has_members
    AspNetUsers ||--o{ group_memberships : joins
    groups ||--o{ group_invitations : invites
    AspNetUsers ||--o{ group_mutation_receipts : owns_receipts
    AspNetUsers ||--o{ planning_sessions : owns
    groups ||--o{ planning_sessions : bound_group
    planning_sessions ||--|{ planning_members : binds
    AspNetUsers ||--o{ planning_members : mapped_identity
    planning_sessions ||--o| agent_runs : executes
    planning_sessions ||--o| schedules : creates
    schedules ||--|{ schedule_revisions : contains
    AspNetUsers ||--o{ schedule_revisions : edits
    schedule_revisions ||--o| schedules : current_pointer
    schedule_revisions |o--o| schedules : saved_pointer
    schedules ||--o{ schedule_mutations : deduplicates
    AspNetUsers ||--o{ schedule_mutations : submits
    schedule_revisions ||--o{ schedule_mutations : applied_revision
    AspNetUsers ||--o{ problem_reports : reports
    schedule_revisions ||--o{ problem_reports : captured_revision
    planning_sessions ||--o{ planning_events : emits
    planning_sessions ||--o{ execution_steps : traces
    agent_runs |o--o{ execution_steps : optional_run
    execution_steps |o--o{ execution_steps : parent_span
    slo_evaluations |o--o{ slo_evaluations : previous_window
    slo_evaluations ||--o{ alert_deliveries : delivers
```

## 3. Complete table dictionaries

`?` means nullable; unmarked fields are NOT NULL. Source place/item IDs are text;
application IDs uuid. Money is integer VND; instants timestamptz. JSON references
require explicit Application validation and do not provide database FK enforcement.

### 3.1 places

| Column | Type | Meaning / constraint |
| --- | --- | --- |
| id | uuid PK | Application identity from `BaseEntity` |
| source_place_id | text UQ | Exact nonempty source ID, e.g. p001 |
| name | text | Nonempty Vietnamese name |
| name_en | text? | Optional English name |
| category_code | text | Supported source code |
| category_label | text | Matching source display label |
| district_name | text | Source legacy district label |
| address | text | Nonempty source address |
| description | text | Required display description |
| latitude | numeric | Source latitude, -90..90; no forced decimal scale |
| longitude | numeric | Source longitude, -180..180; no forced decimal scale |
| coordinate_precision | text | poi / street |
| price_level | smallint? | 1..4, otherwise unavailable |
| ticket_price_vnd | bigint? | >=0, null when missing/invalid |
| indoor_outdoor | text? | indoor / outdoor, null when missing/invalid |
| typical_duration_min | integer? | Positive advisory duration |
| opening_hours | jsonb? | Valid seven-key mon..sun source schedule, null when missing/invalid |
| opening_hours_note | text? | Optional advisory source note |
| interests | text[] | Source tags; empty array allowed |
| sources | jsonb | Nonempty source objects: url and covers array |
| publication_state | text | published / draft / private / inactive; F1 excludes inactive from public results |
| planning_restricted | boolean | Default false; can only narrow eligibility |
| menu_data_state | text | valid / missing / invalid |
| created_at | timestamptz | `BaseEntity` creation time |
| updated_at | timestamptz? | `BaseEntity` last-update time |
| deleted_at | timestamptz? | `BaseEntity` soft-delete timestamp |

Publication/restriction/menu state are application metadata, not fabricated PO
fields or proof of independent verification. Only accepted HCMC provenance can
supply public records. No owner_id, user_id, freely editable eligible flag or
historical version row is needed.

The public/catalog identifier remains `source_place_id`; relational FKs use the
internal UUID `id`. This keeps imported source IDs stable without using them as
database primary keys.

Store source schedules such as {"sat":[["17:00","26:00"]],...} with all seven
weekday keys. [] is known closed; null is missing/unusable weekly data, never
implicitly closed. Keep multiple periods and extended closing strings intact.
The importer validates keys, time syntax, ranges, ordering and nonoverlap.
Application time logic converts to minutes: Saturday 17:00-26:00 is 1020..1560;
Sunday 01:00 is minute 1500 relative to Saturday. Use previous-day carry-over
and half-open periods. F1 availability-window search matches any positive
overlap with a weekly opening period and has no product-level maximum window
duration; evaluate the recurring weekly schedule without expanding every date.
F6 still requires complete continuous coverage for each actual stop and must
never bridge a lunch closure.

sources stores the original url/covers structure. At least one usable source is
required for import acceptance; URLs do not guarantee current real-world accuracy.
Raw invalid values belong in sanitized diagnostics, not a trusted typed column.

### 3.2 menu_items

| Column | Type | Meaning / constraint |
| --- | --- | --- |
| id | uuid PK | Application identity from `BaseEntity` |
| source_item_id | text | Exact nonempty source item ID |
| place_id | uuid FK places.id | Correct linked place |
| name | text | Nonempty item name |
| kind | text | ticket / food / drink / service |
| price_vnd | bigint | >=0; includes a free-entry item |
| created_at / updated_at / deleted_at | timestamptz | `BaseEntity` audit fields; updated/deleted nullable |

UQ(source_item_id,place_id) can support future composite references preventing cross-place
allocation; final schedule relations are designed with F5-F8, not invented here.
Use integer code arithmetic for quantities and prices. Admission already included
in selected items is not added again.

PO restaurants/cafes/bars/malls supply 3-8 items; attractions can have one.
Planning needs at least one valid linked item, not a universal minimum of three.
Never pad/truncate/invent items. A malformed item makes menu_data_state invalid;
public menu projection is [] and planning is blocked even if valid child rows
were retained. A truly absent menu uses missing. valid requires at least one
valid child and no malformed source item; the importer checks the whole menu.

### 3.3 place_photos

| Column | Type | Meaning / constraint |
| --- | --- | --- |
| id | uuid PK | Application identity from `BaseEntity` |
| place_id | uuid FK places.id | Linked stable place |
| url | text | HTTP(S), no embedded credentials |
| alt_text | text | Meaningful nonempty description |
| source_url | text | Provenance URL |
| license | text | Nonempty license |
| attribution | text | Nonempty credit |
| display_order | integer | >=0; UQ(place_id,display_order) |
| created_at / updated_at / deleted_at | timestamptz | `BaseEntity` audit fields; updated/deleted nullable |

Separate table supports multiple optional licensed photos without modifying PO
files. No upload/scraper feature is added. No rows means thumbnail null/photos [];
a frontend placeholder is not a stored venue photo and missing photos do not
change eligibility.

### 3.4 AspNetUsers (Identity User)

| Column | Type / rule |
| --- | --- |
| id | uuid PK; `IdentityUser<Guid>` key |
| normalized_email | text UQ; trim + invariant lowercase, 3-254 characters |
| password_hash | text; ASP.NET Core Identity-managed hash, never plaintext |
| display_name | text; trimmed 1-100 characters |
| status | text: active / disabled |
| interests | jsonb default []; ordered {key,displayValue} objects, max 20 |
| diagnostics_access | boolean default false; manually provisioned operations read privilege |
| created_at / updated_at | timestamptz |

There is no separate `accounts` table. Profile and product-specific fields are
stored on the Identity `User`; ASP.NET Core Identity also supplies its standard
authentication columns and related framework tables. The diagram shows only the
application-managed user fields.

Merge profile into the Identity user; no profiles/profile_interests tables or interest CRUD.
Validate keys as trim+invariant lowercase, unique per list, display values 1-64
characters preserving trimmed case/order. Empty clears. Replace only this field
atomically; F2 currently chooses last-committed-wins for interests, not stale
whole-account overwrites. Password validation stays in auth code, hashing in a
reviewed framework implementation. Do not store credentials outside Identity.

### 3.5 sessions

| Column | Type / rule |
| --- | --- |
| id | uuid PK from `BaseEntity` |
| account_id | uuid FK AspNetUsers.id |
| token_hash | bytea UQ; no raw cookie token |
| created_at / expires_at | timestamptz; expiry > creation |
| updated_at / deleted_at | timestamptz?; `BaseEntity` audit fields |
| revoked_at | timestamptz? |
| active_group_id | uuid? FK groups; session selection only |

Check expiry/revocation/account status and live group membership. Cookies are
secure HttpOnly; CSRF uses framework handling, not another credential table.
Logout revokes current session. Timeout/renewal/lookup-hash choice and shared
rate-limiter storage remain auth review work. Registration preserves F2 policy:
if account commits but session creation fails, no cookie; account can sign in.
Unique email resolves races, never merges credentials. No real secrets in docs.

### 3.6 want_to_go

| Column | Type / rule |
| --- | --- |
| id | uuid PK from `BaseEntity` |
| account_id | uuid FK AspNetUsers.id |
| place_id | uuid FK places.id |
| saved_at | timestamptz; server time |
| created_at / updated_at / deleted_at | timestamptz; `BaseEntity` audit fields, updated/deleted nullable |

UQ(account_id,place_id). Duplicate addition conflicts. Cursor index/order:
(account_id,saved_at DESC,place_id ASC); max page 50 per F2.

### 3.7 check_ins

| Column | Type / rule |
| --- | --- |
| id | uuid PK from `BaseEntity` |
| account_id | uuid FK AspNetUsers.id |
| place_id | uuid FK places.id |
| checked_in_at | timestamptz; server clock only |
| local_date | date; derived HCMC day |
| created_at / updated_at / deleted_at | timestamptz; `BaseEntity` audit fields, updated/deleted nullable |

UQ(account_id,place_id,local_date). Same-day retries/races return one committed
record; another day can add another. No GPS verification or backdating implied.

### 3.8 reviews

| Column | Type / rule |
| --- | --- |
| id | uuid PK from `BaseEntity` |
| account_id | uuid FK AspNetUsers.id |
| place_id | uuid FK places.id |
| rating | smallint CHECK 1..5 |
| revision | integer >0; optimistic-update proposal |
| created_at | timestamptz |
| updated_at / deleted_at | timestamptz?; `BaseEntity` audit fields |

UQ(account_id,place_id). Application checks a committed check-in for that pair in
the rating transaction; FK alone does not enforce this prerequisite. No check-in
deletion flow enabled. Rating only, not review text/moderation. Exact unchanged
rating is a no-op. Changed-update concurrency is unresolved in F2; the revision
column supports the proposed later expected-revision protocol, not an existing API.

Visited map/list derives MIN/MAX check_in times by place and joins own review/
current catalog coordinates. No visited/map tables. Personal actions require
public active places, **not** stricter planning eligibility. Inactive references
remain stored but are excluded from eligible personal lists/actions. Cursor order
is lastCheckedInAt DESC/placeId ASC; new check-ins can reorder later pages. Cursors
are bound to account/query; no cross-request snapshot promise. Interests source-tag
matching with F4 is still a review item.

### 3.9 groups

| Column | Type / rule |
| --- | --- |
| group_id | uuid PK |
| creator_account_id | uuid FK AspNetUsers.id |
| name | text; validated group name |
| total_budget_vnd | bigint?; 0..1000000000, null only legacy unset |
| revision | bigint >=1; membership/cap/total generation |
| graph1_membership_revision | bigint; database-maintained guard for membership insert/delete/group changes |
| created_at | timestamptz |

### 3.10 group_memberships

| Column | Type / rule |
| --- | --- |
| group_id | uuid FK groups |
| account_id | uuid FK AspNetUsers.id; proposed internal memberId mapping |
| cap_vnd | bigint?; 0..1000000000, null unset, zero configured |
| joined_at | timestamptz |

PK(group_id,account_id). Creator role derives from groups, no duplicate role
column. Group+creator membership are one transaction; creator is a member is an
application invariant. Creator alone changes total; each member changes own cap.
Readiness/min cap are derived. Changed join/cap/total increments group revision
once under group lock; replay/no-op does not. No leave/kick/transfer feature added.
The separate Graph 1 guard is advanced by a database trigger on membership
insertion, deletion and group reassignment, including direct database writers.
Its migration has been tested only in an isolated test database; deployment
requires explicit approval.

### 3.11 group_invitations

| Column | Type / rule |
| --- | --- |
| invitation_id | uuid PK |
| group_id | uuid FK groups |
| token_hash | bytea UQ; no plaintext token |
| created_at / expires_at | timestamptz; current F3 seven-day policy |
| revoked_at | timestamptz? |

Partial UQ(group_id) WHERE revoked_at IS NULL gives one unrevoked slot. Check expiry
at acceptance; revoke expired predecessor during replacement. Do not put current
clock time in index predicates. Creator rotation/acceptance serialize on group and
invitation. Explicit acceptance inserts member once, increments group revision
only for new joins; merely opening link does not join. Active selection never
retargets an already-created planning context.

### 3.12 planning_sessions

| Column | Type / rule |
| --- | --- |
| planning_session_id | uuid PK |
| owner_account_id | uuid FK AspNetUsers.id |
| creation_mode | text: agent / manual |
| group_id | uuid FK groups; required; reusable across planning sessions |
| dates | jsonb; ordered contiguous 1-7 HCMC dates |
| daily_start / daily_end | time; same-date end > start |
| starting_place_id | text; validated catalog/matrix key, not necessarily FK places |
| client_submission_id | uuid; UQ(owner_account_id,client_submission_id) |
| creation_fingerprint | text; full canonical immutable create context |
| comparison_request_key | text?; authorized experiment label, not client duration |
| opened_at | timestamptz; original server receipt |
| first_saved_at | timestamptz?; write once at first Save |
| total_budget_vnd | bigint?; authoritative total budget for MCP cost calculation and V4 |

Every planning session is bound to one authorized group; a group may be reused
across multiple sessions. A one-member group supports a solo trip. The group
must have a configured total and a cap for each member before planning starts.
The session's total budget is stored on the planning session and each member's
cap is stored on its planning-member row; `compute_cost` and V4 use those
planning-context values rather than reading budgets from the group tables.
Context stays bound across active-group changes. Same creation key/body returns
the same session; a changed body conflicts. Waiting, refresh and failed Save do
not reset wall time. No Save means incomplete, not zero.

### 3.13 planning_members

| Column | Type / rule |
| --- | --- |
| planning_session_id | uuid FK planning_sessions |
| account_id | uuid FK AspNetUsers.id; private mapping |
| traveler_alias | text; UQ(session,alias), e.g. traveler-1 |
| profile_snapshot | jsonb; sanitized interests/visited IDs |
| cap_vnd | bigint?; authoritative per-member cap for MCP cost calculation and V4 |

PK(session,account). The owner and every current member of the bound group
are captured from trusted membership; a one-member session has only the owner.
Model sees aliases, never names/email/account/group IDs. F6 rechecks current
budgets/membership; membership changes versus bound participants need a reviewed
reconciliation policy, not invented scores for later joiners.

### 3.14 agent_runs

| Column | Type / rule |
| --- | --- |
| run_id | uuid PK |
| planning_session_id | uuid UQ FK planning_sessions; manual has none |
| state | text; existing F4 lifecycle states |
| failure_code | text?; safe error code intended for Graph 1 `failed` status |
| worker_lease_id / worker_fencing_token | uuid? / bigint; stored lease identity and generation |
| worker_capability_hash | bytea?; hash only, never the capability token |
| worker_lease_expires_at | timestamptz?; checked against the database clock |
| worker_started_at | timestamptz?; database-clock claim time used to cap the initial worker lease at 90 seconds |
| candidate_pool | jsonb; place IDs returned by the latest successful `search_places` call |
| candidates | jsonb?; validated candidate proposal with alias scores/reasons/time frames; null until available |
| candidate_menu_snapshot | jsonb?; complete menus retrieved for the exact persisted candidate proposal; null until retrieved |
| confirmed_selection | jsonb?; `selectedPlaceIds` and `pinnedPlaceIds`, accepted once |
| confirmed_at | timestamptz?; paired with accepted selection |
| tool_calls / repair_rounds | smallint; 0..12 / 0..2 |
| active_ms | bigint >=0; accumulated measured active time |
| active_started_at | timestamptz?; null during human wait |
| started_at / ended_at | timestamptz / timestamptz? |
| warning_code | text?; tool/time/repair limit code |
| best_result | jsonb?; sanitized schema-valid fallback, never publication |
| validation_summary | jsonb?; code outcome/source stamp |
| provider_config | jsonb; provider/model/schema identifiers, no keys |
| source_snapshot | jsonb; file/provider hashes and normalized reference evidence |
| run_revision | bigint >0; orchestration concurrency token |

Normal success needs 8-12 distinct candidates, each score 0..10 for each bound
alias. JSON replaces separate bounded candidate/score tables. Application validates
all source/alias references and schema before tools. Both proposed JSONB fields
belong to the run; their null values do not mean an empty successful proposal or
menu. Persist the validated proposal before fetching menus; publish the candidate
result for confirmation only after the complete matching menu snapshot is durably
stored. Prevent a snapshot from being associated with a different proposal if the
proposal changes during retrieval. Accepted confirmation atomically
claims generation; retries cannot start parallel work. Guard run transitions and
worker ownership, never hold DB locks over model calls. Atomically reserve tool/
repair slots before execution. No call 13/repair 3; rejected attempts still log.
Monotonic live timing plus persisted phases enforce 90 active seconds across pauses;
crash recovery must not reset budgets or invent measured durations. Worker lease/
restart and 24-hour abandonment remain review items. Matrix/weather/holiday can
stay verified read-only file/provider snapshots; no duplicate tables required now.

The `candidates` and `candidate_menu_snapshot` columns above are design targets,
not claims about the deployed database. EF mapping and an additive migration
source exist; applying the migration requires explicit database approval.
`failure_code` and worker lease fields have EF mapping and migration source.
The immutable `graph1_dispatch_intents` row records each run's command in the
creation transaction. Initial claim reads its PostgreSQL transaction commit
timestamp to enforce the five-minute deadline and fails closed if the timestamp
cannot be verified. Deployments must separately approve and enable
`track_commit_timestamp` before relying on claims.

The new Graph 1 migrations have only been applied to disposable test databases.
Initial claim issues a hashed capability and lease, and a valid lease can be
renewed up to its 90-second claim deadline. A recovery job fails expired
dispatches and leases. The full phase-based active-time ledger is not yet
implemented.

The MVP staging migration adds a proposal version, private staged catalog and
menu snapshots with a catalog fingerprint, and the published catalog snapshot.
It has been applied only to approved disposable test databases.

### 3.15 schedules

| Column | Type / rule |
| --- | --- |
| schedule_id | uuid PK |
| planning_session_id | uuid UQ FK planning_sessions |
| current_revision | bigint >0; latest persisted content |
| saved_revision | bigint?; last validated revision, <=current_revision |
| created_at / updated_at | timestamptz |

Owner/group derive from session, no independent conflicting copies. Null
saved_revision means private; non-null saved, no extra status truth. Both pointers
reference (schedule_id,revision) below. Creation cycle requires deferred composite
FKs or equivalent nullable-insert staging; choose/test before migrations. No dangling
pointer at commit. Generation failure may leave session/run without a schedule.

### 3.16 schedule_revisions

| Column | Type / rule |
| --- | --- |
| schedule_id | uuid FK schedules |
| revision | bigint >0; PK(schedule_id,revision) |
| days | jsonb; ordered dates/stops/place IDs/times/items/member allocations |
| removed_pinned_place_ids | jsonb; explicit owner acknowledgments, manual [] |
| content_hash | text; canonical content+ack fingerprint preserving arrays |
| edited_by_account_id | uuid FK AspNetUsers.id; authenticated editor |
| created_at | timestamptz |
| preview | jsonb?; revision-tied advisory cost/validation/source stamp |
| saved_at | timestamptz?; attach once after successful F6 validation |
| saved_evidence | jsonb?; paired with saved_at, immutable code-produced evidence |

Content/acknowledgment immutable after insert. saved_evidence is a write-once
attachment, not editing the itinerary. JSON replaces day/stop/item child tables
for the bounded 7-day/12-stop full-copy editor. References inside JSON have no FK:
Application validates place/item/member and item-place associations. F6 repeats
current eligibility, context, order and V1-V5. Catalog imports must not hard-delete
referenced source IDs merely because DB cannot see JSON references.

Manual private revisions may be partial/null; agent private and F8 edits use complete
structural shape. Business-invalid work may remain unsaved. New F8 mutations advance
revision even for unchanged content; F5 private no-op may return current revision.
Save does not increment/reset content revision: it advances saved pointer only.
No agent_run_drafts duplicate: best_result is fallback, user draft has one schedule.

saved_evidence captures unit prices/quantities/place-item IDs, member costs including
zeros, total, current caps/membership/group revision,
catalog/matrix/weather/holiday versions, actual hours/travel/rain values used and
validator version. Preserve enough actual input evidence, not only hashes of files
that might disappear. Current catalog prices cannot rewrite saved costs. Private
identity mappings are not exported to model/logs. No model-generated money authority.

### 3.17 schedule_mutations

| Column | Type / rule |
| --- | --- |
| schedule_id | uuid FK schedules |
| actor_account_id | uuid FK AspNetUsers.id |
| mutation_id | uuid; PK(schedule_id,actor_account_id,mutation_id) |
| expected_revision | bigint >0 |
| request_fingerprint | text; canonical content/context/acknowledgment |
| result_revision | bigint; composite FK(schedule_id,result_revision) to revisions |
| created_at | timestamptz |

F8 receipt, not a generic idempotency product. Authorize then resolve identical
receipt before stale check; return original result, not latest pointer. Same key/
different content conflicts. Revision insert, pointer update, receipt and event are
one transaction. Distinct updates at n yield one n+1 and one conflict; concurrent
same-key retries create one mutation. No receipt expiry without reviewed retry window.

### 3.18 problem_reports

| Column | Type / rule |
| --- | --- |
| report_id | uuid PK |
| reporter_account_id | uuid FK AspNetUsers.id |
| schedule_id / revision | uuid / bigint; composite FK to schedule_revisions |
| day_index / stop_index | integer >=0 |
| scope | text: private / shared; fixed at creation |
| category | text; closed/wrong-price/too-far/not-suitable semantics, final wire spelling deferred |
| description | text?; bounded sanitized description, never model input |
| stop_snapshot | jsonb; immutable place/date/time/item evidence |
| submission_id | uuid; UQ(reporter_account_id,schedule_id,submission_id) |
| request_fingerprint | text; normalized full submission |
| created_at | timestamptz |

Check access/revision/index before capturing snapshot. Private stays private after
Save; shared requires an accessible saved group revision. Report access never grants
raw-log access. Replays recheck access; changed same key conflicts. Report+event
commit together. No automatic catalog correction.

### 3.19 planning_events

| Column | Type / rule |
| --- | --- |
| event_id | uuid PK; stable export deduplication identity |
| planning_session_id | uuid FK planning_sessions |
| event_key | text; UQ(session,event_key), e.g. first-save/save:schedule:revision |
| event_name / level | text / text; allowlisted |
| environment | text: production / test / exercise |
| occurred_at | timestamptz |
| payload | jsonb; sanitized versioned event-specific fields |
| delivered_at | timestamptz? |
| delivery_attempts | integer >=0 |
| next_attempt_at | timestamptz? |
| last_error_code | text?; safe delivery code |

This table doubles as durable outbox; no second outbox table. Collector delivery is
at least once: deduplicate event_id downstream or derive metrics from this canonical
store. Distinguish validation attempts from individual violations. First-completion
key is once per session; publication key once per saved revision. Failed attempts
never emit successful-publication events. Collector outage cannot roll back valid
Save/report commits. Event metadata is access-controlled, never an authorization URL.

### 3.20 execution_steps

| Column | Type / rule |
| --- | --- |
| step_id | uuid PK |
| planning_session_id | uuid FK planning_sessions |
| run_id | uuid? FK agent_runs; manual/final Save may have none |
| sequence | bigint >0; UQ(session,sequence) |
| parent_step_id | uuid? FK execution_steps; same session, no cycles |
| kind / name | text / text; model/tool/repair/schema/validator and bounded name |
| started_at / ended_at | timestamptz / timestamptz? |
| active_ms | bigint? >=0; unknown not zero |
| outcome | text: running / success / error / blocked / interrupted |
| schema_valid | boolean?; only where applicable |
| arguments / result | jsonb? / jsonb?; allowlisted travel data/aliases |
| usage_cost | jsonb?; provider/model/tokens/amount/currency/rate/unknown reason |
| error_code | text?; safe code |

Application validates run/parent belong to session. Record actual start/terminal
outcomes and chargeable retries/failures; unknown cost remains unknown. Sanitize
before writing. No raw secrets/prompts/accounts/emails/report descriptions. Steps
support traces and derived metrics, not claims that a span means validation passed.

### 3.21 slo_evaluations

| Column | Type / rule |
| --- | --- |
| evaluation_id | uuid PK |
| environment / rule_key | text / text; data class and policy version |
| evaluated_at | timestamptz; UQ(environment,rule_key,evaluated_at) |
| window_start / window_end | timestamptz; end > start |
| good_count / total_count | integer; 0 <= good <= total |
| state | text: healthy / firing / insufficient-data |
| previous_evaluation_id | uuid? FK same table; same rule/environment, earlier evaluation |

Ratio derives from counts. Current F9 proposal: evaluate each minute over ended
runs in previous hour, at least 10 samples; >=90% good healthy, lower firing.
Good means usable schema/validator-valid draft within <=60 active seconds. Human
wait excluded; failed/limit runs do not become historic success through manual Save.
Insufficient samples are unknown, not fictional recovery. Pending-run abandonment
and percentile implementation remain review items.

### 3.22 alert_deliveries

| Column | Type / rule |
| --- | --- |
| alert_delivery_id | uuid PK |
| evaluation_id | uuid FK slo_evaluations |
| channel_key | text; approved alias, no secret destination token |
| transition | text: firing / resolved |
| attempts | integer >=0 |
| next_attempt_at / delivered_at | timestamptz? / timestamptz? |
| last_error_code | text? |

UQ(evaluation_id,channel_key,transition). Serialize evaluations per rule/environment.

### 3.23 group_mutation_receipts

| Column | Type / rule |
| --- | --- |
| receipt_id | uuid PK |
| account_id | uuid FK AspNetUsers.id |
| operation_scope | text; HTTP method and canonical route/resource scope |
| idempotency_key | uuid; client-supplied mutation key |
| request_fingerprint | bytea; canonical semantic request hash, never raw request |
| response_status | smallint; committed original success status |
| response_body_ciphertext | bytea; authenticated encryption, key held outside database |
| created_at / expires_at | timestamptz; expires exactly 24 hours after creation |

UQ(account_id,operation_scope,idempotency_key). Persist the receipt atomically
with the successful mutation. On retry, authenticate and authorize before
replay; matching fingerprints return the original status/body, while a different
fingerprint returns 409. The encrypted response may contain an invitation URL
secret and is never stored in plaintext. Do not retain rejected/uncommitted
responses. Purge expired receipts; after expiry, a key can begin a new operation.
Queue only actual state transitions; repeated firing windows are not new transitions.
Insufficient windows retain last known alert history. Retry same row; downstream
idempotency where available, no guaranteed exactly-once external messages. Vendor,
channel and proposed >=30-day retention require later approval; no deletion job
or real alert exercise is performed by this design.

## 4. Constraint registry and initialization

| Table | Additional uniqueness / foreign-key notes |
| --- | --- |
| places | UUID PK; UQ(source_place_id); range/enumeration checks; shared eligibility derived |
| menu_items | FK place_id; UQ(source_item_id,place_id) for possible later composite references |
| place_photos | FK place_id; UQ(place_id,display_order) |
| AspNetUsers | UQ(normalized_email); Identity/auth and provisioned diagnostics fields never client writable |
| sessions | UQ(token_hash); expiry>creation; active group does not authorize membership |
| want_to_go | PK(id); UQ(account_id,place_id); owner and place FKs |
| check_ins | UQ(account_id,place_id,local_date); server-derived HCMC date |
| reviews | UQ(account_id,place_id); rating 1..5; prior check-in checked by application |
| groups | Creator FK AspNetUsers; creator membership ensured in creation transaction |
| group_memberships | PK(group_id,account_id); nullable cap differs from zero |
| group_invitations | UQ(token_hash); partial UQ(group_id) WHERE revoked_at IS NULL |
| group_mutation_receipts | UQ(account_id,operation_scope,idempotency_key); encrypted response; 24-hour expiry |
| planning_sessions | UQ(owner_account_id,client_submission_id); mode/group/budget conditional checks |
| planning_members | PK(planning_session_id,account_id); UQ(planning_session_id,traveler_alias) |
| agent_runs | UQ(planning_session_id); 0..12 tool calls/0..2 repairs; origin linkage validated |
| schedules | UQ(planning_session_id); composite FK(schedule_id,current_revision) and nullable FK(schedule_id,saved_revision) to schedule_revisions |
| schedule_revisions | PK(schedule_id,revision); saved_at iff saved_evidence present; content immutable, evidence write-once |
| schedule_mutations | PK(schedule_id,actor_account_id,mutation_id); composite FK(schedule_id,result_revision) to schedule_revisions |
| problem_reports | UQ(reporter_account_id,schedule_id,submission_id); composite FK(schedule_id,revision) to schedule_revisions |
| planning_events | UQ(planning_session_id,event_key); stable event_id for downstream deduplication |
| execution_steps | UQ(planning_session_id,sequence); parent/run must belong to same session; no parent cycles |
| slo_evaluations | UQ(environment,rule_key,evaluated_at); 0<=good<=total; predecessor same rule/environment |
| alert_deliveries | UQ(evaluation_id,channel_key,transition); only real transitions enqueue |

Every composite FK must reference an actual PK/UQ, not individual revision alone.
The schedule/revision insert cycle needs deferred pointer constraints in one
transaction (or equivalent staged inserts), resolved before commit. Save pointer
must target a validated evidence-bearing revision of that same schedule. Creator/
member/session/run context, JSON references, continuous opening coverage and private
visibility are application/transaction invariants, not implied by a drawn line.

Initialize tables with dependency-aware migrations later: AspNetUsers/places/groups,
memberships/sessions and planning context, schedules/revisions with deferred pointers,
then receipts/reports/events/steps/operations. Self-links start null. Creating this
artifact does not create migrations or run this initialization.

## 5. Canonical transaction and privacy boundaries

- Ownership derives from trusted session/context, not request IDs. Public catalog
  has no owner. Never-saved drafts are owner-only; F8 editors see shared unsaved
  content separately from saved group views. Individual saved plans remain personal.
- Initial agent confirmation is one guarded transition; no itinerary generation
  before it. Manual creates no fake run. Original pin evidence is retained; owner
  removal acknowledgment is revision content, not rewritten model history.
- New edits increase current_revision; Save only advances saved_revision. Both
  pointers use the same monotonic revision sequence. Exact authorized receipt or
  saved-revision retry never rewrites later current content or new prices.
- F8 update inserts revision+receipt+event and advances pointer atomically. F6
  captures trusted context, validates without long DB locks, then locks group
  and schedule in a consistent order and rechecks generations, authorization,
  catalog-dependent eligibility and exact content before evidence/pointer/
  first-Save/event commit. The consistency mechanism for concurrent catalog
  replacement remains to be reviewed; it must not depend on a catalog metadata
  row. All relevant writers must join the approved coordination protocol;
  account-status changes also require a coordinated authorization check. Verify
  the concrete lock/worker strategy against PostgreSQL, not only a mocked
  repository.
- Edit-before-Save causes stale Save conflict. Save-before-edit leaves the saved
  version intact and newer edit unsaved. No model/provider/human waits under DB locks.
- Catalog import is atomic and keeps prior data on failure. Saved evidence, personal
  history and JSON references prohibit blind source-ID deletion/cascade.
- Report snapshot+event are atomic. Events are delivered after commit, at least once;
  deduplicate by event_id. No valid Save/report rollback for collector failure.
- CSRF/auth/rate limits and DTO projections stay in server layers. No keys/passwords/
  raw tokens in DB artifacts, model context, generic logs or submission archives.

## 6. Query/index plan

PK/UQ already provide identity indexes. Extra candidates, using actual column names:

| Table | Candidate |
| --- | --- |
| sessions | (account_id) |
| want_to_go | (account_id,saved_at DESC,place_id ASC) |
| check_ins | (account_id,place_id,checked_in_at) |
| group_memberships | (account_id,group_id) |
| group_mutation_receipts | (expires_at) for expired-receipt cleanup |
| planning_sessions | (owner_account_id,opened_at DESC) |
| agent_runs | (ended_at) |
| schedule_revisions | Existing composite PK covers schedule/revision lookup |
| problem_reports | (schedule_id,created_at DESC,report_id ASC) |
| planning_events | (planning_session_id,occurred_at,event_id); pending next_attempt_at |
| execution_steps | Existing UQ(planning_session_id,sequence) |
| slo_evaluations | (environment,rule_key,window_end) |
| alert_deliveries | Pending next_attempt_at |
| menu_items | (place_id,source_item_id) |
| place_photos | Existing UQ(place_id,display_order) |

Filter-index candidates on places remain subject to measured query plans. Compute
visited aggregates from check-ins at current scale; no speculative map/dashboard
materialization or JSON GIN index. Preserve cursor tie-breakers and AND filters.

## 7. Open decisions and approval boundary

| ID | State | Decision / remaining work |
| --- | --- | --- |
| DB-01 | Simplification proposal | Profile/interests on Identity User, visited map derived |
| DB-02 | Existing rule | F2 public actions do not require planning eligibility |
| DB-03 | Open spec conflict | F2 review stale-write wording has no expectedRevision input and permits latest-state alternatives. Proposed optimistic token needs explicit later spec/contract review; not silently implemented |
| DB-04 | Mapping proposal | Stable account ID is internal member identity; aliases isolate model context |
| DB-05 | Aligned F3 choices | Reusable seven-day invitation, max 8 members, self cap/creator total, fragment token, 24-hour encrypted idempotency receipts, no transfer/kick/leave |
| DB-06 | Storage proposal | JSON candidates/schedules replace parallel candidate/day/stop/item draft tables |
| DB-07 | Aligned F6/F8 | Monotonic revision, separate saved pointer, exact authorized receipt replay |
| DB-08 | Save requirement | Actual price/input/cost evidence survives current-only F1 catalog updates |
| DB-09 | Aligned F3/F6 | Membership change after planning starts returns `409 planning-context-changed`; owner reviews/restarts instead of silently reconciling bound aliases/allocations |
| DB-10 | Integration proposal | Events also act as outbox; durable intent and downstream deduplication |
| DB-11 | Operational review | Auth adapter/timeout, worker claims/crash recovery, abandonment, vendor, percentile/delivery/retention |
| DB-12 | Deferred interfaces | Error/payload mappings, review concurrency, F8 pin-ack wire and starting-leg validation |
| DB-13 | Scope | No F10 schema; F11 files need no new application tables |

Older F2/F4 Data lists are logical responsibilities; this physical simplification
differs in names/layout. Later spec cleanup must be explicit. New fields are team
proposals, not lecturer requirements; unresolved product decisions prevent claiming
implementation readiness. No fixed V1-V5 change, package, workflow, migration,
DB/model call or contract rewrite is authorized/performed by this document.


## 8. Implementation verification checklist

| Area | Cases to prove |
| --- | --- |
| F2 | Email/wishlist/check-in races, privacy, logout/expiry, interest order/duplicates, review prerequisite and agreed optimistic behavior |
| F3 | Group+creator atomicity, zero vs null, self-only caps, link rotation/expiry/replay, generation conflicts, no draft exposure |
| F4 | Alias privacy, confirmation once, real 2/12/90 counters across phases/errors, explicit provider failure |
| F5/F7 | Partial private resume, exact edits, pin evidence, same-data costs, original open timestamp |
| F6 | Eligibility/carry-over/order/window/V1-V5, source recheck, saved evidence, personal/group access, atomicity/retry |
| F8 | Two-editor and same-key races, delayed receipt, both Save/edit orders, monotonic pointers, dirty-client recovery |
| F9 | Snapshot/scope/replay, recoverable events, real spans/unknown costs, SLO 90%/10-sample/60-second boundaries and actual transitions |

Test constraints/concurrency against PostgreSQL after implementation authorization.
These are planned checks, not executed tests, live alert/evaluation evidence or
proof that Required CI checks are configured. F10 remains a later schema extension; this baseline still requires team approval.
