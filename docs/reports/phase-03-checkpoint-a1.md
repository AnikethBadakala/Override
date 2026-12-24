# OVERRIDE — Phase 3 Checkpoint A.1 Report (Security Review)

**Date:** 2026-12-24  
**Scope:** Security review and remediation prior to database activation (Checkpoint A.1 only)  
**Database Migrations Applied:** **NO**  
**Database Roles Created:** **NO**  
**Live Supabase Settings Modified:** **NO**  
**Secrets Exposed:** **NO**  
**Vulnerability Warnings Suppressed:** **NO**

---

## 1. Security Review Summary

All Checkpoint A.1 security tasks passed with concrete remediation and live read-only verification:

1. **Resolved `NU1903` high-severity vulnerability (`GHSA-jhxf-6qff-p2jg`)** by upgrading transitive dependency `Microsoft.Bcl.Cryptography` from `10.0.2` to patched **`10.0.16`**.
2. **Verified live Supabase OIDC & JWKS discovery** (read-only metadata probe; no secrets printed): both endpoints return HTTP `200`, issuer matches `{Supabase:Url}/auth/v1`, and the active signing key is asymmetric **`EC:ES256`**.
3. **Hardened `backend/sql/setup-runtime-role.sql`** to explicitly revoke `PUBLIC`, `anon`, and `authenticated` privileges on schema/tables/sequences/functions/default privileges, revoke `TRUNCATE`/`REFERENCES`/`TRIGGER` and database-level `CREATE`/`TEMPORARY` from `override_app_runtime`, block `public` schema `CREATE` and Supabase-managed schemas (`auth`, `storage`, `realtime`, `vault`, `supabase_functions`, `graphql`, `graphql_public`), and include read-only verification queries for Checkpoint B.
4. **Reviewed and regenerated `backend/sql/initial-migration.sql`** for PostgreSQL 17 compatibility, constraints, foreign keys, `override` schema isolation, and aligned `ProductVersion` to **`10.0.15`**.
5. **Verified backend tests (`10/10` passing), frontend build (clean), NuGet audit (`0` vulnerabilities), and npm audit (`0` vulnerabilities).**

---

## 2. Vulnerability Remediation (`NU1903`)

- **Advisory:** `GHSA-jhxf-6qff-p2jg` (`Microsoft.Bcl.Cryptography` `10.0.2`, High severity).
- **Fix:** Added explicit package reference in `backend/Override.Api/Override.Api.csproj`:
  ```xml
  <PackageReference Include="Microsoft.Bcl.Cryptography" Version="10.0.16" />
  ```
- **Suppression used:** None.

### Current Backend Dependency Versions (`net10.0`)

| Project | Package | Version |
|---|---|---|
| `Override.Api` | `Microsoft.AspNetCore.Authentication.JwtBearer` | `10.0.16` |
| `Override.Api` | `Microsoft.Bcl.Cryptography` | `10.0.16` (patched) |
| `Override.Api` | `Microsoft.EntityFrameworkCore` | `10.0.15` |
| `Override.Api` | `Microsoft.EntityFrameworkCore.Design` | `10.0.15` |
| `Override.Api` | `Npgsql.EntityFrameworkCore.PostgreSQL` | `10.0.4` |
| `Override.Tests` | `Microsoft.AspNetCore.Mvc.Testing` | `10.0.16` |
| `Override.Tests` | `Microsoft.EntityFrameworkCore.InMemory` | `10.0.15` |

### Vulnerability Audit Results

| Audit Command | Result |
|---|---|
| `dotnet list backend/Override.sln package --vulnerable --include-transitive` | **PASS** — `Override.Api` has **no vulnerable packages**; `Override.Tests` has **no vulnerable packages** |
| `npm audit` (in `frontend/`) | **PASS** — **`found 0 vulnerabilities`** |

---

## 3. Supabase JWT & JWKS Discovery Verification

Performed a safe, read-only metadata probe using `Supabase:Url` from User Secrets (project URL, ref, and raw key material were **not** printed):

| Endpoint | HTTP Status | Verified Metadata |
|---|---|---|
| `/auth/v1/.well-known/openid-configuration` | **`200 OK`** | `has_issuer=True`, `has_jwks_uri=True`, `issuer_matches_auth_v1=True`, `jwks_matches_wellknown=True` |
| `/auth/v1/.well-known/jwks.json` | **`200 OK`** | `key_count=1`, `keys=[EC:ES256]` |

**Conclusion:**
- Standard OpenID discovery and JWKS endpoints are both live and match `Program.cs` (`Authority = "{Supabase:Url}/auth/v1"`, `ValidIssuer = "{Supabase:Url}/auth/v1"`, `ValidAudience = "authenticated"`).
- The project uses asymmetric **ECDSA P-256 (`ES256`)** signing keys — compatible with `ValidAlgorithms = [SecurityAlgorithms.EcdsaSha256, SecurityAlgorithms.RsaSha256]` while strictly rejecting `none` and legacy symmetric `HS256`.
- No service-role key or JWT secret is required.

---

## 4. `setup-runtime-role.sql` Security Review & Hardening

File updated: [setup-runtime-role.sql](file:///f:/Override/backend/sql/setup-runtime-role.sql)

| Control | Status |
|---|---|
| Role attributes (`LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOREPLICATION NOINHERIT`) | **PASS** |
| No hardcoded password (`<STRONG_RANDOM_PASSWORD>` placeholder only) | **PASS** |
| `PUBLIC` revoked on `override` schema, tables, sequences, functions, and default privileges | **PASS** (hardened) |
| `anon` and `authenticated` revoked on `override` schema, tables, sequences, functions, and default privileges | **PASS** (hardened) |
| `override_app_runtime` granted only `USAGE` on `override` (`CREATE` explicitly revoked) | **PASS** |
| `override_app_runtime` granted only `SELECT, INSERT, UPDATE, DELETE` (`TRUNCATE, REFERENCES, TRIGGER` revoked) | **PASS** (hardened) |
| `override_app_runtime` cannot execute migrations (`INSERT/UPDATE/DELETE` revoked on `override."__EFMigrationsHistory"`, no schema `CREATE`, no database `CREATE/TEMPORARY`) | **PASS** (hardened) |
| `override_app_runtime` blocked from `public` `CREATE` and Supabase-managed schemas (`auth`, `storage`, `realtime`, `vault`, `supabase_functions`, `graphql`, `graphql_public`) | **PASS** (hardened) |
| Read-only `has_schema_privilege` / `has_table_privilege` verification queries included for Checkpoint B | **PASS** (added) |

---

## 5. `initial-migration.sql` Review

File reviewed & regenerated: [initial-migration.sql](file:///f:/Override/backend/sql/initial-migration.sql)

| Check | Result |
|---|---|
| All application tables qualified in `override` schema | **PASS** (18 application tables + `override."__EFMigrationsHistory"`) |
| Foreign keys & delete behaviors (`RESTRICT`/`CASCADE`/`SET NULL`) | **PASS** |
| Unique constraints & partial unique index (`ix_lessons_single_active_published`) | **PASS** |
| PostgreSQL 17 types (`uuid`, `jsonb`, `timestamp with time zone`, `date`, `bigint`, `double precision`, `character varying`) | **PASS** |
| Identifier length limit (<= 63 chars, incl. `IX_user_section_progress_UserId_TopicId_DifficultyLevel_Lesson~`) | **PASS** |
| Idempotent `DO $EF$ ... IF NOT EXISTS` guards + `START TRANSACTION` / `COMMIT` | **PASS** |
| `ProductVersion` consistency | **FIXED** — regenerated so line 660 now records **`'10.0.15'`** (matching aligned EF Core `10.0.15`) |

---

## 6. Build and Test Results

| Check | Result |
|---|---|
| `dotnet test backend/Override.sln` | **PASS** (`10 passed, 0 failed, 0 skipped` in `10s`; zero `NU1903` warnings, zero `MSB3277` warnings) |
| `dotnet list backend/Override.sln package --vulnerable --include-transitive` | **PASS** (`0` vulnerable packages) |
| `cd frontend && npm run build` | **PASS** (`tsc && vite build`, `0` errors in `11.43s`) |
| `cd frontend && npm audit` | **PASS** (`found 0 vulnerabilities`) |

---

## 7. Remaining Items / Blockers Before Checkpoint B

1. **No security blockers remain** for Checkpoint B database activation.
2. **Manual Supabase dashboard confirmation (Checkpoint B prerequisite):**
   - Confirm `override` is **not** added under **Project Settings → API → Exposed schemas**.
   - Configure Auth redirect URLs (`http://localhost:5173`, `http://localhost:5173/login`, `http://localhost:5173/reset-password`).
   - Keep email verification enabled.
3. **Non-blocking optimization note:** Vite still prints its chunk-size notice (`dist/assets/index-*.js` at `771.89 kB` / `225.00 kB` gzip; Mermaid remains lazy-loaded). Route-level code splitting can be added later if desired.

---

## 8. Stop Condition

No migrations were applied, no database roles were created, and no live Supabase settings were modified. Waiting for your explicit approval before proceeding to **Checkpoint B**.
