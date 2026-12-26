# Validation Rules & Limits (V1.0)

## Upload & Structural Limits

| Limit | Value |
|---|---|
| Max JSON file size | 2 MB (2,097,152 bytes) |
| Max JSON nesting depth | 32 |
| Max questions per assessment | 100 |
| Max options per choice question | 12 (min 2) |
| Max acceptable typed answers | 20 |
| Max code snippets per question | 5 |
| Max Subject / Topic Name length | 150 chars |
| Max title length | 300 chars |
| Max question text length | 4,000 chars |
| Max context length | 8,000 chars |
| Max code snippet length | 20,000 chars |
| Max Mermaid diagram source length | 15,000 chars |
| Max explanation length | 8,000 chars |
| Max answer / reference solution length | 10,000 chars |
| Max marks per question | 100 (must be > 0) |
| `estimatedMinutes` range | 1–600 |
| `passingPercentage` range | 0–100 |

## Common Validation Error Codes

- `INVALID_SUBJECT` — Subject / Topic Name missing, whitespace-only, too long, or contains control characters.
- `FILE_TOO_LARGE` — File exceeds 2 MB.
- `INVALID_JSON` — Malformed JSON syntax, trailing commas, comments, or nesting depth exceeded.
- `UNSUPPORTED_SCHEMA` — `schemaVersion` is not `"1.0"`.
- `CATEGORY_MISMATCH` — Selected UI category does not match JSON `category`.
- `DUPLICATE_ID` — Duplicate question `id` or option `id`.
- `TYPE_CATEGORY_MISMATCH` — Question `type` not permitted for the assessment `category`.
- `INVALID_COUNT` — `single_choice` question has 0 or >1 `correctOptionIds`.
- `UNKNOWN_OPTION` — `correctOptionIds` references an ID not present in `options`.
- `REQUIRED` — Missing required metadata, `explanation`, `acceptableAnswers`, `referenceSolution`, or `evaluationCriteria`.
