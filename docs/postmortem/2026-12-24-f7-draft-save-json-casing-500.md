# Post-mortem: F7 Manual Draft Save Returned HTTP 500 Due to JSON Casing Mismatch

- **Date:** 2026-12-24
- **Environment:** Local / staging integration testing during PA5 development (prior to `pa5` tag)
- **Fix commit:** `2907dc1` (`feat(f7): complete manual planning entry, editor and fix draft Save serialization`)
- **Severity:** High for F7 manual planning (100% of manual draft `POST /save` calls failed with HTTP 500)

## 1. Summary

Saving a manual planning draft via `POST /schedules/{scheduleId}/save` failed with HTTP `500 Internal Server Error` (`internal-error`). The root cause was a JSON property casing mismatch between `ScheduleDraftStore` (which serialized `schedule_revisions.Days` with default PascalCase keys) and `ScheduleSave.SaveOnceAsync` (which deserialized the column using `JsonSerializerDefaults.Web` with `UnmappedMemberHandling.Disallow`, accepting camelCase only). Serializing drafts with `DaysJsonOptions = new(JsonSerializerDefaults.Web)` resolved the failure and restored the full `PUT /draft` → `POST /save` flow.

## 2. Impact

- **Who was affected:** Any authenticated member attempting to save a manual draft created or updated through F7 (`ManualPlanningPage`).
- **Scope:** 100% of F7 manual drafts could not be saved/published to a group until the fix was applied.
- **Did a group ever see an invalid plan?** No. The request failed before any revision was promoted to `SavedRevision`, so no invalid or corrupted schedule was ever shared with a group.
- **Duration:** Present during F7 wiring until diagnosed and fixed on 2026-12-24 (recorded in `docs/AI_LOG/AI_LOG_PA5.md`).

## 3. Timeline (UTC+7 / ICT)

| Time | Event | Evidence |
| --- | --- | --- |
| 2026-12-24 | F7 manual planning editor wired to `PUT /schedules/{id}/draft` and `POST /schedules/{id}/save` | `docs/AI_LOG/AI_LOG_PA5.md` (section `2026-12-24 - F7 wiring, audit and bug fixes`) |
| 2026-12-24 | User reported generic browser error `500 An unexpected error occurred.` when clicking Save on a manual draft | `docs/AI_LOG/AI_LOG_PA5.md` |
| 2026-12-24 | Reproduced HTTP 500 against running API and inspected stack trace showing `System.Text.Json.JsonException` during deserialization of `schedule_revisions.Days` | `docs/AI_LOG/AI_LOG_PA5.md` |
| 2026-12-24 | Updated `ScheduleDraftStore.CreateAsync` and `UpdateAsync` to serialize using `DaysJsonOptions = new(JsonSerializerDefaults.Web)`; restarted backend | `src/Infrastructure/Schedules/ScheduleDraftStore.cs`, commit `2907dc1` |
| 2026-12-24 | Verified `PUT /draft` → `200 OK` and `POST /save` → `201 Created`; added HTTP contract test covering the full Update-then-Save round trip | `tests/AITravelPlanner.ContractTests/Feature7ManualPlanningHttpContractTests.cs`, commit `2907dc1` |
| 2026-12-24 | Merged into `main` via PR #80 (`be03ef2`) | `git log`: `be03ef2 Merge pull request #80` |

## 4. Detection

- **How detected:** Manual end-to-end testing in the browser surfaced `500 An unexpected error occurred.` during F7 review.
- **Why existing tests did not catch it earlier:** The earlier F7 contract test fixture omitted the mandatory `Idempotency-Key` header on `POST /save`, returning `400` before reaching deserialization inside `SaveOnceAsync`.
- **Would current monitoring catch it today?** Yes. HTTP `500` responses and structured backend exceptions are exported via OpenTelemetry to Grafana Cloud (`planning-observability` dashboard).

## 5. Root Cause

`ScheduleDraftStore.CreateAsync` and `ScheduleDraftStore.UpdateAsync` called `JsonSerializer.Serialize(days)` without options, emitting PascalCase property names (`Date`, `Stops`, `PlaceId`, etc.) into PostgreSQL `schedule_revisions.Days`.

Meanwhile, `ScheduleSave.SaveOnceAsync` deserializes that same column with `new JsonSerializerOptions(JsonSerializerDefaults.Web)` and `UnmappedMemberHandling.Disallow`, which rejects PascalCase keys by throwing `JsonException`. The unhandled exception mapped to HTTP `500 internal-error`.

As a secondary effect, `SummarizeDays` (expecting camelCase `"stops"`) and the frontend (expecting camelCase fields after `PUT /draft`) also diverged from the stored payload format.

## 6. Fix

1. Defined and used `DaysJsonOptions = new(JsonSerializerDefaults.Web)` in `ScheduleDraftStore.CreateAsync` and `ScheduleDraftStore.UpdateAsync` (`commit 2907dc1`).
2. Fixed the broken test fixture in `Feature7ManualPlanningHttpContractTests.cs` by supplying a valid `Idempotency-Key` header while keeping all assertions unchanged.
3. Added a round-trip contract test covering `PUT /draft` followed by `POST /save` against PostgreSQL.
4. Verified with repository checks: `bash scripts/check-lint.sh`, `check-format.sh`, `check-types.sh` (0 errors), and `check-tests.sh` (402 passed, 0 failed).

## 7. Follow-up

| Action | Owner | Status |
| --- | --- | --- |
| Add `PUT /draft` → `POST /save` HTTP contract test to prevent casing regressions | 23127443 (Nhan) | **Done** (`commit 2907dc1`, PR #80) |
| Share a single `JsonSerializerOptions` configuration across draft persistence and Save deserialization | Team | **Planned** (detection/prevention follow-up) |
| Export 5xx rate and backend exceptions to Grafana Cloud dashboard for faster detection | Team | **Done** (PR #83, `62dd017`) |
