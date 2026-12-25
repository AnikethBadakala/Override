-- OVERRIDE — Non-Destructive Schema Upgrade: Hierarchical Knowledge Organization (V2.1)
-- Target schema: override (PostgreSQL / Supabase)
-- Run inside a single transaction using the privileged migration role (NEVER runtime role).
--
-- PREFLIGHT & BACKUP REQUIREMENTS:
--   1. Take a verified pg_dump backup (schema + data) before executing in production.
--   2. Ensure prior migrations (including project-lab-and-content-lifecycle.sql) have been applied.
--   3. Do NOT execute automatically against production; review in staging first.
--
-- MIGRATION SAFETY:
--   - Strictly additive (nullable columns only; no existing data modified or dropped).
--   - Existing topics retain TopicScope = NULL (never auto-classified).
--   - Existing bookmarks and search entries remain 100% intact.
--
-- RECOVERY / ROLLBACK:
--   - Because all columns are nullable and additive, rolling back the application binary
--     does not require dropping columns. If full schema reversal is explicitly approved:
--       DROP INDEX IF EXISTS override."IX_catalog_nodes_TopicScope";
--       ALTER TABLE override.catalog_nodes DROP COLUMN IF EXISTS "TopicScope";
--       ALTER TABLE override.bookmarks DROP COLUMN IF EXISTS "HierarchyPath";
--       ALTER TABLE override.lesson_search_entries DROP COLUMN IF EXISTS "HierarchyPath";

BEGIN;

-- 1. Optional topic scope classification (focused | comprehensive | hybrid | NULL)
ALTER TABLE override.catalog_nodes
    ADD COLUMN IF NOT EXISTS "TopicScope" varchar(32) NULL;

CREATE INDEX IF NOT EXISTS "IX_catalog_nodes_TopicScope"
    ON override.catalog_nodes ("TopicScope");

-- 2. Bookmark hierarchy path snapshot for nested learning sections
ALTER TABLE override.bookmarks
    ADD COLUMN IF NOT EXISTS "HierarchyPath" varchar(1000) NULL;

-- 3. Search index hierarchy path display for nested learning sections
ALTER TABLE override.lesson_search_entries
    ADD COLUMN IF NOT EXISTS "HierarchyPath" varchar(1000) NULL;

-- Record safe EF migration marker if __EFMigrationsHistory exists
DO $$
BEGIN
    IF EXISTS (
        SELECT 1 FROM information_schema.tables
        WHERE table_schema = 'override'
          AND table_name = '__EFMigrationsHistory'
    ) THEN
        INSERT INTO override."__EFMigrationsHistory" ("MigrationId", "ProductVersion")
        VALUES ('20261225140000_AddHierarchicalKnowledgeLibrary', '9.0.0')
        ON CONFLICT ("MigrationId") DO NOTHING;
    END IF;
END $$;

COMMIT;
