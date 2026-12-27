# OVERRIDE Universal Knowledge Tagged Markdown Specification (`formatVersion: "1.0"`)

The Universal Knowledge Tagged Markdown format is the single authoring format for all new **OVERRIDE Knowledge Library** content. It removes the mandatory Beginner / Intermediate / Advanced duplication while supporting focused flat topics, comprehensive hierarchical subjects, problem-driven guides, reference-style docs, and interview preparation.

When imported, the deterministic parser (`KnowledgeMarkdownParser`) converts the `.md` file into canonical Schema V3.0 JSON (`schemaVersion: "3.0"`).

---

## 1. File Constraints

- Encoding: strict UTF-8 (optional BOM stripped; binary NUL bytes rejected).
- Maximum size: `5 MB`.
- Maximum lines: `100,000`.
- Maximum YAML front matter lines: `500`.
- Maximum structural/inline directives: `5,000`.
- Security: executable HTML (`<script>`, `<iframe>`, `<object>`, `<embed>`, `<form>`, `javascript:`, `onerror=`, etc.) outside fenced code blocks is rejected.

---

## 2. YAML Front Matter

Every document must start with `---` on line 1 and close with `---`.

| Key | Required | Type | Notes |
| --- | --- | --- | --- |
| `formatVersion` | Yes | String | Must be `"1.0"`. |
| `title` | Yes | String | Max 300 chars. |
| `shortDescription` (or `description`) | Yes | String | Concise summary. |
| `category` | No | String | Suggested category name. |
| `collection` | No | String | Optional sub-group/collection. |
| `tags` | No | Array of strings | Inline `[a, b]` or indented `- a` list. |
| `estimatedMinutes` | No | Positive integer | Total estimated study time. |
| `prerequisites` | No | Array of strings | Optional prerequisite topics. |
| `relatedTopics` | No | Array of strings | Optional related topics. |
| `sources` | No | Array of strings | Optional source references. |

---

## 3. Adaptive Structural Directives

Structural directives are HTML comments on their own line outside fenced code blocks (` ``` ` or `~~~`). Identifiers must be **unique lowercase kebab-case** (`^[a-z0-9]+(?:-[a-z0-9]+)*$`, max 120 chars).

| Directive | Required | Parent | Notes |
| --- | --- | --- | --- |
| `<!-- @chapter: chapter-id -->` | Optional | Root | Followed by `# Chapter Title`. Use for comprehensive subjects. |
| `<!-- @concept: concept-id -->` | Optional | `@chapter` | Followed by `## Concept Title`. Groups related sections under a chapter. |
| `<!-- @section: section-id \| label: Optional Label -->` | Required for trackable content | Root, `@chapter`, or `@concept` | Followed by a Markdown heading. Optional `label` (e.g., `Fundamental`, `Deep Dive`, `Practical`, `Production`, `Interview`, `Troubleshooting`). |

Rules:
- Directives inside fenced code blocks are ignored and preserved verbatim.
- Content outside any `@section` directive (other than chapter/concept title & single description line) fails validation as `UNMAPPED_CONTENT`.
- Empty sections, empty concepts, and empty chapters are rejected.
- Do not add manual structural numbering (`1.`, `2.1`) to headings; the workspace handles layout and numbering.

---

## 4. Supported Content & Inline Directives

Ordinary Markdown works directly without directives: paragraphs, headings, lists, Markdown tables, fenced code blocks (with language tag and optional `file=...`), and `mermaid` fenced code blocks.

Optional inline directives inside a `@section`:

- `<!-- @callout: Title | tone: info|warning|tip|danger -->`
- `<!-- @note: Title -->`
- `<!-- @checklist: Title -->` (with `- item` lines)
- `<!-- @exercise: Title -->`
- `<!-- @interview: Question -->`
- `<!-- @flashcard: Prompt -->`
- `<!-- @quiz: Question -->` (with `- [ ]` incorrect options, `- [x]` correct option, optional `Explanation: ...`)

---

## 5. Backward Compatibility & Progress Preservation

- Existing `schemaVersion: "1.0"` (topic-based JSON), `"2.0"` (flat JSON), and `"2.1"` (hierarchical JSON) content remains supported and continues to display its original difficulty selector.
- Universal Tagged Markdown content (`schemaVersion: "3.0"`) has **no difficulty selector** and does **not** invent hidden difficulty levels.
- Section completion is tracked by stable `topicId` + `sectionId`. Renaming or reordering sections preserves completion when identifiers remain unchanged.
- Removed sections retain historical records in the database without inflating current completion percentages.

---

## 6. AI Project Lab Metadata-Only Revision Retention

- Only the current active published project revision and necessary unpublished replacement drafts retain canonical JSON, source Markdown, and attached package blobs.
- On successful publication of a replacement revision, superseded published revisions are purged to metadata-only (`PayloadPurged = true`, `DocumentJson = "{}"`).
- Package blobs are deleted only when their SHA-256 checksum is no longer referenced by any active published or unpublished draft revision.
- Purged revisions cannot be previewed, restored, or downloaded.
