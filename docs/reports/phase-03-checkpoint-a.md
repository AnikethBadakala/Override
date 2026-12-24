# OVERRIDE — Phase 3 Checkpoint A Report

**Date:** 2026-12-24  
**Scope:** Implementation and Migration Preparation (Checkpoint A only)  
**Database Migrations Applied:** **NO** (stopped before Checkpoint B as instructed)  
**Database Roles Created:** **NO** (SQL prepared for review only)  
**Live Supabase Auth Modified:** **NO**  
**Secrets Exposed:** **NO**

---

## 1. Implementation Summary

Checkpoint A integrates OVERRIDE's backend and frontend with Supabase PostgreSQL and Supabase Auth while preserving the existing simple modular monolith architecture, Modern Bento UI design system, light/dark themes, all 38 motivational quotes, CAP Theorem pilot lesson, and interactive `cap-partition-v1` simulation.

- Added `OverrideDbContext` targeting the dedicated PostgreSQL schema **`override`** (keeping application data isolated from Supabase-managed `auth` and `storage` schemas).
- Modeled all 18 domain entities covering Identity, Knowledge Library (V11 hierarchy + Content Schema V1.0 lessons + assets), Learning Roadmaps, Learning Progress, Personal Learning, Gamification foundations, and Administration.
- Generated the initial EF Core migration (`InitialOverrideSchema`) and exported an idempotent review SQL script (`backend/sql/initial-migration.sql`).
- Prepared least-privilege runtime database role SQL (`backend/sql/setup-runtime-role.sql`) and manual admin promotion SQL (`backend/sql/promote-admin.sql`) without executing them.
- Implemented ASP.NET Core JWT Bearer validation using Supabase project JWKS (asymmetric signing algorithms `ES256`/`RS256`, no service-role key required).
- Implemented server-controlled authorization (`Learner` default, `Admin` checked directly against `override.user_profiles` — never trusting editable Supabase `user_metadata`).
- Implemented idempotent profile provisioning (`EnsureUserProfileAsync`), initial API endpoints (`/api/health`, `/api/health/ready`, `/api/me`, `/api/me/profile`, `/api/admin/ping`), and safe `ProblemDetails` exception handling.
- Integrated `@supabase/supabase-js` on the frontend with utility auth screens (`/login`, `/register`, `/forgot-password`, `/reset-password`), protected routes, session restoration/expiration handling, user-scoped local mock storage, logout controls, and backend-role-driven Admin navigation visibility.
- Added automated xUnit integration and schema-model tests (`10/10` passing against isolated `InMemory` DB and ephemeral RSA keys — zero live Supabase mutations).

---

## 2. Dependencies Installed or Updated

### Backend (`backend/Override.Api/Override.Api.csproj`)

| Package | Action | Version | Reason / Compatibility Note |
|---|---|---|---|
| `Npgsql` (direct ref) | **Removed** | was `11.0.0` | `Npgsql.EntityFrameworkCore.PostgreSQL` `10.0.4` aligns with `.NET 10 LTS` and brings in the compatible transitive `Npgsql` `10.x` driver. Keeping `11.0.0` directly would cause a major-version mismatch. |
| `Microsoft.EntityFrameworkCore` | Added | **`10.0.15`** | Aligned to exact version required by `Npgsql.EntityFrameworkCore.PostgreSQL` `10.0.4` (initially installed `10.0.16`, downgraded to `10.0.15` to eliminate `MSB3277` relational assembly conflict). |
| `Microsoft.EntityFrameworkCore.Design` | Added | **`10.0.15`** | Design-time migration & SQL scripting support aligned with EF Core `10.0.15`. |
| `Npgsql.EntityFrameworkCore.PostgreSQL` | Added | **`10.0.4`** | Latest stable `10.x` EF Core provider for `.NET 10 LTS`. |
| `Microsoft.AspNetCore.Authentication.JwtBearer` | Added | **`10.0.16`** | Latest stable `10.x` JWT Bearer authentication middleware. |
| `dotnet-ef` (global CLI tool) | Installed | **`10.0.16`** | EF Core CLI for migration generation and idempotent SQL scripting. |

### Backend Tests (`backend/Override.Tests/Override.Tests.csproj`)

| Package | Version | Purpose |
|---|---|---|
| `Microsoft.AspNetCore.Mvc.Testing` | `10.0.16` | In-process `WebApplicationFactory<Program>` integration tests |
| `Microsoft.EntityFrameworkCore.InMemory` | `10.0.15` | Isolated DB provider (aligned with `EF Core 10.0.15`) |
| `xunit`, `xunit.runner.visualstudio`, `Microsoft.NET.Test.Sdk` | Template defaults | Test runner and assertions |

### Frontend (`frontend/package.json`)

| Package | Action | Result |
|---|---|---|
| `@supabase/supabase-js` | Added | Installed cleanly (`npm audit`: **0 vulnerabilities**) |

> **NuGet Security Advisory Warning Noted:** Restore emits `NU1903` for transitive package `Microsoft.Bcl.Cryptography` `10.0.2` (`GHSA-jhxf-6qff-p2jg`) pulled via `Microsoft.AspNetCore.Authentication.JwtBearer` / `Microsoft.IdentityModel`. Tracked under Outstanding Issues (Section 16) for patching in a follow-up dependency update once an updated transitive version is pinned.

---

## 3. Files Created or Modified

### Created
- `backend/Override.Api/Data/OverrideEntities.cs`
- `backend/Override.Api/Data/OverrideDbContext.cs`
- `backend/Override.Api/Data/OverrideDbContextFactory.cs`
- `backend/Override.Api/Data/Migrations/*_InitialOverrideSchema.cs` (+ designer & snapshot)
- `backend/Override.Api/Auth/AuthSetup.cs`
- `backend/sql/initial-migration.sql` (29,020 bytes, 19 `CREATE TABLE` statements including `__EFMigrationsHistory`)
- `backend/sql/setup-runtime-role.sql`
- `backend/sql/promote-admin.sql`
- `backend/Override.Tests/Override.Tests.csproj`
- `backend/Override.Tests/BackendTests.cs`
- `frontend/src/lib/supabase.ts`
- `frontend/src/lib/auth.tsx`
- `frontend/src/features/auth/AuthPage.tsx`
- `frontend/src/features/auth/auth.css`
- `docs/reports/phase-03-checkpoint-a.md`

### Modified
- `backend/Override.sln` (added `Override.Tests`)
- `backend/Override.Api/Override.Api.csproj`
- `backend/Override.Api/Program.cs`
- `backend/.env.example` (placeholder-only)
- `frontend/package.json` & `frontend/package-lock.json`
- `frontend/.env.example` (placeholder-only)
- `frontend/src/types.ts`
- `frontend/src/lib/api.ts`
- `frontend/src/lib/storage.ts` (user-scoped keys)
- `frontend/src/main.tsx`
- `frontend/src/app/App.tsx`
- `frontend/src/components/AppShell.tsx`
- `frontend/src/components/shell/shell.css`

---

## 4. Database Entities and Relationships (`override` schema)

| Domain | Table | Key Highlights |
|---|---|---|
| Identity | `user_profiles` | PK `Id` (Supabase Auth UUID), server-controlled `Role` (default `Learner`), UTC timestamps, no passwords/tokens |
| Knowledge Library | `catalog_nodes` | PK `Id` (original V11 `OVR-...`), self-referencing `ParentId`, `NodeType`, `Sequence`, `GlobalModuleOrder`, provenance fields, `IsLearnable` (`false` for `Source record`) |
| Knowledge Library | `catalog_prerequisites` | Composite PK `(NodeId, PrerequisiteNodeId)` |
| Knowledge Library | `lessons` | `TopicId` FK, `Revision`, unique `(TopicId, Revision)`, partial unique index `ix_lessons_single_active_published` on active published revision, `DocumentJson` (`jsonb`), `ContentHash`, `Status` (`Draft`/`Published`), publishing metadata |
| Knowledge Library | `lesson_assets` | Optional FK to `lessons`, unique `AssetKey` |
| Roadmaps | `roadmaps`, `roadmap_topics`, `user_roadmaps` | Unique slug, unique `(RoadmapId, TopicId)` with `SortOrder`, composite enrollment PK `(UserId, RoadmapId)` |
| Progress | `user_topic_progress` | Unique `(UserId, TopicId, DifficultyLevel)`, tracks `LessonRevision` and `NeedsRevision` |
| Progress | `user_section_progress` | Unique `(UserId, TopicId, DifficultyLevel, LessonRevision, SectionId)` |
| Progress | `assessment_attempts` | Full attempt history, `AnswersJson` (`jsonb`), score/pass metadata |
| Progress | `revision_schedules` | Unique `(UserId, TopicId, DifficultyLevel)`, SM-2 fields (`DueAtUtc`, `IntervalDays`, `EaseFactor`, `RepetitionCount`) |
| Personal Learning | `bookmarks` | Unique `(UserId, TopicId)` |
| Personal Learning | `personal_notes` | Private per user, optional `SectionId` |
| Personal Learning | `topic_suggestions` | Learner submissions with admin review fields (`Status`, `AdminNotes`, `ReviewedByUserId`) |
| Gamification | `user_activity` | Daily activity log indexed by `(UserId, ActivityDate)` |
| Gamification | `user_xp_transactions` | Unique `IdempotencyKey` prevents duplicate XP awards |
| Administration | `import_history` | Tracks `Catalog`/`Lesson` imports, hash, counts, status, and `ErrorDetailsJson` (`jsonb`) |

---

## 5. Database Schema Diagram

```mermaid
erDiagram
    user_profiles ||--o{ user_roadmaps : enrolls
    user_profiles ||--o{ user_topic_progress : tracks
    user_profiles ||--o{ user_section_progress : tracks
    user_profiles ||--o{ assessment_attempts : submits
    user_profiles ||--o{ revision_schedules : schedules
    user_profiles ||--o{ bookmarks : saves
    user_profiles ||--o{ personal_notes : writes
    user_profiles ||--o{ topic_suggestions : submits
    user_profiles ||--o{ user_activity : logs
    user_profiles ||--o{ user_xp_transactions : earns
    user_profiles ||--o{ import_history : runs
    user_profiles ||--o{ lessons : publishes

    catalog_nodes ||--o{ catalog_nodes : parent_of
    catalog_nodes ||--o{ catalog_prerequisites : requires
    catalog_nodes ||--o{ lessons : has_revisions
    catalog_nodes ||--o{ roadmap_topics : referenced_by
    catalog_nodes ||--o{ user_topic_progress : tracked_for
    catalog_nodes ||--o{ user_section_progress : tracked_for
    catalog_nodes ||--o{ assessment_attempts : assessed_on
    catalog_nodes ||--o{ revision_schedules : revised_for
    catalog_nodes ||--o{ bookmarks : bookmarked
    catalog_nodes ||--o{ personal_notes : annotated

    lessons ||--o{ lesson_assets : references
    lessons ||--o{ assessment_attempts : graded_against
    roadmaps ||--o{ roadmap_topics : contains
    roadmaps ||--o{ user_roadmaps : has_enrollments
```

---

## 6. Migration Details & SQL Script Location

- **Migration name:** `InitialOverrideSchema`
- **EF Core migration folder:** `backend/Override.Api/Data/Migrations/`
- **History table:** `override."__EFMigrationsHistory"`
- **Idempotent review SQL script:** `backend/sql/initial-migration.sql` (29,020 bytes, 19 `CREATE TABLE` statements)
- **Startup behavior:** Migrations are **NOT** automatically executed on application startup.

---

## 7. Runtime Database Role Setup Instructions (Manual — Checkpoint B)

Script location: `backend/sql/setup-runtime-role.sql`

1. After Checkpoint A approval and after applying `InitialOverrideSchema`, open the Supabase SQL Editor (or privileged `psql` session).
2. Replace `<STRONG_RANDOM_PASSWORD>` with a freshly generated password (do not commit it).
3. Run `backend/sql/setup-runtime-role.sql` to create `override_app_runtime` with:
   - `LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOREPLICATION NOINHERIT`
   - `USAGE` only on `override` (no `CREATE` privilege)
   - `SELECT, INSERT, UPDATE, DELETE` only on `override` application tables (read-only on `__EFMigrationsHistory`)
   - `REVOKE ALL` on `override` from `PUBLIC`, `anon`, and `authenticated`
   - `REVOKE ALL` on `auth` and `storage` from `override_app_runtime`
4. Store the restricted connection string in .NET User Secrets locally (and later as `ConnectionStrings__RuntimeConnection` in Render):
   - Key: `ConnectionStrings:RuntimeConnection`
   - Preserve `SSL Mode=VerifyFull`, `Root Certificate=<path>`, and `Maximum Pool Size=5`.
5. **Production safety:** `Program.cs` throws `InvalidOperationException` at startup in `Production` if `ConnectionStrings:RuntimeConnection` is missing — it never falls back to `DefaultConnection`.

---

## 8. Authentication Implementation

- **Backend:** ASP.NET Core JWT Bearer (`JwtBearerDefaults.AuthenticationScheme`) configured with:
  - `Authority = "{Supabase:Url}/auth/v1"` (uses project JWKS automatically for asymmetric signing keys).
  - `ValidIssuer = "{Supabase:Url}/auth/v1"`, `ValidAudience = "authenticated"` (from `Supabase:Audience`).
  - `ValidateIssuer`, `ValidateAudience`, `ValidateLifetime`, `RequireExpirationTime`, `RequireSignedTokens`, `ValidateIssuerSigningKey` all enabled.
  - `ValidAlgorithms = [ES256, RS256]` (explicitly rejects `none` and legacy symmetric `HS256`).
  - `MapInboundClaims = false`, `ClockSkew = 1 minute`.
  - Rejects tokens missing a valid UUID `sub` claim.
  - Never logs raw tokens, connection strings, or secrets.
- **Note on Supabase legacy JWT signing:** If your Supabase project still uses legacy symmetric `HS256` JWT secret signing instead of asymmetric JWT Signing Keys (`ES256`/`RS256`), token validation will reject them by design. In Checkpoint B, confirm under **Supabase Dashboard → Project Settings → JWT Keys** that asymmetric signing keys (`ES256`/`RS256`) are enabled.

---

## 9. Authorization Implementation

- Two roles: `Learner` (default) and `Admin`.
- `AdminRoleAuthorizationHandler` queries `override.user_profiles.Role` in the database for the validated `sub` UUID. Editable Supabase `user_metadata` claims are completely ignored.
- `EnsureUserProfileAsync` creates missing profiles idempotently as `Learner`, handles concurrent unique-constraint races safely, and **never** overwrites an existing `Admin` role.
- `PUT /api/me/profile` accepts only `displayName`, `bio`, and `avatarUrl` — `Id` and `Role` cannot be modified via the API.
- No public admin promotion endpoint exists. Use `backend/sql/promote-admin.sql` manually in Checkpoint B.

---

## 10. API Endpoints

| Method & Path | Auth | Behavior |
|---|---|---|
| `GET /` | Public | API metadata (preserved) |
| `GET /api/health` | Public | Liveness check (preserved) |
| `GET /api/health/ready` | Public | Database readiness via `CanConnectAsync`; returns `503` safely if unconfigured/unreachable without exposing hostnames, certs, or exceptions |
| `GET /api/me` | Authenticated | Idempotently provisions profile and returns `{ userId, email, displayName, role }` |
| `GET /api/me/profile` | Authenticated | Returns current user's profile |
| `PUT /api/me/profile` | Authenticated | Validates and updates permitted fields (`displayName`, `bio`, `avatarUrl`) only |
| `GET /api/admin/ping` | AdminOnly | Verification endpoint: `401` anonymous, `403` Learner, `200` Admin |

---

## 11. Frontend Authentication Implementation

- `frontend/src/lib/supabase.ts` initializes `@supabase/supabase-js` with `VITE_SUPABASE_URL` and `VITE_SUPABASE_PUBLISHABLE_KEY` (publishable key only — never secret/service-role keys).
- `frontend/src/lib/auth.tsx` handles session restoration, `onAuthStateChange`, `PASSWORD_RECOVERY` event, session expiration cleanup (`401` triggers sign-out), backend `/api/me` profile/role loading, and user-scoped local mock storage via `setStorageUserScope`.
- `frontend/src/features/auth/AuthPage.tsx` provides Modern Bento utility screens for Login, Register (with email verification notice), Forgot Password, and Reset Password — supporting Light and Dark themes.
- `frontend/src/app/App.tsx` wraps all 5 primary screens in `RequireAuth` and `/admin` in `RequireAdmin`.
- `frontend/src/components/AppShell.tsx` hides `Admin` navigation for non-admin users, displays authenticated user name + role in the sidebar footer, and provides a Sign out button in the top bar.
- Existing Dashboard bento layout, all 38 motivational quotes (`30 anime` + `8 personal`, `ANIME-006` disabled), CAP Theorem sample lesson, and `cap-partition-v1` simulation remain untouched.

---

## 12. Security Decisions

- Existing `.gitignore` protects `.env`, `.env.local`, `*.local`, `secrets.json`, and `appsettings.Local.json`.
- Strict `SSL Mode=VerifyFull` and existing `.NET User Secrets` were preserved without printing or overwriting values.
- Production startup fails fast if `ConnectionStrings:RuntimeConnection` is missing.
- `override` schema is isolated and not exposed through Supabase Data API (`anon`/`authenticated` revoked in setup script).
- Global exception handler returns safe `ProblemDetails` without stack traces in production.

---

## 13. Build and Test Results

| Check | Command | Result |
|---|---|---|
| Backend build & migration | `dotnet build` + `dotnet ef migrations add` + `dotnet ef migrations script --idempotent` | **PASS** (0 errors) |
| Backend tests | `dotnet test backend/Override.sln` | **PASS** (`10 passed, 0 failed, 0 skipped` in `7s`) |
| Frontend build | `cd frontend && npm run build` | **PASS** (`tsc && vite build`, 0 errors, `2.09s`) |
| Quote dataset check | Node verification on `src/data/quotes.json` | **PASS** (`38 total | 30 anime | 8 personal | disabled: ANIME-006`) |
| Migration SQL check | `backend/sql/initial-migration.sql` | **PASS** (`29,020 bytes`, `19 CREATE TABLE` statements) |
| `npm audit` (via install) | `npm install @supabase/supabase-js` | **PASS** (`0 vulnerabilities`) |

### Backend Test Coverage Executed (`Override.Tests.BackendTests`)
1. `HealthEndpoint_ReturnsHealthy`
2. `MeEndpoint_WithoutToken_Returns401`
3. `MeEndpoint_WithInvalidSignature_Returns401`
4. `MeEndpoint_WithExpiredToken_Returns401`
5. `MeEndpoint_WithWrongIssuer_Returns401`
6. `MeEndpoint_WithWrongAudience_Returns401`
7. `MeEndpoint_WithValidToken_CreatesLearnerProfileIdempotently`
8. `UpdateProfile_CannotEscalateRoleOrChangeId`
9. `AdminPing_EnforcesAnonymous401_Learner403_Admin200` (includes forged `user_metadata.role=Admin` rejection and preservation of existing `Admin` role on `/api/me`)
10. `DbModel_UsesOverrideSchemaAndExpectedConstraints`

---

## 14. Manual Actions Required From You (Before/During Checkpoint B)

1. Review `backend/sql/initial-migration.sql` and `backend/sql/setup-runtime-role.sql`.
2. In **Supabase Dashboard → Authentication → URL Configuration**, add redirect URLs:
   - Site URL: `http://localhost:5173`
   - Redirect URLs: `http://localhost:5173/login`, `http://localhost:5173/reset-password`
3. Confirm email verification remains **enabled** under **Authentication → Providers → Email**.
4. Confirm asymmetric JWT signing keys (`ES256`/`RS256`) are active under **Project Settings → JWT Keys**.
5. Confirm `override` is **not** listed under **Project Settings → API → Exposed schemas**.
6. Explicitly approve proceeding to **Checkpoint B** to apply the migration, create the restricted runtime role, configure `ConnectionStrings:RuntimeConnection`, register your account, and promote it to `Admin` via `backend/sql/promote-admin.sql`.

---

## 15. Outstanding Issues and Blockers

1. **Transitive NuGet advisory `NU1903`:** `Microsoft.Bcl.Cryptography` `10.0.2` (`GHSA-jhxf-6qff-p2jg`) is pulled transitively via the Microsoft IdentityModel packages referenced by `JwtBearer` `10.0.16`. Consider pinning a patched version once verified compatible.
2. **Vite chunk size notice:** Main bundle is `771.89 kB` (`225.00 kB` gzip) after adding `@supabase/supabase-js` (Mermaid remains lazy-loaded in its own `286.62 kB` chunk). Optional route-level code splitting can reduce initial load later.
3. **Mock learning data:** Learning Workspace, Library, My Learning, and Dashboard widgets remain explicitly mocked until Phase 4 backend content/progress APIs.

---

## 16. Checkpoint A Confirmation

- **No database migrations were applied.**
- **No database tables were created in Supabase.**
- **No database roles were created.**
- **No Supabase authentication settings were modified.**
- **No test users were registered in the live project.**
- **Stopped after Checkpoint A, awaiting explicit approval for Checkpoint B.**
