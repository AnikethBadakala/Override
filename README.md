# OVERRIDE

**Surpass Your Limits.**

OVERRIDE is a gamified learning platform for software engineering.  
It is live at: **https://override-17g.pages.dev**

---

## What's Inside

1. **Dashboard** — See your streak, progress, and quick stats.
2. **Library** — Browse engineering topics and lessons.
3. **Learning Workspace** — Read lessons, view diagrams, try interactive simulations, and take quizzes.
4. **My Learning** — Track your saved and completed lessons.
5. **Admin** — Manage access and content (admin only).

Light and dark themes, works on desktop and mobile.

---

## How It's Built

- **Frontend:** React + TypeScript + Vite → hosted on **Cloudflare Pages**
- **Backend:** ASP.NET Core (.NET 10) → hosted on **Render** (Docker)
- **Database:** PostgreSQL → hosted on **Supabase**

```text
Override/
├── frontend/     # The website (React + Vite)
├── backend/      # The API (.NET 10)
├── docs/         # Deployment guide and reports
└── render.yaml   # Render hosting config
```

---

## Run It Locally

You need **Node.js 20+** and **.NET 10 SDK**.

### 1. Start the backend
```bash
dotnet run --project backend/Override.Api
```
Runs at `http://localhost:5180` (health check: `/api/health`).

### 2. Start the frontend
Open a second terminal:
```bash
cd frontend
npm install
npm run dev
```
Runs at `http://localhost:5173`.

> Keep secrets and `.env.local` files out of git.

---

## Build

```bash
# Frontend
cd frontend && npm run build

# Backend
dotnet build backend/Override.sln
```

---

## Deployment

- Frontend deploys automatically to **Cloudflare Pages** whenever you push to `main`.
- For full setup instructions (Supabase, Render, Cloudflare), see [docs/deployment-guide.md](docs/deployment-guide.md).
