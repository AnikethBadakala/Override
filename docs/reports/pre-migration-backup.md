# OVERRIDE — Pre-Migration Database Backup Report

Date: 2026-12-25  
Status: **VERIFIED** (read-only backup completed; no database changes, no migrations applied, nothing deployed, no credentials exposed).

---

## 1. Backup Artifact Metadata

| Field | Value |
|---|---|
| Backup Location | `F:\Override-Backups\override_pre_upgrade_20261225_113700.dump` |
| Checksum File | `F:\Override-Backups\override_pre_upgrade_20261225_113700.dump.sha256` |
| Stored Outside Git Repo | Yes (`F:\Override-Backups\` is outside `F:\Override\`) |
| Format | PostgreSQL custom archive (`--format=custom --no-owner --no-privileges`) |
| Schema Backed Up | `override` (complete schema, tables, constraints, indexes, data, EF migration history) |
| Size | `992,061` bytes (`968.81 KB`) |
| SHA256 Checksum | `742864C51E07CD2F8840B3D20D14740CCFA69BA8FEA2A53C86A861F13DABD4F4` |
| `pg_dump` Exit Code | `0` |
| `pg_restore --list` Exit Code | `0` (`149` TOC lines) |

---

## 2. Client Tooling & TLS Verification

| Item | Details |
|---|---|
| PostgreSQL Client Version | `17.12` (official EnterpriseDB Windows x64 binaries extracted to `F:\Override-Tools\pgsql17\pgsql\bin`) |
| Target Server Version | `PostgreSQL 17.12 on aarch64-unknown-linux-gnu` (exact major/minor match) |
| Connection Source | Existing privileged `ConnectionStrings:DefaultConnection` from .NET User Secrets (`a90e51b8-a5c2-4e06-9caf-be4fb391fd34`) |
| Credential Handling | Passed solely via scoped process environment variables (`PGHOST`, `PGPORT`, `PGDATABASE`, `PGUSER`, `PGPASSWORD`), scrubbed in `finally`; never printed or committed |
| TLS Mode | `PGSSLMODE=verify-full` (matching `SSL Mode=VerifyFull` in `DefaultConnection`) |
| Root CA Certificate | `F:\Override-Certificates\prod-ca-2021.crt` (`PGSSLROOTCERT`) |

> **Note on `pg_stat_ssl`:** The remote session pooler terminates client TLS before forwarding internally, so `pg_stat_ssl` reports `f` on the backend socket. The client connection from this machine strictly enforced `verify-full` against `prod-ca-2021.crt`.

---

## 3. Archive Contents Verification (`pg_restore --list`)

| Object Type | Count |
|---|---:|
| `SCHEMA` | 1 |
| `TABLE` | 20 |
| `TABLE DATA` | 20 |
| `CONSTRAINT` | 20 |
| `FK CONSTRAINT` | 29 |
| `INDEX` | 44 |

Confirmed `override."__EFMigrationsHistory"` entries in archive:
- `TABLE override __EFMigrationsHistory`
- `TABLE DATA override __EFMigrationsHistory`
- `CONSTRAINT override __EFMigrationsHistory PK___EFMigrationsHistory`

---

## 4. Pre-Migration Read-Only Database Baseline

### EF Migration History
| Migration ID | Product Version |
|---|---|
| `20261224130559_InitialOverrideSchema` | `10.0.15` |
| `20261224144214_WidenCatalogNodeSubtopicName` | `10.0.15` |

### Baseline Row Counts
| Table / Metric | Row Count |
|---|---:|
| `assessment_attempts` | 1 |
| `bookmarks` | 1 |
| `catalog_nodes` | 15,848 |
| `lessons` | 1 |
| `lessons_active_published` | 1 |
| `personal_notes` | 1 |
| `revision_schedules` | 0 |
| `user_activity` | 7 |
| `user_profiles` | 2 |
| `user_section_progress` | 4 |
| `user_topic_progress` | 2 |
| `user_xp_transactions` | 4 |

---

## 5. Required Database Roles & Grants

### Schema Owner / Privileged Role
- **Schema:** `override`
- **Owner:** `postgres`
- **Verified Schema ACL:** `{postgres=UC/postgres,override_app_runtime=U/postgres}`
- Used strictly for migrations, backups (`pg_dump`), and recovery (`pg_restore`).

### Restricted Runtime Role (`override_app_runtime`)
Verified live role flags:
- `rolcanlogin = t`
- `rolsuper = f`
- `rolcreatedb = f`
- `rolcreaterole = f`
- `rolinherit = f`
- `rolbypassrls = f`

Because the backup was created with `--no-owner --no-privileges`, after any restore you **must** re-apply least-privilege grants using [setup-runtime-role.sql](file:///F:/Override/backend/sql/setup-runtime-role.sql):
1. Revoke all privileges on schema `override`, its tables, sequences, and functions (and default privileges) from `PUBLIC`, `anon`, and `authenticated`.
2. Grant `USAGE` only (never `CREATE`) on schema `override` to `override_app_runtime`.
3. Grant `SELECT, INSERT, UPDATE, DELETE` only (no `TRUNCATE`, `REFERENCES`, `TRIGGER`) on all tables in `override` to `override_app_runtime`.
4. Grant `USAGE, SELECT` on all sequences in `override` to `override_app_runtime`.
5. Restrict `override."__EFMigrationsHistory"` to `SELECT` only for `override_app_runtime`.
6. Reset default privileges in `override` to match the above.

---

## 6. Recovery Steps

### Pre-Restore Checklist
1. Verify checksum before restoring:
   ```powershell
   Get-FileHash -Path 'F:\Override-Backups\override_pre_upgrade_20261225_113700.dump' -Algorithm SHA256
   # Expected: 742864C51E07CD2F8840B3D20D14740CCFA69BA8FEA2A53C86A861F13DABD4F4
   ```
2. Verify archive readability:
   ```powershell
   & 'F:\Override-Tools\pgsql17\pgsql\bin\pg_restore.exe' --list 'F:\Override-Backups\override_pre_upgrade_20261225_113700.dump'
   ```
3. Temporarily stop or disconnect application traffic (Render backend) so no writes occur during restore.
4. Connect using the privileged `DefaultConnection` credentials passed via environment variables (`PGHOST`, `PGPORT`, `PGDATABASE`, `PGUSER`, `PGPASSWORD`, `PGSSLMODE=verify-full`, `PGSSLROOTCERT=F:\Override-Certificates\prod-ca-2021.crt`).

### Restore Procedure (Full `override` Schema)
1. **Clean & Restore** (recommended to restore to a staging/empty database first to validate before touching production):
   ```powershell
   & 'F:\Override-Tools\pgsql17\pgsql\bin\pg_restore.exe' `
     --clean --if-exists `
     --no-owner --no-privileges `
     --single-transaction `
     --schema=override `
     'F:\Override-Backups\override_pre_upgrade_20261225_113700.dump'
   ```
2. **Re-apply Roles & Least-Privilege Grants:**
   - Run [setup-runtime-role.sql](file:///F:/Override/backend/sql/setup-runtime-role.sql) using the privileged owner role (`postgres`).
   - Run its read-only verification queries (Section 8) to confirm `override_app_runtime` has only DML access and `PUBLIC`, `anon`, and `authenticated` have zero access to `override`.
3. **Verify Restored Data:**
   - Confirm `override."__EFMigrationsHistory"` contains only the 2 baseline migrations (`20261224130559_InitialOverrideSchema`, `20261224144214_WidenCatalogNodeSubtopicName`).
   - Compare table row counts against Section 4 above.
   - Re-check backend health endpoints (`/api/health` and `/api/health/ready`) after re-enabling traffic.

### Rollback Caution
- Never commit `.dump` or `.sha256` files containing production data to GitHub.
- Store an additional encrypted off-machine copy of `F:\Override-Backups\override_pre_upgrade_20261225_113700.dump` before applying the production upgrade.

---

**Stopped here as requested.** No database modifications were made, no migrations were applied, and no deployment was triggered.
