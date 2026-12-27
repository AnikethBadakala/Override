# OVERRIDE — Universal Learning Architecture & Project Retention Report

**Date:** 2026-12-27  
**Repository:** `F:\Override`

---

## 1. Summary of Implemented Features

### Workstream A — Universal Knowledge Library
- **Universal Tagged Markdown Parser** (`backend/Override.Api/Library/KnowledgeMarkdownParser.cs`):
  - Parses `formatVersion: "1.0"` YAML front matter + HTML comment directives into canonical Schema V3.0 JSON (`schemaVersion: "3.0"`).
  - Supports adaptive hierarchy:
    - **Focused / flat topics**: `<!-- @section: section-id | label: Optional Label -->` directly.
    - **Comprehensive subjects**: `<!-- @chapter: chapter-id -->` → optional `<!-- @concept: concept-id -->` → `<!-- @section: section-id | label: Optional Label -->`.
    - **Hybrid topics**: root sections + chapters.
  - **No mandatory difficulty levels**: canonical JSON has no `levels` array and never invents hidden/artificial difficulty levels. `LessonService.ExtractLevels` returns `[]`.
  - **Inline content support**: standard Markdown, fenced code blocks (preserving language & `file=...`), `mermaid` diagrams, Markdown tables, `@callout`, `@note`, `@checklist`, `@exercise`, `@interview`, `@flashcard`, and `@quiz`.
  - **Strict validation & security**: 5 MB limit, strict UTF-8 (NUL byte rejection), max 100k lines, max 500 front matter lines, max 5k directives, line-numbered diagnostics, kebab-case ID validation, duplicate ID detection, fence-aware directive scanning (ignores directives inside code fences), unsafe executable HTML rejection (`<script>`, `<iframe>`, `javascript:`, `onerror=`, etc.), unmapped content detection, empty section/concept/chapter rejection.
- **Backward-Compatible Import Workflow**:
  - Extended `/api/admin/lessons/v2/validate`, `/api/admin/lessons/v2/import-new`, and `/api/admin/lessons/v2/import-revision` to accept `.md`/`.markdown` (Universal Tagged Markdown) alongside legacy `.json` (V2.0/V2.1).
  - No import preview screens, mapping editors, drag-and-drop editors, or AI-powered conversion.
  - Updated `frontend/src/features/admin/KnowledgeLibraryAdmin.tsx` (`ImportV2Panel`) with `.md,.markdown,.json` picker, **Copy Template**, and **Download Sample** controls.
- **Dynamic Learning Workspace** (`frontend/src/features/workspace/LearningWorkspacePage.tsx`):
  - Automatically detects `schemaVersion === "3.0"` universal content.
  - Hides the difficulty selector, experience-level badge, and difficulty bookmark button for universal content.
  - Reuses existing navigation tree (`HierarchyNavTree`), content block renderer, Mermaid diagrams, bookmarks, notes, resizable panel, Reset Layout, and independent scrolling.
  - Existing legacy `1.0`, `2.0`, and `2.1` content retains its original difficulty selector.
- **Section-Based Progress Preservation** (`backend/Override.Api/Learning/LearningEndpoints.cs`):
  - Universal content uses empty `DifficultyLevel` (`""`) rather than inventing a fake difficulty level.
  - Completed section IDs are matched by `UserId + TopicId + DifficultyLevel == "" + IsCompleted == true` across revisions so renaming or reordering sections preserves completion when identifiers stay unchanged.
  - Removed sections retain historical DB records without inflating current completion percentages.
- **Universal Content Generation Prompt** (`backend/Override.Api/Library/UniversalKnowledgePromptService.cs`):
  - Reuses existing `AssessmentPromptTemplate` / `AssessmentPromptRevision` infrastructure under category `knowledge_universal`.
  - Seeded idempotently with required placeholders: `{{topicName}}`, `{{category}}`, `{{existingSource}}`, `{{learningObjectives}}`, `{{programmingLanguage}}`, `{{additionalRequirements}}`.
  - Admin endpoints added: `GET /api/prompts/knowledge-universal`, `GET /api/admin/prompts/knowledge-universal`, `POST /api/admin/prompts/knowledge-universal/validate`, `POST /api/admin/prompts/knowledge-universal/drafts`, `POST /api/admin/prompts/knowledge-universal/revisions/{revisionId:guid}/publish`, `POST /api/admin/prompts/knowledge-universal/revisions/{revisionId:guid}/rollback`.

### Workstream B — AI Project Lab Metadata-Only Revision Retention
- Added `PayloadPurged` (`bool`, default `false`) and `PayloadPurgedAtUtc` (`DateTimeOffset?`) to `ProjectRevision` (`backend/Override.Api/Data/ProjectEntities.cs`, `backend/Override.Api/Data/OverrideDbContext.cs`).
- Added idempotent `ProjectService.PurgeSupersededProjectPayloadsAsync` (`backend/Override.Api/Projects/ProjectService.cs`):
  - Sets `DocumentJson = "{}"`, `PayloadPurged = true`, `PayloadPurgedAtUtc = now` on superseded published revisions.
  - Deletes obsolete `ProjectPackage` and `ProjectPackageBlob` rows **only** when their `Sha256Checksum` is not referenced by any active published or unpublished draft revision across all projects.
  - Preserves active published content, unpublished replacement drafts, shared blobs, and all learner enrollment/task progress/bookmark records.
- Updated `POST /api/admin/projects/revisions/{revisionId:guid}/publish` (`backend/Override.Api/Projects/ProjectEndpoints.cs`) to save the new active published revision first and purge superseded revisions within the same transaction.
- Purged revisions reject:
  - `GET /api/admin/projects/revisions/{revisionId:guid}` (`410 Gone`)
  - `GET /api/admin/projects/revisions/{revisionId:guid}/source-markdown` (`410 Gone`)
  - `POST /api/admin/projects/revisions/{revisionId:guid}/restore` (`409 Conflict`)
  - `POST /api/admin/projects/revisions/{revisionId:guid}/publish` (`409 Conflict`)
- Simplified Project Revision History UI (`frontend/src/features/admin/ProjectManagementAdmin.tsx`):
  - Displays total revisions, update count, and `Superseded (metadata only)` badge.
  - Removes Restore, Upload ZIP, and Source `.md` download controls for purged revisions.

### Workstream C — Application UI Simplification
- **Main Sidebar** (`frontend/src/components/AppShell.tsx`):
  - Removed `Learning Workspace` from sidebar navigation while preserving `/workspace` and `/workspace/:topicId` routes and direct lesson links.
  - Final sidebar items: `Dashboard`, `Library`, `Reference Library`, `AI Project Lab`, `Assessments`, `Bookmarks`, `My Learning`, `Admin` (admin only).
- **My Learning** (`frontend/src/features/my-learning/MyLearningPage.tsx`):
  - Removed tabs: `Active Roadmaps`, duplicate `Bookmarks`, and `Topic Suggestions`.
  - Retained tabs: `Learning Progress` (default), `Revision Queue`, `Personal Notes`, `Assessment History`, `Achievements`.
  - All historical roadmap, bookmark, and suggestion data and backend endpoints remain intact.

---

## 2. Exact Paths to New Specification, Samples & Prompt
- Specification: [universal-tagged-markdown-spec.md](file:///F:/Override/docs/content-schema-v3/universal-tagged-markdown-spec.md)
- Focused topic sample: [sample-focused-topic.md](file:///F:/Override/docs/content-schema-v3/sample-focused-topic.md)
- Hierarchical subject sample: [sample-hierarchical-subject.md](file:///F:/Override/docs/content-schema-v3/sample-hierarchical-subject.md)
- Prompt documentation: [universal-content-generation-prompt.md](file:///F:/Override/docs/content-schema-v3/universal-content-generation-prompt.md)
- Prompt seed & validation service: [UniversalKnowledgePromptService.cs](file:///F:/Override/backend/Override.Api/Library/UniversalKnowledgePromptService.cs)
- Idempotent project payload cleanup SQL: [cleanup-superseded-project-payloads.sql](file:///F:/Override/backend/sql/cleanup-superseded-project-payloads.sql)
- Forward EF Core migration: `backend/Override.Api/Data/Migrations/20261227125529_MetadataOnlyProjectRevisions.cs`
- Idempotent SQL migration script: `backend/sql/metadata-only-project-revisions.sql`

---

## 3. Verification Results

| Check | Result |
| --- | --- |
| Backend build (`Override.Api`) | PASSED (0 warnings, 0 errors) |
| Backend unit & integration tests (`Override.Tests`) | PASSED — **86 passed, 0 failed, 0 skipped** |
| Frontend TypeScript check (`tsc --noEmit`) | PASSED (0 errors) |
| Frontend production build (`vite build`) | PASSED (built in 11.54s) |
| API client security audit (`verify-api-client.mjs`) | PASSED — 68 files scanned, 0 bypassed fetch calls, `X-Override-Requested-With=1` parity verified |
| EF Core migration generation (`MetadataOnlyProjectRevisions`) | PASSED — adds only `PayloadPurged` and `PayloadPurgedAtUtc` on `override.project_revisions` |
| Local PostgreSQL tools (`F:\Override-Tools\pgsql17\pgsql\bin`) | AVAILABLE (`psql.exe`, `pg_dump.exe`, `pg_restore.exe` verified) |
| Interactive UI behavior | **NOT VERIFIED — MANUAL UI TESTING REQUIRED** |

---

## 4. Production Database, Backup, Cleanup & Deployment Status

**Status: DATABASE MIGRATION, BACKUP & CLEANUP COMPLETED — PUSHED TO `origin/main` (`511610d`).**

- **Connectivity Method Recovered:** `dotnet user-secrets` (`ConnectionStrings:DefaultConnection` & `ConnectionStrings:RuntimeConnection`) with `PGSSLMODE=verify-full` and `F:\Override-Certificates\prod-ca-2021.crt` (PostgreSQL 17.12, `postgres`, tools at `F:\Override-Tools\pgsql17\pgsql\bin`). No credentials printed or committed.
- **Pre-Migration Backup (Verified):**
  - File: `F:\Override-Backups\override_pre_universal_20261227_130248.dump`
  - Size: `1,629,069` bytes
  - SHA-256: `ebc01d8ca3edb16b414545f2298d11f92d670526b6dad41b86ee4f3becd476a9`
  - TOC entries verified via `pg_restore --list`: **`292`**
- **Migration Applied:** `20261227125529_MetadataOnlyProjectRevisions` via [metadata-only-project-revisions.sql](file:///F:/Override/backend/sql/metadata-only-project-revisions.sql) (`ON_ERROR_STOP=1`, transactional, succeeded).
  - `__EFMigrationsHistory`: **9 migrations applied**, ending with `20261227125529_MetadataOnlyProjectRevisions`.
- **AI Project Lab Superseded Payload Cleanup Executed:** [cleanup-superseded-project-payloads.sql](file:///F:/Override/backend/sql/cleanup-superseded-project-payloads.sql)
  - `HomePilot RAG` (`PRJ-32CDC332D920F456`):
    - Rev 1 (`Draft`, `IsActivePublished=false`, `PayloadPurged=false`): `189,703` bytes JSON, `1` package — **preserved**.
    - Rev 2 (`Published`, `IsActivePublished=true`, `PayloadPurged=false`): `196,494` bytes JSON, `1` package — **preserved**.
  - Superseded published revisions eligible for purge: **`0`** (`DELETE 0`, `DELETE 0`, `UPDATE 0`).
  - Logical JSON before / after: **`386,197` bytes (`377 kB`) / `386,197` bytes (`377 kB`)**.
  - Package blobs before / after: **`342,956` bytes / `342,956` bytes** (`2` packages preserved).
  - Physical sizes (before / after): `db_total_size = 44 MB`, `project_revisions = 304 kB`, `project_packages = 80 kB`, `project_package_blobs = 224 kB`.
  - No `VACUUM FULL` executed.
- **Data Preservation Verified:** `users=2`, `lessons=4`, `ref_docs=9`, `projects=1`, `project_revisions=2`, `project_packages=2`, `proj_enrollments=1`, `proj_task_progress=0`, `proj_bookmarks=0`, `attempts=1`, `topic_progress=2`, `section_progress=7`.
- **Runtime Role Permissions Verified:** `override_app_runtime` read verified on `project_revisions.PayloadPurged` (`project_revs_ok=2`), `lessons.PayloadPurged` (`lessons_ok=4`), and `reference_documents` (`ref_docs_ok=9`).
- **Git Push:** Commit `511610d` pushed to `origin/main` (`e97fb84..511610d`).
- **Deployment & API Health Verification:**
  - `GET https://override-17g.pages.dev/api/health` → **HTTP 200** `{"status":"healthy","service":"override-api","environment":"Production","version":"1.0.0"}`
  - `GET https://override-17g.pages.dev/api/health/ready` → **HTTP 200** `{"status":"ready","database":"connected"}`
  - *Note:* Render & Cloudflare Pages auto-deploy from `origin/main` (`511610d`). Live rollout completion timing is not directly inspectable without interactive dashboard navigation.

## 5. Manual Verification Steps Required After Deployment
1. Sign in as Admin → Knowledge Library → Import → verify Universal Tagged Markdown `.md` upload (`sample-focused-topic.md` and `sample-hierarchical-subject.md`), Draft import, and Publish.
2. Open published universal topics from Library → verify no difficulty selector appears, chapter/concept tree and flat sections render cleanly, and progress/bookmarks/notes persist.
3. Open a legacy topic (e.g., ACR / EF Core JSON) → verify its original difficulty selector still works.
4. Confirm `Learning Workspace` is removed from the main sidebar and `/workspace/:topicId` links still open from Library.
5. Confirm `My Learning` shows only the 5 retained tabs (`Learning Progress`, `Revision Queue`, `Personal Notes`, `Assessment History`, `Achievements`).
6. Open Admin → AI Project Lab → Revisions → confirm superseded revisions show `Superseded (metadata only)` with no Restore/Download controls.
