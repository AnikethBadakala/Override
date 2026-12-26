# OVERRIDE — Tagged Markdown Format Specification (`formatVersion: "1.0"`)

OVERRIDE AI Project Lab supports deterministic import of **Tagged Markdown** (`.md` and `.markdown`) files directly into the canonical Project Schema V1.0 JSON structure (`project.schema.json`). Conversion from PDF, HTML, Word, or unstructured documents happens externally; OVERRIDE performs **zero AI-powered document conversion**.

## Workflow

`Upload → Validate → Import as Draft → Publish`

No editable previews, section mapping editors, or drag-and-drop import restructuring are used. Validation errors include line numbers wherever feasible.

## 1. YAML Front Matter (Required)

Must start on line 1 delimited by `---` lines. Parsed by a safe custom subset parser (no arbitrary object construction, no anchors `&`, aliases `*`, custom tags `!`/`!!`, tabs, or multi-document markers).

| Field | Required | Description |
| --- | --- | --- |
| `formatVersion` | Yes | Must be `"1.0"` |
| `title` | Yes | Project title (max 300 chars) |
| `shortDescription` | Yes | Short project description (max 1000 chars) |
| `category` | No | Suggested category name |
| `difficulty` | Yes | Single project level: `beginner`, `intermediate`, or `advanced` |
| `estimatedHours` | Yes | Positive integer (`>= 1`) |
| `tags` | No | Array of string tags |
| `technologies` | No | Array of primary technologies |
| `objectives` | Yes* | Non-empty string array (*or provided via `@section: objectives`) |
| `hasZeroCostPath` | Yes | Must be `true` (or nested under `costGuide.hasZeroCostPath: true`) |
| `costGuide` | No | Optional object: `hasZeroCostPath`, `summary`, `tools[]` (`name`, `tier`, `localAlternative`, `notes`) |
| `requirements` | No | Optional object: `functional[]`, `nonFunctional[]` |
| `dotnetSummary` | No* | Shorthand for `implementations.dotnet.summary` (*or via `@section: implementation-dotnet`) |
| `pythonSummary` | No* | Shorthand for `implementations.python.summary` (*or via `@section: implementation-python`) |

## 2. Structural HTML Comment Directives

Directives are strictly ignored inside fenced code blocks (`` ``` `` or `~~~`).

- `<!-- @section: overview -->` — Maps to `architectureSummary` intro.
- `<!-- @section: prerequisites -->` (optional `| scope: common|dotnet|python`) — Maps to `prerequisites.{scope}` groups (`##` headings create groups; bullets create concepts).
- `<!-- @section: objectives -->` — Bullet list merged into `objectives`.
- `<!-- @section: requirements | kind: functional|nonFunctional -->` — Bullet list mapped to `requirements`.
- `<!-- @section: cost-guide -->` — Maps prose to `costGuide.summary` and Markdown tables to `costGuide.tools`.
- `<!-- @section: architecture -->` — Maps to `architectureSummary`.
- `<!-- @section: implementation-dotnet | part: summary|environmentSetup|repositoryStructure|testingGuide|deploymentGuide -->`
- `<!-- @section: implementation-python | part: summary|environmentSetup|repositoryStructure|testingGuide|deploymentGuide -->`
- `<!-- @section: documentation -->` — Maps to `documentation`.
- `<!-- @section: resources -->` — Bullet list mapped to `resources`.
- `<!-- @milestone: <id> | scope: common|dotnet|python | phase: <Phase Name> | estimatedMinutes: <int> -->`
  - First `#` or `##` heading becomes `milestone.title`.
  - Write clean titles **without** leading sequential numbers or structural labels (e.g., write `# Establish the baseline`, not `# 9. Milestone 0 — Establish the baseline`). OVERRIDE applies sequential numbering automatically and normalizes redundant structural prefixes on import and display while preserving meaningful technical numbers (e.g., `.NET 8`, `pgvector 0.7`, `OAuth 2.0`).
  - Any prose before the first `@task` becomes `milestone.summary`.
  - Phases are completely dynamic and drive project workspace navigation grouping.
- `<!-- @task: <id> | optional: true|false | scope: common|dotnet|python -->`
  - Must appear inside a `@milestone`.
  - First `##`/`###`/`#` heading becomes `task.title`.
  - Write clean task titles without redundant leading numbers (e.g., write `## Configure Docker Compose`, not `## 1. Task 1.1 — Configure Docker Compose`).
  - Content is segmented into `markdown`, `code` (supports `fileName=...` in fence info), and `mermaid` blocks.
- Sub-directives inside a `@task`:
  - `<!-- @expected-output: <Title> -->`
  - `<!-- @challenge: <Title> -->` (recognizes `Requirements:`, `Constraints:`, `Hints:`, `Solution:`)
  - `<!-- @callout: <Title> | tone: info|warning|tip -->`
  - `<!-- @checklist: <Title> -->`
  - `<!-- @note: <Title> -->`
- `<!-- @resource: <key> | name: <Name> | description: <Desc> | kind: <Kind> -->`

## 3. Strict Validation Rules

- UTF-8 only; no NUL bytes; max 5 MB; max 100,000 lines; max 500 front matter lines; max 200 milestones; max 1,000 tasks.
- Rejects documents without valid structural tags, missing metadata, malformed or unsafe YAML, unknown directives/sections, duplicate milestone/task IDs, invalid scopes, tasks outside milestones, empty milestones/tasks, unmapped text outside directives, and unsafe HTML/script content outside fenced code blocks.
- Converted canonical JSON is validated against `ProjectService.ValidateProjectJsonAsync`.

## 4. Progress Preservation & Identifiers

- Keep `@milestone` and `@task` identifiers stable across revisions.
- Renaming milestone or task titles does **not** reset learner progress.
- Progress is keyed by `(UserId, ProjectId, Language, MilestoneId, TaskId)`.
  - **Removed tasks:** Historical completion records remain stored in `override.user_project_task_progress` and are NOT counted toward the active revision's completion percentage.
  - **Moved tasks:** Moving a task ID to a different `milestoneId` creates a new `(MilestoneId, TaskId)` key. Prior completion under the old milestone is preserved as historical archived progress and is **not** silently counted as complete under the new milestone.
- Original uploaded Tagged Markdown files are retained as revision-associated `source_markdown` packages and can be downloaded by administrators from revision history.
