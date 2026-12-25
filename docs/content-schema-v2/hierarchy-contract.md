# OVERRIDE Hierarchical Knowledge Organization Contract (Schema V2.1)

## 1. Schema Versions & Backward Compatibility

| Version | Status | Description |
| --- | --- | --- |
| `1.0` | Legacy supported | Catalog-bound lessons (`OVR-...` topic IDs). |
| `2.0` | Fully supported | Independent flat topic packages (`sections[]` per level). |
| `2.1` | Current | Backward-compatible superset adding optional `topicScope`, `chapters[]`, recursive `subtopics[]`, and extended subtopic-level section `kind` values. |

- Existing valid V2.0 JSON files continue to import and render without modification.
- Existing topics are **never** automatically classified or converted into hierarchies.
- All three difficulty levels (`beginner`, `intermediate`, `advanced`) remain independent and may have completely different chapter/subtopic structures.

## 2. Topic Scope Classifications

- `focused`: Single concept; typically uses direct `sections[]`.
- `comprehensive`: Broad technology (e.g., Entity Framework Core, C#, React, Docker, Kubernetes); organized with `chapters[]` and nested `subtopics[]`.
- `hybrid`: Concept needing both an overall introduction (direct `sections[]`) and substantial subtopics (`chapters[]`).

## 3. Identifier & Hierarchy Rules

- Every chapter, subtopic, learning section, content block, and assessment question must have a **stable, unique `id`** within the topic package.
- Chapter/subtopic IDs must match `^[A-Za-z0-9][A-Za-z0-9._:-]{0,119}$`.
- IDs cannot collide between chapters/subtopics and learning sections.
- Every chapter or subtopic must contain at least one direct learning section or child subtopic.
- Every difficulty level must contain at least one direct section or chapter, plus its mandatory `assessment` (minimum 3 questions).
- Circular references (an ancestor ID repeated in a descendant) are rejected.

## 4. Technical Limits

| Limit | Value |
| --- | --- |
| Maximum nesting depth | `4` (Chapter = 1, Subtopic = 2, Nested = 3, Deeper = 4) |
| Maximum chapters per level | `50` |
| Maximum child subtopics per node | `50` |
| Maximum total chapter/subtopic nodes per level | `400` |
| Maximum learning sections per level | `500` |
| Maximum lesson file size | `5 MB` |

## 5. Progress Tracking & Aggregation Rules

- Completion is persisted strictly at the **leaf learning section** level (`UserSectionProgress` keyed by `UserId`, `TopicId`, `DifficultyLevel`, `LessonRevision`, `SectionId`).
- Parent chapters and subtopics aggregate progress strictly from their unique descendant leaf sections (`completed / total`).
- Parent and child completion are **never double-counted**.
- Opening a chapter never automatically marks its children complete.
- Revising a topic creates a new revision; new or materially changed sections never automatically inherit completion from previous revisions.

## 6. Search & Bookmarks

- Within-topic search indexes chapter/subtopic titles (`HierarchyPath`), section titles, objectives, markdown, code examples, exercises, interviews, flashcards, PDF titles, and MCQ question stems (never assessment answer keys).
- Search results display the full hierarchy path (e.g., `Loading Strategies → Lazy Loading`).
- Global search remains restricted to topic discovery.
- Section bookmarks snapshot both `SectionTitle` and `HierarchyPath` so removed/archived sections degrade gracefully without broken links.
