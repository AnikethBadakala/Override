# Project Validation Rules (V1.0)

Enforced server-side by `Override.Api.Projects.ProjectService.ValidateProjectJsonAsync`:

1. File must be valid UTF-8 JSON object `<= 5 MB`.
2. `schemaVersion` must equal `"1.0"`.
3. `title`, `shortDescription`, `difficulty`, and `estimatedHours` (`>= 1`) are required.
4. `difficulty` must be one of `beginner`, `intermediate`, or `advanced`.
5. `objectives` must be a non-empty array of strings.
6. `costGuide.hasZeroCostPath` must be `true`.
7. `implementations` must define both `dotnet` and `python`, each with a non-empty `summary`.
8. `prerequisites` must contain at least one group across `common`, `dotnet`, or `python`; each group requires `id`, `title`, and non-empty `concepts`.
9. `milestones` must be non-empty; every milestone requires a unique `id`, `title`, valid `scope` (`common` | `dotnet` | `python`), and non-empty `tasks`.
10. Every task requires a unique `id` and `title`. Optional `blocks` entries must use an allowed block `type`.
11. Normalized duplicate titles trigger a warning on create and require explicit confirmation (`confirmDuplicate: true`). Exact duplicate content hashes are returned as `NoOp`.
12. Publishing requires **both** a validated `dotnet` source ZIP and a validated `python` source ZIP attached to the target revision.
