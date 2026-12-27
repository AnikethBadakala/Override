# Universal Knowledge Content Generation Prompt

This prompt is seeded idempotently into OVERRIDE's administrator-managed prompt template system under category `knowledge_universal` (source of truth: `backend/Override.Api/Library/UniversalKnowledgePromptService.cs`).

Administrators can view, edit, validate placeholders, save drafts, publish revisions, and roll back via:

- `GET /api/prompts/knowledge-universal` (authenticated)
- `GET /api/admin/prompts/knowledge-universal` (admin)
- `POST /api/admin/prompts/knowledge-universal/validate` (admin)
- `POST /api/admin/prompts/knowledge-universal/drafts` (admin)
- `POST /api/admin/prompts/knowledge-universal/revisions/{revisionId}/publish` (admin)
- `POST /api/admin/prompts/knowledge-universal/revisions/{revisionId}/rollback` (admin)

Required placeholders:
- `{{topicName}}`
- `{{category}}`
- `{{existingSource}}`
- `{{learningObjectives}}`
- `{{programmingLanguage}}`
- `{{additionalRequirements}}`

The generated output must strictly follow [universal-tagged-markdown-spec.md](file:///F:/Override/docs/content-schema-v3/universal-tagged-markdown-spec.md) (`formatVersion: "1.0"`).
