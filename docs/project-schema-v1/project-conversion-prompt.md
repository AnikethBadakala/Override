# Project Conversion Prompt Documentation

OVERRIDE provides an administrator-managed **Project Conversion Prompt Template** (category key: `project_conversion`, reused inside the existing `assessment_prompt_templates` / `assessment_prompt_revisions` tables).

## Placeholders

| Placeholder | Description |
| --- | --- |
| `{{projectName}}` | Target project title |
| `{{category}}` | Project category (e.g. RAG Engineering) |
| `{{difficulty}}` | `beginner`, `intermediate`, or `advanced` |
| `{{estimatedHours}}` | Estimated duration in hours (or instruction to estimate) |
| `{{sourceFormat}}` | Format of the supplied document (`PDF`, `HTML`, `Word (.docx)`, etc.) |
| `{{additionalRequirements}}` | Extra focus areas or conversion constraints |

## Source of Truth

- Backend defaults, validator, and endpoints: `backend/Override.Api/Projects/ProjectConversionPromptService.cs`
- Learner UI: `AI Project Lab → Convert Existing Project` (`frontend/src/features/projects/ProjectConversionPromptModal.tsx`)
- Admin UI: `Admin → Project Management → Conversion Prompt` (`frontend/src/features/admin/ProjectConversionPromptAdmin.tsx`)
- Grammar specification: `docs/project-schema-v1/tagged-markdown-format.md`
- Complete sample: `docs/project-schema-v1/sample-project.md`

Learners only ever receive the active `Published` revision. OVERRIDE never calls an AI model internally.
