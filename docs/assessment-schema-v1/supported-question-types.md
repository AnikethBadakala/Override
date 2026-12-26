# Supported Question Types & Content Blocks (V1.0)

## Categories and Allowed Question Types

| Category | Allowed `type` Values | Scoring Method |
|---|---|---|
| `mcq` | `single_choice`, `multiple_choice` | `Automatic` |
| `code_snippets` | `single_choice`, `multiple_choice`, `typed_output` | `Automatic` |
| `scenario_based` | `scenario_descriptive` | `SelfAssessed` |

Mixing disallowed question types into a category is rejected during validation with `TYPE_CATEGORY_MISMATCH`.

## Question Properties

- **Required for all:** `id` (unique, `^[a-zA-Z0-9_-]{1,80}$`), `type`, `question`, `explanation`.
- **Optional for all:** `context`, `requirements` (string[]), `constraints` (string[]), `codeSnippet`, `codeSnippets` (up to 5), `diagram` (`{ format: "mermaid", caption?, source }`), `tables` (up to 5), `marks` (default `1`, max `100`), `answerPlaceholder`.
- **Choice questions (`single_choice`, `multiple_choice`):**
  - `options`: array of `{ id, text, codeSnippet? }` (2 to 12 items, unique `id`).
  - `correctOptionIds`: array of option IDs (exactly 1 for `single_choice`, 1+ for `multiple_choice`).
- **Typed output (`typed_output`):**
  - `acceptableAnswers`: non-empty array of strings (up to 20).
  - `caseSensitive` (default `true`), `trimWhitespace` (default `true`), `normalizeLineEndings` (default `true`).
- **Scenario descriptive (`scenario_descriptive`):**
  - `referenceSolution` (required string, max 10,000 chars).
  - `evaluationCriteria` (required non-empty string array, max 15 items).
  - Optional: `expectedDecisions`, `alternativeApproaches`, `tradeOffs`, `commonMistakes`.

## Supported Safe Rendering

- Code blocks render as syntax-styled `<pre><code>` with Copy button and horizontal scroll. Code is never executed.
- Mermaid diagrams render via OVERRIDE's existing safe `MermaidDiagram` component.
- Tables render via safe React text nodes (no raw HTML/JavaScript injection).
