# OVERRIDE — Phase 3 Checkpoint A.2 Report (Manual Access ID Authentication)

**Date:** 2026-12-24  
**Scope:** Simplify authentication to admin-managed, manually assigned single Access ID + HttpOnly session cookies (Checkpoint A.2 with requirement correction applied)  
**Database Migrations Applied:** **NO**  
**Live Database Roles or Users Created:** **NO**  
**Live Supabase Settings Modified:** **NO**  
**Access IDs or Credentials Exposed:** **NO**

---

## 1. Summary of Changes

Replaced Supabase email/password authentication with a minimal, admin-managed **single Access ID** authentication system backed by PostgreSQL (`override.user_profiles` + `override.user_sessions`) and **HttpOnly session cookies**.

- **Manual Access ID assignment only (no auto-generation):**
  - Administrators manually enter the Access ID when creating a user (`POST /api/admin/users`) or replacing an existing user's Access ID (`PUT /api/admin/users/{id}/access-id`).
  - The manual first-Admin CLI (`--bootstrap-admin "Display Name"`) prompts for the Access ID via **hidden interactive terminal input** — it never auto-generates or prints the Access ID.
- **Strong credential & uniqueness enforcement (`AccessIdUtility.ValidateAccessIdStrength`):**
  - Minimum **16** characters (max 128), no control characters.
  - At least **8 distinct characters**.
  - At least **3 of 4 character classes** (uppercase, lowercase, digits, symbols).
  - Case-sensitive trimming (case and symbols are preserved for full entropy).
  - Rejects weak/predictable patterns (common words and sequential strings such as `admin`, `override`, `password`, `qwerty`, `123456`, `abcdef`, etc.) with `400 Bad Request`.
  - Enforces uniqueness at both API (`409 Conflict`) and PostgreSQL (`IX_user_profiles_AccessIdHash` unique index).
- **Hash-only storage & zero exposure:**
  - Stores only lowercase hex SHA-256 hashes (`AccessIdHash`, `TokenHash`); compared with `CryptographicOperations.FixedTimeEquals`.
  - Stored or newly assigned Access IDs are **never** echoed back in any API response or displayed again after account creation.
  - *Design note:* Because single-field login has no separate username/email to look up a per-user salt, direct O(1) lookup uses a deterministic SHA-256 hash paired with strict credential strength enforcement, unique DB index, and login rate limiting (`10`/min/IP). Optional server-side HMAC peppering can be layered on later if desired.
- **Immediate revocation:** Replacing an Access ID or deactivating an account immediately revokes all active rows in `override.user_sessions` (and blocks self-deactivation).
- **Secure cookie auth, CORS, CSRF & rate limiting:**
  - `HttpOnly` cookie `override_session` (`Secure = true` in Production, configurable `SameSite=None` for cross-origin Cloudflare Pages + Render hosting, `SameSite=Lax` locally).
  - Explicit-origin CORS with `AllowCredentials()`, CSRF protection (`X-Override-Requested-With: 1` + `Origin` validation), and login rate limiting (`10`/min/IP → `429`).
- **Admin UI:** Updated the **User Management** tab in [AdminPage.tsx](file:///f:/Override/frontend/src/features/admin/AdminPage.tsx) with a manual **Access ID** field (show/hide toggle + strength hint) on Create User and a **Replace ID** modal per user.

---

## 2. Cleanup & Dependency Changes

### Removed
- Backend packages: `Microsoft.AspNetCore.Authentication.JwtBearer`, `Microsoft.Bcl.Cryptography`.
- Frontend package: `@supabase/supabase-js` (`npm uninstall` removed 9 packages).
- Files removed: `frontend/src/lib/supabase.ts`, `backend/sql/promote-admin.sql`, previous unapplied migration files (regenerated cleanly).
- Removed routes: `/register`, `/forgot-password`, `/reset-password`.

### Retained
- Supabase PostgreSQL connection settings, User Secrets, and strict `SSL Mode=VerifyFull`.
- `Microsoft.EntityFrameworkCore` `10.0.15`, `Microsoft.EntityFrameworkCore.Design` `10.0.15`, `Npgsql.EntityFrameworkCore.PostgreSQL` `10.0.4`.
- All 5 primary screens, Modern Bento design system, light/dark themes, all **38 motivational quotes**, CAP Theorem sample lesson, and `cap-partition-v1` simulation.

---

## 3. Database Schema Updates (`override` schema)

- **Migration:** `20261224130559_InitialOverrideSchema` (`ProductVersion = '10.0.15'`).
- **Review SQL:** [initial-migration.sql](file:///f:/Override/backend/sql/initial-migration.sql) (**20** `CREATE TABLE` statements: 19 app tables + `override."__EFMigrationsHistory"`).
- **Updated `override.user_profiles`:** internal UUID `Id`, unique `AccessIdHash` (`varchar(128)`), `IsActive` (default `true`, indexed), `LastLoginAtUtc`.
- **Added `override.user_sessions`:** `Id`, `UserId` FK (`ON DELETE CASCADE`), unique `TokenHash`, `ExpiresAtUtc`, `RevokedAtUtc`, `CreatedAtUtc`, `LastSeenAtUtc`.
- All catalog, lesson, roadmap, progress, notes, bookmarks, suggestion, activity, XP, and import history tables preserved.

---

## 4. API Endpoints

| Method & Path | Auth | Behavior |
|---|---|---|
| `GET /` | Public | API metadata |
| `GET /api/health` | Public | Liveness check (`version: 0.3.2`) |
| `GET /api/health/ready` | Public | Safe DB readiness check |
| `POST /api/auth/login` | Public + Rate Limit + CSRF | Verifies Access ID hash (case-sensitive) & active status, creates `UserSession`, sets HttpOnly cookie |
| `POST /api/auth/logout` | Public + CSRF | Revokes active session row and clears cookie |
| `GET /api/me` | Authenticated | Returns `{ userId, displayName, role }` |
| `GET /api/me/profile` | Authenticated | Returns safe user profile (never `AccessIdHash`) |
| `PUT /api/me/profile` | Authenticated + CSRF | Updates `displayName`, `bio`, `avatarUrl` only |
| `GET /api/admin/ping` | AdminOnly | Verification endpoint (`401`/`403`/`200`) |
| `GET /api/admin/users` | AdminOnly | Lists users without `AccessIdHash` or any Access ID |
| `POST /api/admin/users` | AdminOnly + CSRF | Manually creates user (`400` weak, `409` duplicate); returns user summary only (no Access ID echoed) |
| `PUT /api/admin/users/{id}/access-id` | AdminOnly + CSRF | Manually replaces Access ID (`400` weak, `409` duplicate), revokes all active sessions, returns `{ user, revokedSessions }` |
| `PATCH /api/admin/users/{id}/status` | AdminOnly + CSRF | Activates/deactivates user (revokes sessions on deactivate; blocks self-deactivation) |

---

## 5. Build, Test & Audit Results

| Check | Result |
|---|---|
| `dotnet test backend/Override.sln` | **PASS** (`15 passed, 0 failed, 0 skipped` in `4s`, `0` warnings, `0` errors) |
| `dotnet list backend/Override.sln package --vulnerable --include-transitive` | **PASS** (`0` vulnerable packages) |
| `cd frontend && npm run build` | **PASS** (`tsc && vite build`, `0` errors in `2.34s`, main bundle **`558.39 kB`** / `169.52 kB` gzip) |
| `cd frontend && npm audit` | **PASS** (`found 0 vulnerabilities`) |
| Quotes dataset check | **PASS** (`38 total | 30 anime | 8 personal | disabled: ANIME-006`) |
| Migration SQL check | **PASS** (`20 CREATE TABLE` statements in `override` schema, `ProductVersion = '10.0.15'`) |

### Tests Executed (`Override.Tests.BackendTests` — 15/15 Passed)
- `HealthEndpoint_ReturnsHealthy`
- `AccessIdValidation_RejectsWeakAndPredictableIds` (8 theory cases: empty, short, repeated, lowercase-only, `Override#...`, `Admin#...`, `Abcdef#...`, `123456#...`)
- `AccessIdValidation_AcceptsStrongManualId_AndPreservesCase`
- `Login_ValidAndInvalidAccessIds_AndCsrfProtection` (includes missing CSRF `403`, disallowed `Origin` `403`, wrong ID `401`, case mismatch `401`, valid ID `200` + `HttpOnly` cookie)
- `Logout_AndExpiredSession_AreRejected`
- `AdminUserManagement_ManualCreate_DuplicateReject_ReplaceRevokes_Deactivate` (anonymous `401`, Learner `403`, weak `400`, duplicate `409`, create `201` with zero ID/hash echo, replace duplicate `409`, replace valid revokes session & rejects old ID, deactivate revokes session & blocks login, self-deactivation blocked `400`)
- `CrossUserIsolation_ProfileUpdateCannotModifyRoleOrOtherUser`
- `DbModel_UsesOverrideSchemaAndExpectedAuthConstraints`

---

## 6. First-Admin Bootstrap Process (Manual — Checkpoint B)

After Checkpoint B applies `InitialOverrideSchema` and configures the database connection:

```powershell
dotnet run --project backend/Override.Api -- --bootstrap-admin "Your Name"
```

- Refuses to run if any `Admin` account already exists.
- Prompts for your chosen strong Access ID with **hidden terminal input**.
- Validates strength, stores only its SHA-256 hash, and never prints it.

---

## 7. Stop Condition

No migrations were applied, no live roles or users were created, and no live Supabase settings were modified. Stopped and awaiting your explicit approval before **Checkpoint B**.
