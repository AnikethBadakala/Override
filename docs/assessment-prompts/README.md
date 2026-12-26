# OVERRIDE — Assessment Prompt Templates Guide

## Overview

Assessment Prompt Templates allow learners to generate customized, ready-to-copy prompts for their preferred **external AI model or agent** (e.g., ChatGPT, Claude, Gemini, local LLMs).

- OVERRIDE does **not** generate assessment questions internally.
- OVERRIDE does **not** call external AI APIs.
- Learners paste the customized prompt externally, save the returned `.json` file, and upload it in the existing **Independent Assessments** module.

## The Three Independently Managed Templates

1. **MCQ (`mcq`)** — Generates `single_choice` and `multiple_choice` questions.
2. **Code Snippets (`code_snippets`)** — Generates `single_choice`, `multiple_choice`, and `typed_output` questions that can be deterministically scored without executing code.
3. **Scenario-Based (`scenario_based`)** — Generates `scenario_descriptive` enterprise engineering, incident response, and architecture questions supporting manual self-evaluation.

Each template embeds the full supported **OVERRIDE Assessment Schema V1.0** contract (`docs/assessment-schema-v1/assessment.schema.json`), scoring rules, and a valid inline JSON example validated against `IndependentAssessmentValidator`.

## Supported Placeholders

Exact syntax: `{{placeholderName}}` (literal JSON braces such as `{ "a": 1 }` are ignored safely).

| Placeholder | Required | Learner Input |
|---|---|---|
| `{{subject}}` | Yes | Subject / Topic Name (max 150 chars) |
| `{{difficulty}}` | Yes | `Beginner`, `Intermediate`, or `Advanced` (independent of experience) |
| `{{experienceYears}}` | Yes | Non-negative numeric value (0–60) |
| `{{questionCount}}` | Yes | Integer within import limit (1–100) |
| `{{programmingLanguage}}` | Optional (defaults to `Language-independent`) | Preset or custom language value |
| `{{focusAreas}}` | Optional (defaults to comprehensive coverage instruction) | Comma-separated or free-text focus areas |

## Administrator Management (`Admin → Assessment Prompts`)

Administrators can:
- View all 3 templates, publication status, active revision, and last updated timestamp.
- Edit template metadata and content.
- Validate placeholders, required contract markers, and length limits.
- Preview populated templates using sample input values.
- Save new **Draft** revisions (never exposed to learners).
- Publish eligible revisions (automatically archives the prior active revision so only one active published revision exists per category).
- Restore previous archived revisions for instant rollback.
- Activate or deactivate templates.

All mutations require the `Admin` role on the backend and are recorded in `override.admin_audit_logs`.

## Security Guarantees

- Learners can retrieve **published, active templates only**. Drafts are never returned by learner endpoints.
- Templates and learner inputs are rendered as plain text (never executed as expressions or HTML).
- Single-pass regex substitution ensures user inputs containing `{{...}}` are never re-evaluated.
