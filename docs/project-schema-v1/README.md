# AI Project Lab — Schema V1.0 Documentation

This directory defines the actual implemented contract for OVERRIDE's **AI Project Lab** module (`schemaVersion: "1.0"`).

## Files in this directory

- `project.schema.json` — JSON Schema (Draft 2020-12) for project packages.
- `sample-project.json` — Minimal structurally complete sample containing both `dotnet` and `python` implementations.
- `import-guide.md` — Admin import, update, revision, and publishing workflow.
- `supported-content-blocks.md` — Safe content block types supported by the renderer.
- `source-package-guide.md` — ZIP security validation, checksums, persistence, and download behavior.
- `project-validation-rules.md` — Exact backend validation rules enforced by `ProjectService`.

## Core Principles

- **Guide-only boundary**: Projects instruct learners to build locally; OVERRIDE never executes code, runs tests, hosts models, or provisions cloud resources.
- **Complete independence**: AI Project Lab has its own database tables (`project_*`), APIs (`/api/projects/*`), and navigation entry — zero dependencies on Knowledge Library topics or Master Catalog IDs.
- **Dual language**: Every project defines both `dotnet` (C#/.NET) and `python` tracks with React as the frontend where applicable.
- **Zero-cost requirement**: `costGuide.hasZeroCostPath` must be `true`.
