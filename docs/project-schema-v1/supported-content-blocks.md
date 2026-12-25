# Supported Content Blocks (Project Schema V1.0)

Arbitrary HTML and executable JavaScript are **not** allowed. Markdown is rendered through `react-markdown` + `remark-gfm` + `rehype-sanitize`.

| Block `type` | Required / Key Fields | Purpose |
|---|---|---|
| `markdown` / `note` | `markdown` or `content` | Explanatory prose, lists, links, inline formatting |
| `code` | `code`, `language`, optional `fileName` / `title` | Syntax-labelled code block with copy button |
| `mermaid` | `mermaid`, optional `caption` | Safe Mermaid diagram (flowchart, sequence, class, state, ER) |
| `callout` | `title`, `content` | Highlighted engineering note or warning |
| `table` | `headers[]`, `rows[][]` | Structured comparison tables |
| `expectedOutput` | `title`, `expectedOutput` | Expected local CLI/API output |
| `checklist` | `items[]` | Advisory verification items |
| `challenge` | `title`, `problem`, `requirements[]`, `constraints[]`, `hints[]`, `solution` | Independent challenge with revealable hints and reference solution |
