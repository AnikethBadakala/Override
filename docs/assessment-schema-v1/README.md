# OVERRIDE Independent Assessment Schema V1.0

This folder defines the versioned JSON contract for **private, user-uploaded assessments** in OVERRIDE's Independent Assessment Module.

This contract is completely separate from:
- Knowledge Library Lesson Schema V2.0
- Knowledge Library Hierarchical Schema V2.1
- AI Project Lab Schema V1.0

## Files in This Folder

- `assessment.schema.json` — Formal JSON Schema (Draft 2020-12) matching the backend validator.
- `sample-mcq.json` — Complete sample for the `mcq` category.
- `sample-code-snippets.json` — Complete sample for the `code_snippets` category.
- `sample-scenario.json` — Complete sample for the `scenario_based` category.
- `import-guide.md` — How to create, validate, and upload an assessment JSON file.
- `supported-question-types.md` — Categories, allowed question types, and optional blocks.
- `scoring-rules.md` — Exact automatic scoring, normalization, and self-evaluation rules.
- `validation-rules.md` — Required properties, upload limits, and error codes.

## Key Design Guarantees

- **Private Ownership:** Every uploaded assessment belongs exclusively to the uploading user.
- **No Code Execution:** Code snippet questions are graded solely against predefined answers or options.
- **Answer Security:** The backend separates learner-safe `QuestionsJson` from server-only `AnswerKeysJson` at upload time so active assessment APIs never expose answers before submission.
- **Gamification Isolation:** Independent assessments never award Knowledge Library XP, streaks, or topic mastery.
- **Subject Precedence:** The learner-entered Subject / Topic Name takes precedence over `suggestedTopic` in personal history and grouping.
