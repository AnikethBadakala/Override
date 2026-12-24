# OVERRIDE — Manual Cloud Deployment Guide (Free Tier)

Deploy OVERRIDE using **Supabase** (PostgreSQL), **Render** (.NET 10 Docker Web Service), and **Cloudflare Pages** (React/Vite + same-origin `/api/*` Pages Function proxy) on the free tier (`*.pages.dev`). No custom domain or paid plan is required.

> **Important:** Use **placeholders only** below. Never commit real secrets, Access IDs, connection strings, or `.crt` files to Git.

---

## 0. Generate One Shared Proxy Secret (Once)

Generate a random 32-byte base64 secret locally (you will paste the **same** value into both Render and Cloudflare Pages):

**PowerShell:**
```powershell
$b = New-Object byte[] 32; [System.Security.Cryptography.RandomNumberGenerator]::Fill($b); [Convert]::ToBase64String($b)
```

**macOS / Linux / OpenSSL:**
```bash
openssl rand -base64 32
```

Save this temporarily as `<PROXY_SHARED_SECRET>`.

---

## 1. Supabase Certificate (VerifyFull)

1. Open your **Supabase Dashboard → Project Settings → Database**.
2. Under **SSL Configuration**, download the Supabase Root CA certificate (`prod-ca-2021.crt`).
3. Verify your existing database already has:
   - Applied EF Core migrations (`InitialOverrideSchema`, `WidenCatalogNodeSubtopicName`).
   - The restricted `override_app_runtime` PostgreSQL role (no `CREATE` / `TRUNCATE`, read-only `__EFMigrationsHistory`).
   - Existing `override.user_profiles` accounts and catalog/lesson rows.
4. Copy your **Session pooler** connection string (`Port 5432`) for the restricted runtime role:
   ```text
   Host=<POOLER_HOST>;Port=5432;Database=postgres;Username=override_app_runtime.<PROJECT_REF>;Password=<RUNTIME_DB_PASSWORD>;SSL Mode=VerifyFull;Root Certificate=/etc/secrets/prod-ca-2021.crt;Maximum Pool Size=5
   ```
   > **Note:** On Render, Secret Files are mounted at `/etc/secrets/<filename>`.

---

## 2. Deploy Backend to Render (Free Tier Docker)

1. Push your repository to GitHub (confirm `.env`, `.env.local`, and `*.crt` are gitignored).
2. In **Render Dashboard → New → Web Service**:
   - Connect your GitHub repository.
   - **Name:** `override-api` (or any name)
   - **Runtime:** `Docker`
   - **Instance Type:** `Free`
   - **Root Directory:** `backend`
   - **Dockerfile Path:** `./Dockerfile`
   - **Docker Build Context Directory:** `.`
   - **Health Check Path:** `/api/health/ready`
   *(Alternatively, use **New → Blueprint** with the included [render.yaml](file:///f:/Override/render.yaml).)*
3. Under **Secret Files**, add:
   - **Filename:** `prod-ca-2021.crt`
   - **Contents:** Paste the full contents of the downloaded Supabase Root CA certificate.
4. Under **Environment Variables**, add:

| Variable Name | Value |
|---|---|
| `ASPNETCORE_ENVIRONMENT` | `Production` |
| `Auth__CrossOriginCookies` | `false` |
| `Auth__SessionHours` | `12` |
| `Auth__AccessIdHmacKey` | `<YOUR_EXISTING_BASE64_32_BYTE_HMAC_KEY>` *(DO NOT regenerate if keeping existing users!)* |
| `ConnectionStrings__RuntimeConnection` | `Host=<POOLER_HOST>;Port=5432;Database=postgres;Username=override_app_runtime.<PROJECT_REF>;Password=<RUNTIME_DB_PASSWORD>;SSL Mode=VerifyFull;Root Certificate=/etc/secrets/prod-ca-2021.crt;Maximum Pool Size=5` |
| `Cors__AllowedOrigins__0` | `https://<YOUR_PROJECT>.pages.dev` *(update once Cloudflare assigns your URL; no trailing slash)* |
| `Proxy__SharedSecret` | `<PROXY_SHARED_SECRET>` |

5. Click **Create Web Service** and wait for the build to go live.
6. Copy your Render service URL: `https://<YOUR_RENDER_SERVICE>.onrender.com`.

> Do **not** set `ConnectionStrings__DefaultConnection` on Render. The production app strictly requires `RuntimeConnection` and never runs migrations automatically.

---

## 3. Deploy Frontend + `/api/*` Proxy to Cloudflare Pages

1. In **Cloudflare Dashboard → Workers & Pages → Create → Pages → Connect to Git**.
2. Select your GitHub repository and configure:
   - **Project name:** `<YOUR_PROJECT>` (gives you `https://<YOUR_PROJECT>.pages.dev`)
   - **Production branch:** `main`
   - **Framework preset:** `Vite` (or `None`)
   - **Root directory:** `frontend`
   - **Build command:** `npm run build`
   - **Build output directory:** `dist`
3. Under **Settings → Environment Variables** (add for **Production**):

| Variable Name | Type | Value |
|---|---|---|
| `BACKEND_ORIGIN` | Plaintext | `https://<YOUR_RENDER_SERVICE>.onrender.com` *(no trailing slash)* |
| `OVERRIDE_PROXY_SECRET` | **Encrypt / Secret** | `<PROXY_SHARED_SECRET>` *(exact match to Render's `Proxy__SharedSecret`)* |

> **Do NOT set `VITE_API_BASE_URL` in Cloudflare Pages.** Leaving it unset ensures all browser requests use same-origin relative `/api/*`, routed through [frontend/functions/api/[[path]].ts](file:///f:/Override/frontend/functions/api/%5B%5Bpath%5D%5D.ts).

4. Trigger a deploy (or **Save and Deploy**).
5. Go back to **Render → Environment Variables** and confirm `Cors__AllowedOrigins__0` matches your exact `https://<YOUR_PROJECT>.pages.dev` URL (no trailing slash). Save to trigger a quick restart if changed.

---

## 4. Production Cookie Configuration

Because Cloudflare Pages serves both the React app and `/api/*` on the **same origin** (`https://<YOUR_PROJECT>.pages.dev`):
- `Auth__CrossOriginCookies` is `false`.
- Session cookie flags are automatically: `HttpOnly`, `Secure`, `SameSite=Lax`, `Path=/`, `IsEssential=true`.
- CSRF protection (`X-Override-Requested-With: 1` + strict `Origin` check) remains active on all state-changing `/api/*` requests.

---

## 5. Post-Deployment Verification Checklist

1. **Direct Render health check (should succeed):**
   - `https://<YOUR_RENDER_SERVICE>.onrender.com/api/health` → `200 OK`, `"status":"healthy"`, `"version":"1.0.0"`.
   - `https://<YOUR_RENDER_SERVICE>.onrender.com/api/health/ready` → `200 OK`, `"database":"connected"`.
2. **Direct Render origin protection (should block):**
   - `https://<YOUR_RENDER_SERVICE>.onrender.com/api/me` → `403 Forbidden` (`Direct origin access is forbidden.`).
3. **Proxied Cloudflare Pages health check (should succeed):**
   - `https://<YOUR_PROJECT>.pages.dev/api/health/ready` → `200 OK`, `"database":"connected"`.
   - Response headers include `Cache-Control: no-store, no-cache, must-revalidate, private`.
4. **SPA route fallback:**
   - Directly refresh `https://<YOUR_PROJECT>.pages.dev/library` and `/my-learning` → loads app cleanly (no `404`).
5. **Authentication & Core Flows:**
   - Sign in with your existing **Admin** Access ID → confirm **API Online**, Dashboard live stats, 38 rotating quotes, Admin User Management, Content & Catalog, and Topic Suggestions.
   - Open DevTools → Application → Cookies → confirm `override_session` has `HttpOnly`, `Secure`, `SameSite=Lax`.
   - Sign in with your existing **Learner** Access ID → confirm Admin nav is hidden, `/api/admin/*` returns `403`, Learning Workspace progress/assessment/notes/bookmarks persist across reloads and devices.
6. **Free-tier reminder:**
   - Render free tier spins down after ~15 minutes idle (first request takes ~1 minute to wake up).
   - Supabase free tier pauses after 7 days of low activity (manual resume available in dashboard).
