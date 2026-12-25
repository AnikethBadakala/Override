# OVERRIDE — Production Migration, Deployment & Release Verification Report

**Date:** 2026-12-25  
**Production URL:** https://override-17g.pages.dev  
**Initial Release Commit:** `71e8355` (`71e8355128a5e9a7325490506b98fe3cf476162a`)  
**Final Deployed Commit (`origin/main`):** `a103bad` (`a103bad853bbbcb59d4cae5eeb76ea6cd53a6181`)  
**Database Engine:** Supabase PostgreSQL (`override` schema) — EF Core `10.0.15`

---

## 1. Executive Summary

| Area | Status | Notes |
|---|---|---|
| Local / Remote Git Sync | **PASS** | `HEAD` and `origin/main` both at `a103bad853bbbcb59d4cae5eeb76ea6cd53a6181` (no force push) |
| Production Backup (Pre-Migration) | **PASS** | Verified custom-format `pg_dump` (`1,234,646` bytes, SHA256 saved, `pg_restore --list` exit `0`, `186` TOC lines) |
| SQL Script Audit & Corrections | **PASS** | Fixed runtime role, explicit revokes, EF migration ID/version, 3 missing FK indexes, 63-char index name, explicit PK/FK names |
| Authoritative EF Core Migration | **PASS** | Added `20261225144348_ProjectLabContentLifecycleAndHierarchy` (`ProductVersion = 10.0.15`) matching generated model snapshot |
| Production Database Migration | **PASS** | All 4 SQL migration & fail-fast verification scripts exited `0` with `VERIFY PASSED` |
| EF Migration History Verification | **PASS** | All 5 EF migrations recorded with `ProductVersion = 10.0.15` |
| Runtime Permissions & Isolation | **PASS** | `override_app_runtime` DML-only on all 8 new tables; `SELECT`-only on `__EFMigrationsHistory`; zero `PUBLIC`/`anon`/`authenticated` ACLs |
| Frontend Deployment (Cloudflare Pages) | **PASS** | Serves commit `71e8355`/`a103bad` bundle (`index-CaQo7_7V.js` verified containing Project Lab & Hierarchical Knowledge strings); SPA routes return `200` |
| Backend Deployment (Render) | **PASS** | Auto-deployed `a103bad`; `/api/health` and `/api/health/ready` return `200`; `/api/projects*` transitioned from `404` → `401` |
| Backend Unit/Integration Tests | **FAIL** *(1 pre-existing)* | `48 passed, 1 failed` — pre-existing failure in `KnowledgeLibraryTests.ImportNewTopicV2_CreatesDraft_HandlesRetryNoOp_AndAllowsIntentionalDuplicate` (line 161, from `71e8355`) |
| Existing Learner Data Preservation | **PASS** | Exact delta `0` across all 15 baseline tables before/after migration; all `1,476` existing topics remain `TopicScope IS NULL` |
| Authenticated UI/API Smoke Tests | **NOT VERIFIED** | Admin/Learner Access ID credentials are not available in this environment; unauthenticated route & auth-gate checks passed |

---

## 2. Deployed Commits

- **Frontend (Cloudflare Pages):** Verified live at `https://override-17g.pages.dev` (`index-CaQo7_7V.js`, `1,007,649` bytes, contains `AI Project Lab`, `/api/projects`, `topicScope`, `hierarchyPath`).
- **Backend (Render Docker):** Auto-deployed `a103bad` via `origin/main` push (`render.yaml` has `autoDeploy: true`). Confirmed by transition of `/api/projects` and `/api/projects/categories` from `404 Not Found` (old commit) to `401 Unauthorized` (new commit).
- **Database Schema:** Upgraded cleanly prior to Render deploying `a103bad`, avoiding any missing-column runtime errors.

---

## 3. Production Backup Verification

Created using the established process (`F:\Override-Tools\pgsql17\pgsql\bin\pg_dump.exe`, `PGSSLMODE=verify-full`, `F:\Override-Certificates\prod-ca-2021.crt`):

| Field | Value |
|---|---|
| Backup File | `F:\Override-Backups\override_pre_v2_1_project_lab_20261225_201223.dump` |
| Checksum File | `F:\Override-Backups\override_pre_v2_1_project_lab_20261225_201223.dump.sha256` |
| Size | `1,234,646` bytes |
| SHA256 | `F83C0B9089368319226E3EC444978B5807C0A8C45830902E2F25B68BD21AE2CA` |
| `pg_dump` Exit Code | `0` |
| `pg_restore --list` Exit Code | `0` (`186` TOC lines, all 24 tables + data including `__EFMigrationsHistory`) |

Recovery procedure matches [pre-migration-backup.md](file:///F:/Override/docs/reports/pre-migration-backup.md): verify SHA256 → pause traffic → `pg_restore --clean --if-exists --no-owner --no-privileges --single-transaction --schema=override` → re-apply [setup-runtime-role.sql](file:///F:/Override/backend/sql/setup-runtime-role.sql) → verify row counts and `/api/health/ready`.

---

## 4. SQL & EF Core Corrections Performed (Commit `a103bad`)

1. **Runtime role fix:** Replaced `override_app` (silent `IF EXISTS`) in `project-lab-and-content-lifecycle.sql` with **`override_app_runtime`** and fail-fast `RAISE EXCEPTION` if missing.
2. **Least-privilege isolation:** Added explicit `REVOKE ALL` on all 8 new tables from `PUBLIC`, `anon`, and `authenticated`, and granted only `SELECT, INSERT, UPDATE, DELETE` (never `TRUNCATE`, `REFERENCES`, `TRIGGER`) to `override_app_runtime`.
3. **Authoritative EF Core migration:** Generated [20261225144348_ProjectLabContentLifecycleAndHierarchy.cs](file:///F:/Override/backend/Override.Api/Data/Migrations/20261225144348_ProjectLabContentLifecycleAndHierarchy.cs) and updated [OverrideDbContextModelSnapshot.cs](file:///F:/Override/backend/Override.Api/Data/Migrations/OverrideDbContextModelSnapshot.cs).
4. **Removed fabricated migration marker:** Replaced hardcoded `'20261225140000_AddHierarchicalKnowledgeLibrary'` / `'9.0.0'` in `hierarchical-knowledge-library.sql` with the actual migration ID `'20261225144348_ProjectLabContentLifecycleAndHierarchy'` and `ProductVersion = '10.0.15'`, recorded only after asserting all schema objects exist.
5. **Exact schema parity with EF Core:**
   - Added 3 missing FK indexes: `IX_project_bookmarks_ProjectId`, `IX_project_packages_UploadedByUserId`, `IX_project_revisions_PublishedByUserId`.
   - Fixed 63-char PostgreSQL truncated index name to exact EF Core name: `IX_user_project_task_progress_UserId_ProjectId_Language_Milest~`.
   - Used explicit `CONSTRAINT "PK_..."` and `CONSTRAINT "FK_..."` names matching EF Core.
6. **Fail-fast verification scripts:** Expanded [project-lab-and-content-lifecycle-verify.sql](file:///F:/Override/backend/sql/project-lab-and-content-lifecycle-verify.sql) and [hierarchical-knowledge-library-verify.sql](file:///F:/Override/backend/sql/hierarchical-knowledge-library-verify.sql) with PL/pgSQL assertions covering tables, columns, types, lengths, nullability, PK/FK delete behaviors, all 21 indexes, `aclexplode` isolation checks, EF history, and row counts.

---

## 5. EF Migration History & Database Integrity

| Migration ID | Product Version | Status |
|---|---|---|
| `20261224130559_InitialOverrideSchema` | `10.0.15` | Pre-existing |
| `20261224144214_WidenCatalogNodeSubtopicName` | `10.0.15` | Pre-existing |
| `20261224184148_IndependentKnowledgeLibrary` | `10.0.15` | Pre-existing |
| `20261224190138_SearchBookmarksDeletionAnalytics` | `10.0.15` | Pre-existing |
| `20261225144348_ProjectLabContentLifecycleAndHierarchy` | `10.0.15` | **Applied & Verified** |

All 8 Project Lab tables (`project_categories`, `projects`, `project_revisions`, `project_packages`, `project_package_blobs`, `user_project_enrollments`, `user_project_task_progress`, `project_bookmarks`) and all 6 new/modified columns (`catalog_nodes.IsContentDeleted`, `catalog_nodes.ContentDeletedAtUtc`, `catalog_nodes.TopicScope`, `assessment_attempts.HistoricalLessonTitle`, `assessment_attempts.LessonId` nullable + `ON DELETE SET NULL`, `bookmarks.HierarchyPath`, `lesson_search_entries.HierarchyPath`) are verified live.

---

## 6. Data Preservation Verification (Pre- vs Post-Migration)

| Table | Pre-Migration | Post-Migration | Delta |
|---|---:|---:|---:|
| `assessment_attempts` | 1 | 1 | 0 |
| `bookmarks` | 1 | 1 | 0 |
| `catalog_nodes` | 15,853 | 15,853 | 0 |
| `lessons` | 6 | 6 | 0 |
| `personal_notes` | 1 | 1 | 0 |
| `revision_schedules` | 0 | 0 | 0 |
| `user_activity` | 19 | 19 | 0 |
| `user_profiles` | 2 | 2 | 0 |
| `user_section_progress` | 7 | 7 | 0 |
| `user_topic_progress` | 2 | 2 | 0 |
| `user_xp_transactions` | 6 | 6 | 0 |
| `admin_audit_logs` | 6 | 6 | 0 |
| `learning_engagement_daily` | 56 | 56 | 0 |
| `learning_heartbeat_states` | 2 | 2 | 0 |
| `lesson_search_entries` | 80 | 80 | 0 |
| `project_*` / `user_project_*` *(8 new tables)* | — | 0 | New |

- Topics total: `1,476` | Explicitly classified (`TopicScope IS NOT NULL`): `0` | Unclassified existing topics: `1,476`.
- Verified `RuntimeConnection` (`override_app_runtime`) reads all 23 tables and new columns cleanly (`exit 0`).

---

## 7. Production Smoke Tests

### Automated / Unauthenticated Live Checks

| Endpoint / Route | Result | Status |
|---|---|---|
| `GET /api/health` | `200 OK` (`{"status":"healthy","service":"override-api","environment":"Production","version":"1.0.0"}`) | **PASS** |
| `GET /api/health/ready` | `200 OK` (`{"status":"ready","database":"connected"}`) | **PASS** |
| `GET /api/projects` | `401 Unauthorized` (was `404` before deploy) | **PASS** |
| `GET /api/projects/categories` | `401 Unauthorized` (was `404` before deploy) | **PASS** |
| `GET /api/projects/bookmarks` | `401 Unauthorized` | **PASS** |
| `GET /api/projects/my-history` | `401 Unauthorized` | **PASS** |
| `GET /api/projects/TEST/packages/.../download` | `401 Unauthorized` | **PASS** |
| `GET /api/admin/projects` | `401 Unauthorized` | **PASS** |
| `GET /api/admin/project-categories` | `401 Unauthorized` | **PASS** |
| `GET /api/admin/topics` | `401 Unauthorized` | **PASS** |
| `GET /api/search?q=test` | `401 Unauthorized` | **PASS** |
| Frontend SPA routes (`/`, `/projects`, `/library`, `/bookmarks`, `/admin`, `/dashboard`) | `200 OK` | **PASS** |

### Authenticated UI & Functional Smoke Tests

**Status: NOT VERIFIED** (no Admin or Learner Access ID credentials were available in this session). Manual verification recommended after signing in:
1. Dashboard, Knowledge Library, existing ACR content, Learning Workspace, difficulty selection, bookmarks, progress, assessments, search, and analytics.
2. Simplified Admin navigation, unified topic management, revision history, content import modes, duplicate safeguards, deletion impact preview, collapsed references, and hierarchical content display.
3. AI Project Lab navigation, project categories, listing, import validation, progress/bookmark APIs, and source package upload/download authorization.

---

## 8. Known Issues & Remaining Manual Actions

1. **Pre-existing unit test failure (`48/49` passing):** `KnowledgeLibraryTests.ImportNewTopicV2_CreatesDraft_HandlesRetryNoOp_AndAllowsIntentionalDuplicate` (line 161) expects `"Succeeded"` but receives `"NoOp"` when `confirmDuplicate: true` is passed with identical content JSON (introduced in `71e8355`). Not modified here because it is application logic outside migration/deployment scope.
2. **Manual authenticated smoke test:** Sign in as Admin and Learner on https://override-17g.pages.dev to confirm the interactive workflows listed in Section 7.
3. **Off-machine backup copy:** Keep an encrypted off-machine copy of `F:\Override-Backups\override_pre_v2_1_project_lab_20261225_201223.dump`.
