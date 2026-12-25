# Content Import Guide (V2.1, V2.0 & V1.0)

All content imports are **Draft-first** and performed from **Admin → Content Management → Import**. Learners never see imported content until an administrator explicitly publishes it.

## Supported Schema Versions

- **`2.1` (Hierarchical)**: Supports optional `topicScope` (`focused`, `comprehensive`, `hybrid`), `chapters[]`, recursive `subtopics[]` (max depth 4), direct `sections[]`, and extended subtopic-level section kinds. See `lesson-v2.1.schema.json` and `hierarchy-contract.md`.
- **`2.0` (Flat Independent)**: Fully supported with no changes required.
- **`1.0` (Legacy)**: Supported for catalog-bound `OVR-...` topics.

Sample files:
- `sample-focused-topic.json`
- `sample-comprehensive-ef-core.json`
- `sample-hybrid-topic.json`

## Mode A — Create New Independent Topic (V2.0)

Use Mode A when importing a brand-new topic that does not yet exist in the Knowledge Library.

1. Open **Admin → Content & Catalog → Lesson Import**.
2. Choose **Mode A — Create New Topic**.
3. Upload one or more V2.0 `.json` files (up to 20 files, 5 MB each, 30 MB total).
4. Click **Validate** to run full backend schema and safety checks.
5. Inspect the validation summary: title, description, suggested category/collection, difficulty levels, section counts, total estimated minutes, block/question counts, and any **potential duplicate title warnings**.
6. Confirm or change the target **Category** and optional **Collection**. (If a topic already has a similar/identical title and you intentionally want a separate independent topic, check the confirmation box.)
7. Click **Import as Draft**.
8. The backend assigns a permanent `TOP-XXXXXXXXXXXXXXXX` identifier, assigns `Revision 1`, saves the lesson as `Draft`, and marks the topic active in the Knowledge Library (unpublished topics remain hidden from learners).

## Mode B — Update Existing Topic (New Revision, V2.0)

Use Mode B to add a new revision to an existing topic (either an independent `TOP-...` topic or a legacy `OVR-...` topic).

1. Choose **Mode B — Update Existing Topic**.
2. Select the target topic explicitly from the topic dropdown (never matched by title alone).
3. Upload the updated V2.0 `.json` file.
4. Click **Validate** to preview metadata and revision differences (e.g., current revision vs. next revision number).
5. Click **Import as Draft**.
6. The backend assigns `max(existing revision) + 1` and saves the new revision as `Draft`. Existing published content and historical learner progress remain untouched until you explicitly publish the new revision.

## Bulk Import

- Mode A supports up to 20 `.json` files per batch.
- Each file is processed inside its own database transaction and reports an individual outcome (`Succeeded`, `NoOp`, `Conflict`, or `Failed`).
- Re-uploading the exact same content hash for the same topic is safely handled as a `NoOp` (idempotent retry protection).

## Publishing Revisions

1. Open **Admin → Content & Catalog → Manage Lessons**.
2. Preview any `Draft` lesson (renders using the same Workspace components, including all 3 difficulty levels and full assessment review).
3. Click **Publish**.
4. Publishing is transactional: the selected revision becomes the single active published revision for that topic, and any previous published revision is preserved as inactive history.
5. Existing learner completion on previous revisions is preserved separately; new sections are never silently marked complete.

## Common Validation Errors

| Error | Cause & Fix |
| --- | --- |
| `Unsupported schemaVersion` | Set `"schemaVersion": "2.0"` (or `"1.0"` for legacy catalog-bound lessons). |
| `unexpected property 'topicId'` | Remove V1.0-only root keys (`topicId`, `revision`, `coveredSubtopicIds`, `prerequisiteIds`) from V2.0 packages. |
| `must contain exactly 3 difficulty levels` | Include `beginner`, `intermediate`, and `advanced` as three distinct entries in `levels`. |
| `Duplicate difficulty level` | Ensure each of the three difficulty levels appears exactly once. |
| `Duplicate section id` / `block id` / `question id` | Make IDs unique within the lesson document. |
| `correctIndex is out of range` | Ensure `0 <= correctIndex < options.length`. |
| `not a supported simulation component` | Only `"cap-partition-v1"` is supported. |
| `assetKey contains invalid characters` | Avoid `..` or unsupported characters in PDF `assetKey`. |
| `exceeds maximum allowed size of 5 MB` | Split or optimize the JSON file to stay under 5 MB. |
