# AI Project Lab — Import & Lifecycle Guide

## Create New Project

1. Open **Admin → Project Management → Import Project**.
2. Select **Create New Project**.
3. Choose a **Project Category**.
4. Upload `project.json` (max **5 MB**), optional `.NET` source ZIP (max **15 MB**), and optional `Python` source ZIP (max **15 MB**).
5. Click **Validate JSON** to inspect schema errors, warnings, and duplicate title alerts.
6. Click **Import as Draft** to create the project identity (`PRJ-...`) and initial Draft Revision 1.
7. Ensure both `.NET` and `Python` source ZIP packages are attached, then click **Publish** inside **Manage Projects → History**.

## Update Existing Project

1. Select **Update Existing Project** (or click **Update** on a project row).
2. Choose the target project by ID — updates **never** silently create a new project.
3. Upload replacement `project.json` and any updated source ZIPs.
4. Click **Import as Draft** to create the next immutable revision (`Rev N+1`).
5. Review and **Publish** when ready.

## Progress Preservation & Deletion

- Learner task completion is keyed by `(userId, projectId, language, milestoneId, taskId)`.
- Keeping stable `milestone.id` and `task.id` values across revisions preserves learner progress automatically.
- Deleting project content removes revisions, JSON payloads, and binary packages while preserving the project identity, learner enrollments, task progress snapshots, bookmarks (shown as unavailable), and audit history.
