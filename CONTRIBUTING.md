# OVERRIDE — Engineering Guidelines

These guidelines apply to all future development in this repository.

## Core Principles
- **Keep it simple:** Prefer straightforward, readable code over design patterns and extra layers.
- **Minimize files:** Group related components, types, and logic together. Do not create a new file for a small helper, wrapper, or single-use extension.
- **DRY (Don't Repeat Yourself):** Reuse existing components, functions, styles, and assets before writing new ones (for example, keep the brand logo solely in `frontend/public/favicon.svg`).
- **Practical architecture:** Apply SOLID where it genuinely helps; skip interfaces-for-every-class, repositories, factories, CQRS, MediatR, or trivial custom hooks.

## Frontend (`frontend/`)
- Keep shared types in `src/types.ts`.
- Keep shared UI primitives in `src/components/SharedUI.tsx`.
- Keep related feature widgets grouped together (`AppShell.tsx`, `DashboardWidgets.tsx`, `CatalogTree.tsx`, `ContentBlockRenderer.tsx`).
- Only split a component into its own file when it has substantial independent state or lifecycle (`QuoteRotator.tsx`, `MermaidDiagram.tsx`, `CapPartitionSimulation.tsx`, `AssessmentPanel.tsx`).
- Edit colors and themes in one place: `src/styles/tokens.css`.

## Backend (`backend/Override.Api/`)
- Keep endpoints, configuration, and business logic easy to trace directly from `Program.cs`.
- Only split code into separate folders/classes when features genuinely grow large enough to benefit.
- Add interfaces and DI abstractions only when there is a real multiple-implementation or testing need.

## Before Editing
1. Inspect existing files and reuse what is already there.
2. Make the smallest clean change that satisfies the task.
3. Avoid unrelated refactors.
