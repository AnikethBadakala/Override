# OVERRIDE

**Surpass Your Limits.**

OVERRIDE is a gamified, interactive software engineering learning platform built as a simple modular monolith in a monorepo.

> **Status:** Phase 1 complete (project initialization and foundation). Database, authentication, learning features, and final UI are intentionally deferred to later phases.

## Planned Application Screens

1. Dashboard
2. Library
3. Learning Workspace
4. My Learning
5. Admin

## Tech Stack

- **Frontend:** React, TypeScript, Vite (hosting target: Cloudflare Pages)
- **Backend:** ASP.NET Core Web API, .NET 10 LTS, C# (hosting target: Render via Docker)
- **Planned Data & Auth:** EF Core + Npgsql, Supabase PostgreSQL, Supabase Auth, Supabase Storage
- **Version Control:** Git & GitHub

## Repository Structure

```text
Override/
├── frontend/                  # React + TypeScript + Vite application
│   ├── src/
│   │   ├── app/               # App shell and top-level styling
│   │   ├── components/        # Shared UI components
│   │   ├── features/          # Feature/screen modules (future phases)
│   │   ├── lib/               # API client and utilities
│   │   └── types/             # Shared TypeScript types
│   ├── .env.example           # Frontend environment variable template
│   └── package.json
├── backend/                   # ASP.NET Core (.NET 10) modular monolith
│   ├── Override.sln
│   ├── Override.Api/
│   │   ├── Configuration/     # CORS and service configuration helpers
│   │   ├── Endpoints/         # Minimal API endpoint mappings
│   │   ├── Modules/           # Domain modules (future phases)
│   │   ├── Program.cs
│   │   ├── appsettings.json
│   │   └── appsettings.Development.json
│   ├── .env.example           # Backend environment variable template
│   └── Dockerfile             # Multi-stage Docker build for Render
├── docs/
│   └── reports/
│       └── phase-01-completion.md
├── .editorconfig
├── .gitignore
└── README.md
```

## Prerequisites

- [Node.js](https://nodejs.org/) 20+ (LTS recommended) and npm
- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)
- Git

## Local Setup

### 1. Environment Variables

Copy the template files if you want to override defaults:

```bash
# Frontend (optional for default local ports)
cp frontend/.env.example frontend/.env.local
```

Backend development defaults are configured in `backend/Override.Api/appsettings.Development.json` and `backend/Override.Api/Properties/launchSettings.json`. See `backend/.env.example` for supported environment variables.

> Never commit `.env`, `.env.local`, or any credentials.

### 2. Run the Backend

From the repository root:

```bash
dotnet run --project backend/Override.Api
```

- Default URL: `http://localhost:5180`
- Health endpoint: `GET http://localhost:5180/api/health`

### 3. Run the Frontend

In a second terminal, from the repository root:

```bash
cd frontend
npm install
npm run dev
```

- Default URL: `http://localhost:5173`
- On load, the app calls `GET http://localhost:5180/api/health` and displays the backend status.

## Build Commands

```bash
# Build frontend
cd frontend && npm run build

# Build backend
dotnet build backend/Override.sln
```
