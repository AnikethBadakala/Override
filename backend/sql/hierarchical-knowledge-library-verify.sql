-- OVERRIDE — Verification Script: Hierarchical Knowledge Organization (V2.1) (Fail-Fast)
-- Read-only checks safe to run in any environment after applying hierarchical-knowledge-library.sql.
-- Raises an explicit exception on any missing column, index, EF history mismatch, or privilege issue.

DO $$
DECLARE
    missing_count integer;
    classified_count integer;
    mig_ver text;
BEGIN
    -- 1. Verify all 3 added nullable columns exist with exact types, lengths, and nullability
    SELECT COUNT(*) INTO missing_count
    FROM (VALUES
        ('catalog_nodes', 'TopicScope', 'character varying', 32, 'YES'),
        ('bookmarks', 'HierarchyPath', 'character varying', 1000, 'YES'),
        ('lesson_search_entries', 'HierarchyPath', 'character varying', 1000, 'YES')
    ) AS req(t, c, dt, len, n)
    WHERE NOT EXISTS (
        SELECT 1 FROM information_schema.columns col
        WHERE col.table_schema = 'override'
          AND col.table_name = req.t
          AND col.column_name = req.c
          AND col.data_type = req.dt
          AND col.character_maximum_length = req.len
          AND col.is_nullable = req.n
    );
    IF missing_count > 0 THEN
        RAISE EXCEPTION 'VERIFY FAILED: % hierarchical column(s) missing or mismatched.', missing_count;
    END IF;

    -- 2. Verify TopicScope index exists
    IF NOT EXISTS (
        SELECT 1 FROM pg_indexes
        WHERE schemaname = 'override'
          AND tablename = 'catalog_nodes'
          AND indexname = 'IX_catalog_nodes_TopicScope'
    ) THEN
        RAISE EXCEPTION 'VERIFY FAILED: index override."IX_catalog_nodes_TopicScope" is missing.';
    END IF;

    -- 3. Verify authoritative EF Core migration marker and ProductVersion
    SELECT "ProductVersion" INTO mig_ver
    FROM override."__EFMigrationsHistory"
    WHERE "MigrationId" = '20261225144348_ProjectLabContentLifecycleAndHierarchy';
    IF mig_ver IS DISTINCT FROM '10.0.15' THEN
        RAISE EXCEPTION 'VERIFY FAILED: migration 20261225144348_ProjectLabContentLifecycleAndHierarchy has ProductVersion %, expected 10.0.15.', mig_ver;
    END IF;

    -- 4. Verify runtime role retains read-only access to __EFMigrationsHistory
    IF NOT has_table_privilege('override_app_runtime', 'override."__EFMigrationsHistory"', 'SELECT')
       OR has_table_privilege('override_app_runtime', 'override."__EFMigrationsHistory"', 'INSERT')
       OR has_table_privilege('override_app_runtime', 'override."__EFMigrationsHistory"', 'UPDATE')
       OR has_table_privilege('override_app_runtime', 'override."__EFMigrationsHistory"', 'DELETE') THEN
        RAISE EXCEPTION 'VERIFY FAILED: override_app_runtime privileges on override."__EFMigrationsHistory" are not SELECT-only.';
    END IF;

    -- 5. Warn if any pre-existing topics were unexpectedly classified (do not fail if intentional)
    SELECT COUNT("TopicScope") INTO classified_count
    FROM override.catalog_nodes
    WHERE "NodeType" = 'Topic';
    IF classified_count > 0 THEN
        RAISE NOTICE 'INFO: % topics have an explicit TopicScope value.', classified_count;
    END IF;

    RAISE NOTICE 'VERIFY PASSED: Hierarchical Knowledge Library columns, index, EF migration marker, and permissions verified.';
END $$;

-- Read-only inspection outputs
SELECT table_name, column_name, data_type, character_maximum_length, is_nullable
FROM information_schema.columns
WHERE table_schema = 'override'
  AND (
      (table_name = 'catalog_nodes' AND column_name = 'TopicScope')
      OR (table_name = 'bookmarks' AND column_name = 'HierarchyPath')
      OR (table_name = 'lesson_search_entries' AND column_name = 'HierarchyPath')
  )
ORDER BY table_name, column_name;

SELECT "MigrationId", "ProductVersion"
FROM override."__EFMigrationsHistory"
ORDER BY "MigrationId";

SELECT
    COUNT(*) AS total_topics,
    COUNT("TopicScope") AS explicitly_classified_topics,
    COUNT(*) FILTER (WHERE "TopicScope" IS NULL) AS unclassified_existing_topics
FROM override.catalog_nodes
WHERE "NodeType" = 'Topic';

SELECT 'bookmarks' AS table_name, COUNT(*) AS row_count FROM override.bookmarks
UNION ALL
SELECT 'lesson_search_entries', COUNT(*) FROM override.lesson_search_entries
UNION ALL
SELECT 'lessons', COUNT(*) FROM override.lessons
UNION ALL
SELECT 'user_section_progress', COUNT(*) FROM override.user_section_progress
UNION ALL
SELECT 'assessment_attempts', COUNT(*) FROM override.assessment_attempts
UNION ALL
SELECT 'catalog_nodes', COUNT(*) FROM override.catalog_nodes
UNION ALL
SELECT 'user_profiles', COUNT(*) FROM override.user_profiles;
