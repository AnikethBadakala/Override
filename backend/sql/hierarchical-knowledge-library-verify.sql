-- OVERRIDE — Verification Script: Hierarchical Knowledge Organization (V2.1)
-- Read-only checks safe to run in any environment after applying hierarchical-knowledge-library.sql.

-- 1. Verify added nullable columns exist with expected types
SELECT table_name, column_name, data_type, character_maximum_length, is_nullable
FROM information_schema.columns
WHERE table_schema = 'override'
  AND (
      (table_name = 'catalog_nodes' AND column_name = 'TopicScope')
      OR (table_name = 'bookmarks' AND column_name = 'HierarchyPath')
      OR (table_name = 'lesson_search_entries' AND column_name = 'HierarchyPath')
  )
ORDER BY table_name, column_name;

-- 2. Verify TopicScope index exists
SELECT schemaname, tablename, indexname, indexdef
FROM pg_indexes
WHERE schemaname = 'override'
  AND indexname = 'IX_catalog_nodes_TopicScope';

-- 3. Verify existing topics were NOT auto-classified and row counts are intact
SELECT
    COUNT(*) AS total_topics,
    COUNT("TopicScope") AS explicitly_classified_topics,
    COUNT(*) FILTER (WHERE "TopicScope" IS NULL) AS unclassified_existing_topics
FROM override.catalog_nodes
WHERE "NodeType" = 'Topic';

-- 4. Verify bookmarks and search entries remain intact
SELECT 'bookmarks' AS table_name, COUNT(*) AS row_count FROM override.bookmarks
UNION ALL
SELECT 'lesson_search_entries' AS table_name, COUNT(*) AS row_count FROM override.lesson_search_entries
UNION ALL
SELECT 'lessons' AS table_name, COUNT(*) AS row_count FROM override.lessons
UNION ALL
SELECT 'user_section_progress' AS table_name, COUNT(*) AS row_count FROM override.user_section_progress
UNION ALL
SELECT 'assessment_attempts' AS table_name, COUNT(*) AS row_count FROM override.assessment_attempts;
