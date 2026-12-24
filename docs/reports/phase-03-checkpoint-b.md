# OVERRIDE — Phase 3 Checkpoint B Report (Database Activation)

**Date:** 2026-12-24  
**Scope:** HMAC-SHA256 Access ID hardening, same-origin production routing plan, migration verification & application, table/history verification, manual role & secret setup instructions  
**EF Core Migration Applied:** **YES** (`20261224130559_InitialOverrideSchema`)  
**SSL Mode Verified:** **YES** (`SSL Mode=VerifyFull`)  
**Credentials Exposed:** **NO**  
**User Accounts Created:** **NO** (`override.user_profiles` = `0` rows)  
**Access IDs Generated:** **NO**  
**Supabase Auth Settings Modified:** **NO**  
**Catalog or Lessons Imported:** **NO** (`override.catalog_nodes` = `0`, `override.lessons` = `0`)  
**Runtime Role Created Automatically:** **NO** (`override_app_runtime` exists = `False`)

---

## 1. Review of Checkpoint A.2 & Migration

Reviewed [phase-03-checkpoint-a2.md](file:///f:/Override/docs/reports/phase-03-checkpoint-a2.md), [initial-migration.sql](file:///f:/Override/backend/sql/initial-migration.sql), [setup-runtime-role.sql](file:///f:/Override/backend/sql/setup-runtime-role.sql), and current EF Core model:

- Latest migration: `20261224130559_InitialOverrideSchema` (`ProductVersion = '10.0.15'`).
- `dotnet ef migrations has-pending-model-changes` returned: **`No changes have been made to the model since the last migration.`**
- No schema change was required for HMAC-SHA256 hardening because `override.user_profiles."AccessIdHash"` is already `character varying(128)` with unique index `IX_user_profiles_AccessIdHash` (HMAC-SHA256 lowercase hex digest is 64 chars).

---

## 2. Access ID Storage Hardening (HMAC-SHA256)

Replaced unkeyed SHA-256 Access ID hashing with keyed **HMAC-SHA256** backed by a required server-side secret.

### Changes Made
- **[AuthSetup.cs](file:///f:/Override/backend/Override.Api/Auth/AuthSetup.cs):**
  - Removed the unkeyed `AccessIdUtility.HashAccessId` method completely so no code path can hash an Access ID without the secret key.
  - Added `AccessIdHasher` singleton requiring `Auth:AccessIdHmacKey` (env var `Auth__AccessIdHmacKey`) with at least **32 bytes (256 bits)** of key material (base64-encoded CSPRNG key recommended; raw UTF-8 strings ≥ 32 bytes also accepted).
  - Throws `InvalidOperationException` on missing, empty, or short keys (**fail-fast**; no fallback to plain SHA-256 or any hardcoded key).
  - Session tokens (`UserSession.TokenHash`) remain SHA-256 digests of 256-bit CSPRNG opaque tokens (already high-entropy random values).
- **[Program.cs](file:///f:/Override/backend/Override.Api/Program.cs):**
  - Instantiates and validates `AccessIdHasher` at startup and registers it in DI.
  - Injected into `POST /api/auth/login`, `POST /api/admin/users`, `PUT /api/admin/users/{id}/access-id`, and `BootstrapFirstAdminAsync` (`--bootstrap-admin`).
  - Updated bootstrap CLI message to state HMAC-SHA256 storage.
- **[OverrideEntities.cs](file:///f:/Override/backend/Override.Api/Data/OverrideEntities.cs):** Updated XML comment on `UserProfile.AccessIdHash`.
- **[.env.example](file:///f:/Override/backend/.env.example):** Documented `Auth__AccessIdHmacKey` with CSPRNG generation commands for PowerShell and OpenSSL.
- **[BackendTests.cs](file:///f:/Override/backend/Override.Tests/BackendTests.cs):** Configured a test-only 32-byte base64 key in `BackendTestFactory` and added tests confirming missing/weak keys are rejected and HMAC-SHA256 digests differ across keys and from plain SHA-256.

---

## 3. Same-Origin API Routing Plan (Cloudflare + Render)

For reliable, hardened production cookie authentication across Safari, Firefox, Chrome, and strict privacy modes, route frontend and API under the **same origin** so the `override_session` cookie is first-party with `SameSite=Lax`.

### Recommended Architecture
```text
Browser  ──HTTPS──►  https://app.yourdomain.com (Cloudflare)
                       ├── /*       ──► Cloudflare Pages (Vite SPA static build)
                       └── /api/*   ──► Cloudflare Pages Function / Worker reverse proxy
                                        ──HTTPS──► https://<override-api>.onrender.com/api/*
```

### Configuration Changes When Deploying to Production
1. **Cloudflare Proxy (`functions/api/[[path]].ts` or Worker route on `app.yourdomain.com/api/*`):**
   - Forward method, path, query string, body, `Cookie`, `Origin`, `Content-Type`, `Accept`, and `X-Override-Requested-With` to `https://<override-api>.onrender.com`.
   - Pass through `Set-Cookie`, status, and response headers (avoiding buffering or caching `/api/*`).
   - Add a Cloudflare Cache Rule to **Bypass Cache** for `/api/*`.
2. **Backend (Render Environment Variables):**
   - `Auth__CrossOriginCookies=false` → emits `HttpOnly; Secure; SameSite=Lax; Path=/` (first-party cookie).
   - `Cors__AllowedOrigins__0=https://app.yourdomain.com` → keeps CSRF `Origin` validation strict to the single canonical domain.
   - `ConnectionStrings__RuntimeConnection=<restricted runtime conn string with SSL Mode=VerifyFull>`.
   - `Auth__AccessIdHmacKey=<base64 32-byte CSPRNG secret>`.
   - *(Follow-up before prod deploy)* Configure `UseForwardedHeaders` for `X-Forwarded-For` / `X-Forwarded-Proto` behind Render + Cloudflare so per-IP login rate limiting partitions by real client IP rather than the proxy IP.
3. **Frontend (Cloudflare Pages Build Env):**
   - Set `VITE_API_BASE_URL` to same-origin relative path (empty string `""`) so requests go to `/api/...`.
   - *(Follow-up before prod deploy)* Update [api.ts](file:///f:/Override/frontend/src/lib/api.ts#L12-L16) to use nullish coalescing (`??`) instead of `||`, because an empty string `""` currently falls back to `http://localhost:5180`.
4. **Render Hardening:**
   - Optional: protect direct Render origin with a shared secret header injected by the Cloudflare proxy (e.g., `X-Override-Proxy-Secret`) or restrict origins if needed, and keep Render health check pointed at `/api/health`.

---

## 4. Migration SQL & Runtime Role Script Verification

| Check | Result |
|---|---|
| `initial-migration.sql` `CREATE TABLE` count | **PASS** (`20` total: `19` app tables + `override."__EFMigrationsHistory"`) |
| Schema isolation | **PASS** (all `20` tables in `override` schema) |
| `ProductVersion` | **PASS** (`'10.0.15'`) |
| `IX_user_profiles_AccessIdHash` unique index | **PASS** |
| `IX_user_sessions_TokenHash` unique index | **PASS** |
| Pending EF Core model changes | **PASS** (`No changes have been made to the model since the last migration.`) |
| `setup-runtime-role.sql` placeholder password only | **PASS** (`<STRONG_RANDOM_PASSWORD>`) |
| `setup-runtime-role.sql` `PUBLIC`/`anon`/`authenticated` revokes | **PASS** |
| `setup-runtime-role.sql` `__EFMigrationsHistory` write lock | **PASS** (read-only `SELECT` granted; DML/DDL revoked) |
| `setup-runtime-role.sql` `SSL Mode=VerifyFull` example | **PASS** |

---

## 5. Migration Application & Live Database Verification

Applied via:
```powershell
dotnet ef database update --project backend/Override.Api --no-build
```
Result: **`Applying migration '20261224130559_InitialOverrideSchema'. Done.`**

Live read-only verification (using configured `ConnectionStrings:DefaultConnection`, without printing credentials):

- **SSL Mode:** `VerifyFull`
- **Migration History (`override."__EFMigrationsHistory"`):**
  - `20261224130559_InitialOverrideSchema` (`EF 10.0.15`)
- **All 19 Application Tables Verified in `override` schema:**
  1. `override.assessment_attempts`
  2. `override.bookmarks`
  3. `override.catalog_nodes`
  4. `override.catalog_prerequisites`
  5. `override.import_history`
  6. `override.lesson_assets`
  7. `override.lessons`
  8. `override.personal_notes`
  9. `override.revision_schedules`
  10. `override.roadmap_topics`
  11. `override.roadmaps`
  12. `override.topic_suggestions`
  13. `override.user_activity`
  14. `override.user_profiles`
  15. `override.user_roadmaps`
  16. `override.user_section_progress`
  17. `override.user_sessions`
  18. `override.user_topic_progress`
  19. `override.user_xp_transactions`
- **Key Unique Indexes Verified:**
  - `IX_user_profiles_AccessIdHash` on `user_profiles` (`unique = True`)
  - `IX_user_sessions_TokenHash` on `user_sessions` (`unique = True`)
- **Data Safety Check (zero auto-seeded data):**
  - `override.user_profiles`: `0` rows
  - `override.user_sessions`: `0` rows
  - `override.catalog_nodes`: `0` rows
  - `override.lessons`: `0` rows
- **Restricted Runtime Role Status:** `override_app_runtime` exists = `False` (ready for manual creation below).

---

## 6. Manual Instructions — Restricted Runtime Database Role

1. **Generate a strong random password** locally (do not save to Git):
   ```powershell
   $b = New-Object byte[] 32; [System.Security.Cryptography.RandomNumberGenerator]::Fill($b); [Convert]::ToBase64String($b)
   ```
2. **Open Supabase Dashboard → SQL Editor** and paste the contents of [setup-runtime-role.sql](file:///f:/Override/backend/sql/setup-runtime-role.sql).
3. **Replace `<STRONG_RANDOM_PASSWORD>`** with your generated password directly in the SQL Editor and run it once.
4. **Run the verification queries** at the bottom of `setup-runtime-role.sql` (section 10) and confirm:
   - `runtime_usage` = `true`
   - `runtime_create` = `false`
   - `runtime_migrate` = `false`
   - `anon_usage` = `false`
   - `auth_usage` = `false`
   - `runtime_auth_usage` = `false`
   - `runtime_storage` = `false`
5. **Configure `ConnectionStrings:RuntimeConnection`** (keep `SSL Mode=VerifyFull` and your Supabase Root CA path):
   - **Local Dev (.NET User Secrets):**
     ```powershell
     dotnet user-secrets set "ConnectionStrings:RuntimeConnection" "Host=<pooler-host>;Port=5432;Database=postgres;Username=override_app_runtime.<project-ref>;Password=<STRONG_RANDOM_PASSWORD>;SSL Mode=VerifyFull;Root Certificate=<ca-cert-path>;Maximum Pool Size=5" --project backend/Override.Api
     ```
   - **Production (Render Environment Variable):**
     - Key: `ConnectionStrings__RuntimeConnection`
     - Value: same format with Render's mounted CA certificate path and `SSL Mode=VerifyFull`.

---

## 7. Manual Instructions — HMAC-SHA256 Secret Configuration

1. **Generate a 32-byte (256-bit) CSPRNG secret** (use **separate** keys for Development and Production):
   - **PowerShell:**
     ```powershell
     $b = New-Object byte[] 32; [System.Security.Cryptography.RandomNumberGenerator]::Fill($b); [Convert]::ToBase64String($b)
     ```
   - **OpenSSL:**
     ```bash
     openssl rand -base64 32
     ```
2. **Store securely (never commit to Git):**
   - **Local Dev (.NET User Secrets):**
     ```powershell
     dotnet user-secrets set "Auth:AccessIdHmacKey" "<BASE64_32_BYTE_SECRET>" --project backend/Override.Api
     ```
   - **Production (Render Environment Variable):**
     - Key: `Auth__AccessIdHmacKey`
     - Value: `<PRODUCTION_BASE64_32_BYTE_SECRET>`
3. **Important:** Store a secure backup of your Production HMAC key in your password manager. Losing or changing `Auth:AccessIdHmacKey` invalidates all existing stored `AccessIdHash` values until users are reassigned new Access IDs.

---

## 8. Test & Build Results

| Check | Result |
|---|---|
| `dotnet test backend/Override.sln` | **PASS** (`21 passed, 0 failed, 0 skipped` in `2s`) |
| `cd frontend; npm run build` | **PASS** (`tsc && vite build`, `0` errors in `1.56s`, main bundle `558.39 kB` / `169.52 kB` gzip) |

*(Note: Vite emitted the existing non-blocking chunk-size advisory for `index-*.js > 500 kB`.)*

---

## 9. Stop Condition (Before First Admin Account Creation)

Stopped cleanly before creating any user accounts. Once you have completed Sections 6 and 7 (`override_app_runtime` role + `ConnectionStrings:RuntimeConnection` + `Auth:AccessIdHmacKey`), you can manually bootstrap your first Admin account with:

```powershell
dotnet run --project backend/Override.Api -- --bootstrap-admin "Your Name"
```
