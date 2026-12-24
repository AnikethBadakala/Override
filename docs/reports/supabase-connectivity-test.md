# OVERRIDE — Supabase Connectivity Test Report

**Date:** 2026-12-24  
**Database Connectivity:** **PASS** (`SSL Mode=VerifyFull`)  
**Backend Health Endpoint:** **PASS** (`200 OK`)

---

## 1. Environment & Package Verification

- **Package installed:** `Npgsql` **`11.0.0`** in `backend/Override.Api/Override.Api.csproj` (compatible with `net10.0`).
- **Permanent code changes:** Only the `Npgsql` package reference was added. `Program.cs` remains untouched; verification ran from a temporary scratch console project sharing the same `UserSecretsId`.
- **.NET User Secrets presence check (values redacted):**
  - `ConnectionStrings:DefaultConnection`: **Present** (`True`)
  - `Supabase:Url`: **Present** (`True`)
  - `Supabase:Audience`: **Present** (`True`)
- **Connection profile (non-secret metadata):**
  - Endpoint type: **Supabase Pooler**
  - Port: **`5432`**
  - Configured SSL mode: **`VerifyFull`**
  - `RootCertificate` configured: **`True`** (file exists: **`True`**)
  - `Trust Server Certificate` set: **`False`**

---

## 2. Retest Results (Current)

| Check | Result |
|---|---|
| Database connectivity | **PASS** |
| SSL verification status | **PASS** (`SSL Mode=VerifyFull` — certificate chain & hostname validated) |
| `SELECT 1;` | **`1`** |
| `SELECT current_database();` | **`postgres`** |
| `SELECT version();` | **`PostgreSQL 17.12 on aarch64-unknown-linux-gnu, compiled by gcc (GCC) 15.2.0, 64-bit`** |
| Connection disposal / close | **PASS** (`CONNECTION_STATE_AFTER_CLOSE = Closed`) |
| Backend build (`dotnet build`) | **PASS** (`0 Warning(s)`, `0 Error(s)`) |
| `GET http://localhost:5180/api/health` | **PASS** (`200 OK`, `Access-Control-Allow-Origin: http://localhost:5173`) |

---

## 3. Previous Attempt Summary (Resolved)

- Initial attempt failed TLS handshake with `RemoteCertificateChainErrors` (`UntrustedRoot`) because `RootCertificate` was not configured for the Supabase Root 2021 CA while using `SSL Mode=VerifyFull`.
- Resolved safely by downloading the Supabase Root CA certificate and configuring `Root Certificate` in .NET User Secrets while keeping `SSL Mode=VerifyFull` and `Trust Server Certificate=false`.

---

## 4. Production Note

When deploying to **Render (Docker)** in a later phase, supply the Supabase Root CA certificate securely (secret file or trusted CA installed in the Docker image) so `SSL Mode=VerifyFull` continues to pass without weakening TLS validation.

---

## 5. Stop Condition

No tables, migrations, data writes, or authentication changes were made. No secrets, passwords, or connection strings were printed or committed. Stopped after verification.
