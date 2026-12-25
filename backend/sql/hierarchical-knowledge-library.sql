-- OVERRIDE — Non-Destructive Schema Upgrade: Hierarchical Knowledge Organization (V2.1)
-- Target schema: override (PostgreSQL / Supabase)
-- Run inside a single transaction using the privileged migration role (NEVER runtime role).
--
-- PREFLIGHT & BACKUP REQUIREMENTS:
--   1. Take a verified pg_dump backup (schema + data) before executing in production.
--   2. Ensure prior migrations (including project-lab-and-content-lifecycle.sql) have been applied.
--
-- MIGRATION SAFETY:
--   - Strictly additive (nullable columns only; no existing data modified or dropped).
--   - Existing topics retain TopicScope = NULL (never auto-classified).
--   - Existing bookmarks and search entries remain 100% intact.
--
-- EF CORE MIGRATION HISTORY:
--   - Authoritative migration ID: 20261225144348_ProjectLabContentLifecycleAndHierarchy
--   - ProductVersion: 10.0.15
--   - Recorded ONLY after asserting all Project Lab, Content Lifecycle, and Hierarchical
--     schema objects are present in override.

BEGIN;

-- 1. Optional topic scope classification (focused | comprehensive | hybrid | NULL)
ALTER TABLE override.catalog_nodes
    ADD COLUMN IF NOT EXISTS "TopicScope" character varying(32) NULL;

CREATE INDEX IF NOT EXISTS "IX_catalog_nodes_TopicScope"
    ON override.catalog_nodes ("TopicScope");

-- 2. Bookmark hierarchy path snapshot for nested learning sections
ALTER TABLE override.bookmarks
    ADD COLUMN IF NOT EXISTS "HierarchyPath" character varying(1000) NULL;

-- 3. Search index hierarchy path display for nested learning sections
ALTER TABLE override.lesson_search_entries
    ADD COLUMN IF NOT EXISTS "HierarchyPath" character varying(1000) NULL;

-- 4. Verify prerequisite schema objects before recording authoritative EF Core migration marker
DO $$
BEGIN
    IF NOT EXISTS (
        SELECT 1 FROM information_schema.tables
        WHERE table_schema = 'override' AND table_name = '__EFMigrationsHistory'
    ) THEN
        RAISE EXCEPTION 'MIGRATION FAILED: override."__EFMigrationsHistory" does not exist.';
    END IF;

    IF NOT EXISTS (
        SELECT 1 FROM information_schema.tables
        WHERE table_schema = 'override' AND table_name = 'project_categories'
    ) OR NOT EXISTS (
        SELECT 1 FROM information_schema.tables
        WHERE table_schema = 'override' AND table_name = 'projects'
    ) OR NOT EXISTS (
        SELECT 1 FROM information_schema.tables
        WHERE table_schema = 'override' AND table_name = 'project_revisions'
    ) OR NOT EXISTS (
        SELECT 1 FROM information_schema.tables
        WHERE table_schema = 'override' AND table_name = 'project_packages'
    ) OR NOT EXISTS (
        SELECT 1 FROM information_schema.tables
        WHERE table_schema = 'override' AND table_name = 'project_package_blobs'
    ) OR NOT EXISTS (
        SELECT 1 FROM information_schema.tables
        WHERE table_schema = 'override' AND table_name = 'user_project_enrollments'
    ) OR NOT EXISTS (
        SELECT 1 FROM information_schema.tables
        WHERE table_schema = 'override' AND table_name = 'user_project_task_progress'
    ) OR NOT EXISTS (
        SELECT 1 FROM information_schema.tables
        WHERE table_schema = 'override' AND table_name = 'project_bookmarks'
    ) OR NOT EXISTS (
        SELECT 1 FROM information_schema.columns
        WHERE table_schema = 'override' AND table_name = 'catalog_nodes' AND column_name = 'IsContentDeleted'
    ) OR NOT EXISTS (
        SELECT 1 FROM information_schema.columns
        WHERE table_schema = 'override' AND table_name = 'catalog_nodes' AND column_name = 'TopicScope'
    ) OR NOT EXISTS (
        SELECT 1 FROM information_schema.columns
        WHERE table_schema = 'override' AND table_name = 'bookmarks' AND column_name = 'HierarchyPath'
    ) OR NOT EXISTS (
        SELECT 1 FROM information_schema.columns
        WHERE table_schema = 'override' AND table_name = 'lesson_search_entries' AND column_name = 'HierarchyPath'
    ) THEN
        RAISE EXCEPTION 'MIGRATION FAILED: prerequisite Project Lab / Content Lifecycle / Hierarchy objects missing. Run project-lab-and-content-lifecycle.sql first.';
    END IF;

    INSERT INTO override."__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261225144348_ProjectLabContentLifecycleAndHierarchy', '10.0.15')
    ON CONFLICT ("MigrationId") DO NOTHING;
END $$;

COMMIT;
