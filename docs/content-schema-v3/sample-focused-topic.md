---
formatVersion: "1.0"
title: "AI Agent Skills"
shortDescription: "Comprehensive guide to designing, structuring, and implementing reusable AI agent skills."
category: "AI Engineering"
tags: [ai, agents, skills]
estimatedMinutes: 45
prerequisites: ["Prompt Engineering"]
relatedTopics: ["Model Context Protocol"]
---

<!-- @section: introduction | label: Fundamental -->

# Introduction

AI agent skills package repeatable instructions, scripts, and reference material so an agent can solve specialized workflows reliably without bloating the base prompt.

<!-- @section: internal-working | label: Deep Dive -->

# How Skills Work

```mermaid
flowchart LR
  User["User Request"] --> Router["Skill Discovery"]
  Router --> Skill["Skill Instructions (SKILL.md)"]
  Skill --> Tools["Tool Execution"]
  Tools --> Output["Verified Result"]
```

Skills load progressively: metadata is indexed first, and full instructions are read only when the task matches.

<!-- @section: implementation | label: Practical -->

# Skill Anatomy and Implementation

```markdown file=SKILL.md
---
name: database-audit
description: Inspect schema drift and pending migrations safely.
---

# Database Audit Workflow
1. Check pending migrations.
2. Verify foreign keys and indexes.
3. Produce a concise report.
```

<!-- @callout: Keep Context Lean | tone: tip -->
Put bulky reference docs in separate files and instruct the agent to load them only when needed.

<!-- @checklist: Skill Quality Checklist -->
- Clear trigger description so the agent selects the skill accurately
- Deterministic verification steps before finishing
- No hard-coded secrets or destructive defaults

<!-- @interview: Why use progressive disclosure for agent skills? -->
It prevents overloading the model context window while preserving deep domain guidance for relevant tasks.

<!-- @quiz: When should full skill instructions be loaded? -->
Q: When should full skill instructions be loaded into the agent context?
- [ ] On every conversation turn regardless of topic
- [x] Only when the user task matches the skill's purpose
- [ ] Only after the task has failed twice
Explanation: Progressive disclosure loads lightweight metadata up front and pulls detailed instructions on demand.
