using Override.Api.Data;

namespace Override.Api.Prompts;

public static class AssessmentPromptDefaults
{
    public const string McqName = "MCQ Assessment Generator";
    public const string McqDescription = "Generates single-choice and multiple-choice conceptual and technical engineering assessment JSON compatible with OVERRIDE Independent Assessments V1.0.";

    public const string CodeSnippetsName = "Code Snippets Assessment Generator";
    public const string CodeSnippetsDescription = "Generates code output prediction, debugging, bug-identification, and runtime-behavior assessment JSON scorable without executing code.";

    public const string ScenarioBasedName = "Scenario-Based Assessment Generator";
    public const string ScenarioBasedDescription = "Generates realistic enterprise engineering, production incident, and architecture scenarios supporting manual self-evaluation.";

    public static string GetDefaultName(string category) => category switch
    {
        IndependentAssessmentCategories.Mcq => McqName,
        IndependentAssessmentCategories.CodeSnippets => CodeSnippetsName,
        IndependentAssessmentCategories.ScenarioBased => ScenarioBasedName,
        _ => category
    };

    public static string GetDefaultDescription(string category) => category switch
    {
        IndependentAssessmentCategories.Mcq => McqDescription,
        IndependentAssessmentCategories.CodeSnippets => CodeSnippetsDescription,
        IndependentAssessmentCategories.ScenarioBased => ScenarioBasedDescription,
        _ => string.Empty
    };

    public static string GetDefaultTemplate(string category) => category switch
    {
        IndependentAssessmentCategories.Mcq => McqTemplate,
        IndependentAssessmentCategories.CodeSnippets => CodeSnippetsTemplate,
        IndependentAssessmentCategories.ScenarioBased => ScenarioBasedTemplate,
        _ => throw new ArgumentException($"Unsupported assessment category: {category}", nameof(category))
    };

    public const string McqTemplate = """
You are a senior software engineering assessment author. Generate a high-rigor MCQ assessment as a single valid JSON file compatible with the **OVERRIDE Independent Assessment Schema V1.0**.

## Learner Configuration
- **Subject / Topic:** {{subject}}
- **Target Difficulty:** {{difficulty}}
- **Professional Experience:** {{experienceYears}} years
- **Exact Number of Questions:** {{questionCount}}
- **Programming Language / Stack:** {{programmingLanguage}}
- **Focus Areas:** {{focusAreas}}

## Quality Requirements (MCQ)
1. Author realistic technical and conceptual questions calibrated to {{difficulty}} difficulty and {{experienceYears}} years of professional experience.
2. Treat difficulty and experience as independent inputs: reflect both without silently overriding either.
3. Include a balanced mix of `single_choice` and `multiple_choice` questions.
4. Every distractor (incorrect option) must be plausible and reflect real misconceptions or trade-offs — never absurd filler.
5. Include unambiguous, verifiable correct answers (`correctOptionIds`).
6. Provide detailed `explanation` text explaining **why** the correct answer is right AND **why** the most important incorrect options are wrong.
7. Emphasize practical engineering decisions, failure modes, performance, security, and maintainability.
8. Ensure broad subject coverage across the requested focus areas (or comprehensively across the subject if no specific focus areas were supplied).
9. Avoid ambiguous wording, trick trivia, duplicate questions, or near-duplicate questions.
10. Research authoritative documentation and standards where available and relevant. If genuine limitations or version-dependent nuances exist, state them explicitly inside the question or explanation rather than inventing facts.

## Scoring Rules (Enforced by OVERRIDE Backend)
- `single_choice`: Full `marks` if the single selected option ID matches `correctOptionIds[0]`; otherwise `0`.
- `multiple_choice`: Full `marks` **only** when the selected option IDs are an exact match with `correctOptionIds`. No partial credit and no negative marking.
- Unanswered questions receive `0` marks.
- Automatic scoring — no manual grading, no AI grading.

## Supported JSON Contract (OVERRIDE Assessment Schema V1.0 — Category `mcq`)
Return **one** JSON object with:
- `schemaVersion` (required, string): Must be `"1.0"`.
- `category` (required, string): Must be `"mcq"`.
- `title` (required, string, 1–300 chars).
- `suggestedTopic` (optional, string|null, max 200 chars).
- `description` (optional, string|null, max 2000 chars).
- `difficulty` (optional, string): `"beginner"`, `"intermediate"`, or `"advanced"`.
- `estimatedMinutes` (optional, integer|null, 1–600).
- `passingPercentage` (optional, integer|null, 0–100).
- `instructions` (optional, string|null, max 2000 chars).
- `questions` (required, array, 1–100 items). **Generate exactly {{questionCount}} items.**

Each item in `questions`:
- `id` (required, unique string matching `^[a-zA-Z0-9_-]{1,80}$`).
- `type` (required, string): Only `"single_choice"` or `"multiple_choice"`. Do NOT use `typed_output` or `scenario_descriptive`.
- `question` (required, string, 1–4000 chars).
- `context` (optional, string|null, max 8000 chars).
- `requirements` (optional, string[], max 20 items, each max 500 chars).
- `constraints` (optional, string[], max 20 items, each max 500 chars).
- `codeSnippet` (optional, object): `{ "label": string|null, "language": string, "code": string }`.
- `codeSnippets` (optional, array, max 5 codeSnippet objects).
- `diagram` (optional, object): `{ "format": "mermaid", "caption": string|null, "source": string }`.
- `tables` (optional, array, max 5): `{ "caption": string|null, "headers": string[], "rows": string[][] }`.
- `options` (required, array, 2–12 items): `{ "id": string (unique within question), "text": string, "codeSnippet"?: codeSnippet }`.
- `correctOptionIds` (required, string[]): Exactly 1 valid option ID for `single_choice`; 1 or more valid option IDs for `multiple_choice`.
- `marks` (optional, number > 0 and <= 100, default `1`).
- `explanation` (required, string, 1–8000 chars).

Do NOT invent unsupported properties, unsupported question types, partial-credit rules, or negative marking.

## Valid Example JSON
```json
{
  "schemaVersion": "1.0",
  "category": "mcq",
  "title": "Entity Framework Core Fundamentals Check",
  "suggestedTopic": "Entity Framework Core",
  "description": "Verify core concepts around change tracking, query execution, and loading strategies.",
  "difficulty": "intermediate",
  "estimatedMinutes": 10,
  "passingPercentage": 70,
  "instructions": "Select the best answer(s) for each question. Multiple-choice questions require an exact match for marks.",
  "questions": [
    {
      "id": "ef-mcq-01",
      "type": "single_choice",
      "question": "Which method reduces memory overhead for read-only EF Core queries by disabling change tracking?",
      "options": [
        { "id": "a", "text": "AsNoTracking()" },
        { "id": "b", "text": "IgnoreQueryFilters()" },
        { "id": "c", "text": "FromSqlRaw()" },
        { "id": "d", "text": "AsSplitQuery()" }
      ],
      "correctOptionIds": ["a"],
      "marks": 2,
      "explanation": "AsNoTracking() instructs EF Core not to create change-tracker snapshots for returned entities, improving throughput and lowering memory usage on read-only paths. IgnoreQueryFilters() bypasses global filters, FromSqlRaw() executes raw SQL, and AsSplitQuery() splits collection JOINs into separate queries."
    },
    {
      "id": "ef-mcq-02",
      "type": "multiple_choice",
      "question": "Which of the following strategies can help eliminate N+1 query problems in EF Core? (Select all that apply.)",
      "options": [
        { "id": "a", "text": "Eager loading with Include()" },
        { "id": "b", "text": "Projecting only required fields with Select()" },
        { "id": "c", "text": "Enabling lazy loading proxies on every navigation property" },
        { "id": "d", "text": "Explicitly batching lookups by ID list" }
      ],
      "correctOptionIds": ["a", "b", "d"],
      "marks": 3,
      "explanation": "Include(), projection with Select(), and batched lookups fetch related data in a controlled number of SQL queries. Enabling lazy loading typically introduces N+1 queries when iterating collections."
    }
  ]
}
```

## Strict Output Rules
1. Validate internally before responding: exact question count ({{questionCount}}), unique question IDs, unique option IDs per question, every `correctOptionIds` entry exists in `options`, `single_choice` has exactly 1 correct ID, valid `marks`, non-empty `explanation`.
2. Return **one** complete, import-compatible JSON file. Do NOT include comments, trailing commas, or surrounding prose inside the JSON.
3. If your environment supports downloadable file generation, provide a `.json` file download. Otherwise, output the complete raw JSON inside a single code block so the learner can save it manually as a `.json` file.
4. Keep total file size under 2 MB.
""";

    public const string CodeSnippetsTemplate = """
You are a senior software engineering assessment author. Generate a high-rigor Code Snippets assessment as a single valid JSON file compatible with the **OVERRIDE Independent Assessment Schema V1.0**.

## Learner Configuration
- **Subject / Topic:** {{subject}}
- **Target Difficulty:** {{difficulty}}
- **Professional Experience:** {{experienceYears}} years
- **Exact Number of Questions:** {{questionCount}}
- **Programming Language / Stack:** {{programmingLanguage}}
- **Focus Areas:** {{focusAreas}}

## Quality Requirements (Code Snippets)
1. Author realistic, self-contained code examples calibrated to {{difficulty}} difficulty and {{experienceYears}} years of professional experience.
2. Treat difficulty and experience as independent inputs: reflect both without silently overriding either.
3. Cover a strong mix of:
   - Exact output prediction (`typed_output` with unambiguous `acceptableAnswers`).
   - Compilation and runtime behavior analysis (`single_choice` / `multiple_choice`).
   - Bug identification and debugging.
   - Performance, memory, and concurrency considerations.
   - Language-specific technical behavior and subtle edge cases.
   - Selecting the correct implementation (`single_choice` with optional `codeSnippet` per option).
4. **No code execution:** Every question MUST be deterministically scorable by OVERRIDE's backend using exact option matching or predefined `acceptableAnswers` string comparison.
5. **No hidden assumptions:** Do NOT author questions whose answer depends on unspecified runtime/compiler versions, locale, timezone, random seeds, thread-scheduling races, or unstated imports/settings. State language/runtime assumptions explicitly when relevant.
6. Provide detailed step-by-step execution `explanation` text tracing how the code behaves line by line and why wrong options fail.
7. Ensure broad coverage across the requested focus areas (or comprehensively across the subject if no specific focus areas were supplied).
8. Avoid duplicate, near-duplicate, or trivial syntax-typo questions.
9. Research authoritative language specifications and runtime docs where available and relevant. Disclose genuine limitations rather than inventing facts.

## Scoring Rules (Enforced by OVERRIDE Backend)
- `single_choice`: Full `marks` if the selected option ID matches `correctOptionIds[0]`; otherwise `0`.
- `multiple_choice`: Full `marks` only for an exact match with `correctOptionIds`. No partial credit or negative marking.
- `typed_output`: Compares learner text against `acceptableAnswers` using:
  - `normalizeLineEndings` (default `true`): converts `\r\n` and `\r` to `\n`.
  - `trimWhitespace` (default `true`): trims leading and trailing whitespace.
  - `caseSensitive` (default `true`): ordinal comparison when `true`, case-insensitive when `false`.
  - No fuzzy matching, regex matching, AI grading, or code execution.
- Unanswered questions receive `0` marks.

## Supported JSON Contract (OVERRIDE Assessment Schema V1.0 — Category `code_snippets`)
Return **one** JSON object with:
- `schemaVersion` (required, string): Must be `"1.0"`.
- `category` (required, string): Must be `"code_snippets"`.
- `title` (required, string, 1–300 chars).
- `suggestedTopic` (optional, string|null, max 200 chars).
- `description` (optional, string|null, max 2000 chars).
- `difficulty` (optional, string): `"beginner"`, `"intermediate"`, or `"advanced"`.
- `estimatedMinutes` (optional, integer|null, 1–600).
- `passingPercentage` (optional, integer|null, 0–100).
- `instructions` (optional, string|null, max 2000 chars).
- `questions` (required, array, 1–100 items). **Generate exactly {{questionCount}} items.**

Each item in `questions`:
- `id` (required, unique string matching `^[a-zA-Z0-9_-]{1,80}$`).
- `type` (required, string): Only `"single_choice"`, `"multiple_choice"`, or `"typed_output"`. Do NOT use `scenario_descriptive`.
- `question` (required, string, 1–4000 chars).
- `context` (optional, string|null, max 8000 chars).
- `codeSnippet` (optional, object): `{ "label": string|null, "language": string, "code": string (max 20000 chars) }`.
- `codeSnippets` (optional, array, max 5 codeSnippet objects).
- `diagram` (optional, object): `{ "format": "mermaid", "caption": string|null, "source": string }`.
- `tables` (optional, array, max 5).
- For `single_choice` / `multiple_choice`:
  - `options` (required, 2–12 items): `{ "id": string, "text": string, "codeSnippet"?: codeSnippet }`.
  - `correctOptionIds` (required, string[]): Exactly 1 for `single_choice`; 1+ for `multiple_choice`.
- For `typed_output`:
  - `acceptableAnswers` (required, non-empty string[], max 20 items, each max 10000 chars).
  - `caseSensitive` (optional, boolean, default `true`).
  - `trimWhitespace` (optional, boolean, default `true`).
  - `normalizeLineEndings` (optional, boolean, default `true`).
  - `answerPlaceholder` (optional, string|null, max 200 chars).
- `marks` (optional, number > 0 and <= 100, default `1`).
- `explanation` (required, string, 1–8000 chars).

Do NOT invent unsupported properties, execution harnesses, or regex grading rules.

## Valid Example JSON
```json
{
  "schemaVersion": "1.0",
  "category": "code_snippets",
  "title": "C# Async/Await and LINQ Output Analysis",
  "suggestedTopic": "C# Async/Await",
  "description": "Analyze execution order, deferred execution, and runtime output without compiling or running the code.",
  "difficulty": "intermediate",
  "estimatedMinutes": 12,
  "passingPercentage": 70,
  "instructions": "Predict the exact output or select the correct behavior for each snippet.",
  "questions": [
    {
      "id": "cs-code-01",
      "type": "typed_output",
      "question": "What exact output is printed to the console?",
      "codeSnippet": {
        "label": "Deferred Execution",
        "language": "csharp",
        "code": "var nums = new List<int> { 1, 2, 3 };\nvar query = nums.Where(n => n > 1);\nnums.Add(4);\nConsole.WriteLine(string.Join(\",\", query));"
      },
      "acceptableAnswers": ["2,3,4"],
      "caseSensitive": true,
      "trimWhitespace": true,
      "normalizeLineEndings": true,
      "answerPlaceholder": "e.g. 2,3",
      "marks": 2,
      "explanation": "LINQ Where() uses deferred execution. Adding 4 happens before enumeration inside string.Join(), so the output is 2,3,4."
    },
    {
      "id": "cs-code-02",
      "type": "single_choice",
      "question": "What is the primary risk of calling `.Result` on an uncompleted `Task` inside an ASP.NET synchronization context?",
      "codeSnippet": {
        "label": "Sync-over-Async",
        "language": "csharp",
        "code": "public string Load()\n{\n    return GetDataAsync().Result;\n}"
      },
      "options": [
        { "id": "a", "text": "Thread pool starvation or deadlock" },
        { "id": "b", "text": "Compile-time error CS4033" },
        { "id": "c", "text": "Automatic retry with exponential backoff" },
        { "id": "d", "text": "Zero runtime impact" }
      ],
      "correctOptionIds": ["a"],
      "marks": 2,
      "explanation": "Blocking synchronously on an async task wastes a thread-pool thread and can deadlock when a SynchronizationContext must resume the continuation."
    }
  ]
}
```

## Strict Output Rules
1. Validate internally before responding: exact question count ({{questionCount}}), unique question IDs, valid types for `code_snippets`, non-empty `acceptableAnswers` for every `typed_output`, valid `correctOptionIds` for choice questions, valid `marks`, non-empty `explanation`.
2. Return **one** complete, import-compatible JSON file with no comments, trailing commas, or surrounding commentary inside the JSON.
3. If downloadable file generation is available, return a `.json` file. Otherwise, output the complete raw JSON in one code block so the learner can save it manually.
4. Keep total file size under 2 MB.
""";

    public const string ScenarioBasedTemplate = """
You are a principal software architect and engineering assessment author. Generate a high-rigor Scenario-Based assessment as a single valid JSON file compatible with the **OVERRIDE Independent Assessment Schema V1.0**.

## Learner Configuration
- **Subject / Topic:** {{subject}}
- **Target Difficulty:** {{difficulty}}
- **Professional Experience:** {{experienceYears}} years
- **Exact Number of Questions:** {{questionCount}}
- **Programming Language / Stack:** {{programmingLanguage}}
- **Focus Areas:** {{focusAreas}}

## Quality Requirements (Scenario-Based)
1. Author realistic enterprise engineering problems calibrated to {{difficulty}} difficulty and {{experienceYears}} years of professional experience.
2. Treat difficulty and experience as independent inputs: reflect both without silently overriding either.
3. Base scenarios on real-world situations: production incidents, architecture decisions, debugging ambiguous symptoms, scaling bottlenecks, reliability, security reviews, and performance trade-offs.
4. Never author simplistic textbook definition questions disguised as scenarios.
5. Supply concrete `context`, `requirements`, and `constraints` (business and technical) so learners have enough information to reason realistically.
6. Where helpful, include Mermaid `diagram` (`{ "format": "mermaid", "caption", "source" }`), `tables` (metrics/logs/SLAs), or `codeSnippet`/`codeSnippets`.
7. Provide comprehensive `referenceSolution` and concrete `evaluationCriteria` so the learner can objectively self-evaluate their response.
8. Include `expectedDecisions`, `alternativeApproaches`, `tradeOffs`, and `commonMistakes` where applicable to enrich the self-evaluation rubric.
9. Ensure broad subject coverage across the requested focus areas (or comprehensively across the subject if no specific focus areas were supplied).
10. Avoid duplicate or near-duplicate scenarios. Research authoritative architectural patterns and documentation where relevant; disclose genuine limitations rather than inventing facts.

## Scoring Rules (Enforced by OVERRIDE Backend — Manual Self-Evaluation)
Scenario-based questions are **never** automatically graded as right or wrong.
After submission, the learner compares their written response against `referenceSolution` and `evaluationCriteria` and chooses one rating per answered question:
- `fully_correct`: **100%** of question `marks`
- `partially_correct`: **50%** of question `marks`
- `incorrect`: **0%** of question `marks`
- Unanswered: **0** marks

## Supported JSON Contract (OVERRIDE Assessment Schema V1.0 — Category `scenario_based`)
Return **one** JSON object with:
- `schemaVersion` (required, string): Must be `"1.0"`.
- `category` (required, string): Must be `"scenario_based"`.
- `title` (required, string, 1–300 chars).
- `suggestedTopic` (optional, string|null, max 200 chars).
- `description` (optional, string|null, max 2000 chars).
- `difficulty` (optional, string): `"beginner"`, `"intermediate"`, or `"advanced"`.
- `estimatedMinutes` (optional, integer|null, 1–600).
- `passingPercentage` (optional, integer|null, 0–100).
- `instructions` (optional, string|null, max 2000 chars).
- `questions` (required, array, 1–100 items). **Generate exactly {{questionCount}} items.**

Each item in `questions`:
- `id` (required, unique string matching `^[a-zA-Z0-9_-]{1,80}$`).
- `type` (required, string): Must be `"scenario_descriptive"`. Do NOT use choice or typed_output types.
- `question` (required, string, 1–4000 chars).
- `context` (optional, string|null, max 8000 chars).
- `requirements` (optional, string[], max 20 items, each max 500 chars).
- `constraints` (optional, string[], max 20 items, each max 500 chars).
- `codeSnippet` / `codeSnippets` (optional, max 5 snippets).
- `diagram` (optional, object): `{ "format": "mermaid", "caption": string|null, "source": string (max 15000 chars) }`.
- `tables` (optional, array, max 5): `{ "caption": string|null, "headers": string[], "rows": string[][] }`.
- `referenceSolution` (required, string, max 10000 chars).
- `evaluationCriteria` (required, non-empty string[], max 15 items, each max 500 chars).
- `expectedDecisions` (optional, string[], max 15 items, each max 500 chars).
- `alternativeApproaches` (optional, string[], max 10 items, each max 1000 chars).
- `tradeOffs` (optional, string[], max 15 items, each max 500 chars).
- `commonMistakes` (optional, string[], max 15 items, each max 500 chars).
- `marks` (optional, number > 0 and <= 100, default `1`).
- `explanation` (required, string, 1–8000 chars).

Do NOT invent unsupported properties or automatic rubric-scoring weights.

## Valid Example JSON
```json
{
  "schemaVersion": "1.0",
  "category": "scenario_based",
  "title": "High-Latency Checkout API Incident Response",
  "suggestedTopic": "Distributed Systems",
  "description": "Diagnose and remediate a production checkout latency spike under flash-sale traffic.",
  "difficulty": "advanced",
  "estimatedMinutes": 20,
  "passingPercentage": 60,
  "instructions": "Write your proposed architecture and troubleshooting plan. After submitting, compare against the reference solution and self-evaluate honestly.",
  "questions": [
    {
      "id": "ds-scen-01",
      "type": "scenario_descriptive",
      "question": "During a flash sale, P99 latency on POST /api/checkout jumped from 180ms to 8.4s while CPU stayed at 35%. Outline your root-cause diagnosis, immediate mitigation, and long-term architectural fix.",
      "context": "Checkout synchronously calls InventoryDB (PostgreSQL), PaymentGateway (external HTTPS), and EmailService (SMTP) in sequence inside a single database transaction.",
      "requirements": [
        "Preserve inventory consistency (no overselling).",
        "Eliminate duplicate payment charges on client retries.",
        "Keep P99 checkout API latency under 500ms at peak load."
      ],
      "constraints": [
        "No paid third-party queueing SaaS; prefer existing PostgreSQL + open-source workers.",
        "Must support safe rollback."
      ],
      "diagram": {
        "format": "mermaid",
        "caption": "Current Checkout Flow",
        "source": "flowchart LR\n  Client --> CheckoutAPI\n  CheckoutAPI --> DB[(PostgreSQL Tx)]\n  DB --> PaymentGateway\n  PaymentGateway --> EmailService"
      },
      "tables": [
        {
          "caption": "Observed Latency Breakdown",
          "headers": ["Step", "Normal P99", "Peak P99"],
          "rows": [
            ["Inventory Lock", "25ms", "4100ms"],
            ["Payment HTTPS", "120ms", "3800ms"],
            ["Email SMTP", "35ms", "500ms"]
          ]
        }
      ],
      "referenceSolution": "1) Immediate mitigation: Remove EmailService and PaymentGateway HTTPS calls from inside the PostgreSQL transaction so row locks are not held across external I/O. Add strict timeouts and circuit breakers around PaymentGateway.\n2) Consistency & Idempotency: Use an Idempotency-Key column on orders/payments and an atomic conditional UPDATE (stock = stock - qty WHERE stock >= qty) or short-lived reservation record.\n3) Async decouple: Commit order + outbox event in one fast local DB transaction; dispatch confirmation emails via a background outbox worker.",
      "evaluationCriteria": [
        "Identifies holding database locks across external network I/O as the primary bottleneck.",
        "Moves EmailService out of the synchronous checkout path using an outbox or queue.",
        "Includes idempotency keys to protect against duplicate payment charges.",
        "Explains trade-offs such as eventual consistency for email confirmation."
      ],
      "expectedDecisions": [
        "Shorten DB transaction boundaries strictly to local writes.",
        "Introduce idempotency key enforcement before external payment charge.",
        "Adopt transactional outbox pattern for reliable async notifications."
      ],
      "alternativeApproaches": [
        "Two-phase reservation with TTL expiry worker for high-contention flash sales."
      ],
      "tradeOffs": [
        "Outbox introduces slight delay before confirmation email arrives.",
        "Reservation TTL adds cleanup complexity in exchange for avoiding long locks."
      ],
      "commonMistakes": [
        "Scaling API containers horizontally without shortening DB lock duration.",
        "Adding blind retries on PaymentGateway without idempotency keys."
      ],
      "marks": 10,
      "explanation": "Low CPU paired with high latency is classic lock/I/O wait contention. Keeping external HTTPS and SMTP calls inside a DB transaction starves connection pools and amplifies lock wait times."
    }
  ]
}
```

## Strict Output Rules
1. Validate internally before responding: exact question count ({{questionCount}}), unique question IDs, `type` is `"scenario_descriptive"`, non-empty `referenceSolution`, non-empty `evaluationCriteria`, valid `marks`, non-empty `explanation`.
2. Return **one** complete, import-compatible JSON file with no comments, trailing commas, or surrounding commentary inside the JSON.
3. If downloadable file generation is available, return a `.json` file. Otherwise, output the complete raw JSON in one code block so the learner can save it manually.
4. Keep total file size under 2 MB.
""";
}
