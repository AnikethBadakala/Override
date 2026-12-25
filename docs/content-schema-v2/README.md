# OVERRIDE Content Schema V2.0

Content Schema V2.0 is the JSON import contract for **independent, self-contained learning topics** in OVERRIDE.

Unlike Content Schema V1.0 (preserved unchanged at [`../content-schema/lesson.schema.json`](../content-schema/lesson.schema.json)), V2.0 removes all mandatory dependencies on Master Catalog V11 identifiers.

## Files in this directory

- [`lesson.schema.json`](lesson.schema.json) — JSON Schema Draft 2020-12 contract.
- [`sample-topic.json`](sample-topic.json) — Fully valid structural validation fixture with all three difficulty levels (`beginner`, `intermediate`, `advanced`) and valid assessments.
- [`import-guide.md`](import-guide.md) — Step-by-step administrator import guide (Mode A, Mode B, Bulk Import, troubleshooting).

## Root Properties

| Property | Required | Type | Description |
| --- | --- | --- | --- |
| `schemaVersion` | Yes | `"2.0"` | Contract version identifier. |
| `title` | Yes | `string` | Arbitrary non-empty topic title. Titles are not unique keys. |
| `description` | Yes | `string` | Summary of what the topic covers. |
| `category` | No | `string` | Suggested category name (confirmed by Admin during import). |
| `collection` | No | `string` | Suggested collection name within the category (confirmed by Admin during import). |
| `tags` | Yes | `string[]` | Zero or more searchable topic tags. |
| `sources` | Yes | `{ name, locator }[]` | At least one source reference (no resource registry IDs required). |
| `levels` | Yes | `Level[3]` | Exactly three distinct levels: `beginner`, `intermediate`, `advanced`. |

## Removed Mandatory External Identifiers

V2.0 packages **must not** include (and do not require):

- `topicId`
- `revision`
- `coveredSubtopicIds`
- `prerequisiteIds`
- `catalogNodeId`
- `parentCatalogId`

Permanent topic identifiers (`TOP-XXXXXXXXXXXXXXXX` for new topics, or preserved `OVR-XXXXXXXXXXXXXXXX` for legacy topics) and sequential revision numbers are assigned exclusively by the backend.

## Difficulty Levels

| Identifier | Experience Label (Informational) |
| --- | --- |
| `beginner` | Up to 2 Years of Experience |
| `intermediate` | 3–5 Years of Experience |
| `advanced` | 8+ Years of Experience |

Each level independently contains: `level`, `objectives` (>=1), `estimatedMinutes` (>=1), `sections` (>=1, unbounded max), and `assessment` (`passPercent` 1–100, `questions` >=3).

## Supported Section Kinds

`what`, `why`, `how`, `examples`, `deep-dive`, `common-mistakes`, `practice`, `interview`, `summary`.

Multiple sections within the same level may share the same `kind`, and section counts are not limited to nine. `id` must be unique **within the lesson document** (not globally across topics).

## Supported Content Block Types

All nine existing block types are preserved with identical validation rules:

1. `markdown` (`id`, `type`, `text`)
2. `code` (`id`, `type`, `language`, `code`, `explanation`, `runInstructions`)
3. `mermaid` (`id`, `type`, `diagram`, `description`)
4. `exercise` (`id`, `type`, `scenario`, `requirements[]`, `hints[]`, `solution`)
5. `interview` (`id`, `type`, `question`, `answer`)
6. `flashcard` (`id`, `type`, `front`, `back`)
7. `simulation` (`id`, `type`, `component`: `"cap-partition-v1"`, `config`: `{ initialValue, updatedValue }`)
8. `mcq` (`id`, `type`, `question`)
9. `pdf` (`id`, `type`, `assetKey`, `title`) — path traversal rejected; storage upload remains deferred.

Arbitrary HTML and executable JavaScript are not allowed.

## Identifier Rules

- Section IDs (`section.id`): unique within the single lesson JSON document.
- Block IDs (`block.id`): unique within the single lesson JSON document.
- Question IDs (`question.id` across `mcq` blocks and `assessment.questions`): unique within the single lesson JSON document.
- Overlapping concepts, identical section titles, and identical question wording across *different* topics are fully allowed.

## Upload Limits

- **5 MB** per JSON file
- **20 files** per bulk batch
- **30 MB** per HTTP request

## Backward Compatibility (V1.0)

Content Schema V1.0 remains fully supported alongside V2.0. Existing V1.0 lessons (including the CAP Theorem pilot lesson) render, assess, and persist progress unchanged.
