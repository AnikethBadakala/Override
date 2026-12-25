-- =============================================================================
-- OVERRIDE — Production Upgrade Verification SQL (READ-ONLY, Hardened)
-- =============================================================================
-- All queries in this file are strictly READ-ONLY (SELECT only).
-- Uses valid PostgreSQL ACL inspection (`aclexplode` with grantee = 0) for
-- PUBLIC verification — NEVER `has_table_privilege('public', ...)`.
--
-- Run Part A BEFORE executing production-upgrade-v2.sql.
-- Run Part B AFTER executing production-upgrade-v2.sql.
-- =============================================================================

-- =============================================================================
-- PART A: PRE-MIGRATION READ-ONLY BASELINE CHECKS
-- =============================================================================

-- A1. Confirm current EF migration history
SELECT "MigrationId", "ProductVersion"
FROM override."__EFMigrationsHistory"
ORDER BY "MigrationId";

-- A2. Record baseline row counts for preservation verification
SELECT 'user_profiles' AS table_name, COUNT(*) AS row_count FROM override.user_profiles
UNION ALL SELECT 'catalog_nodes', COUNT(*) FROM override.catalog_nodes
UNION ALL SELECT 'lessons', COUNT(*) FROM override.lessons
UNION ALL SELECT 'lessons_active_published', COUNT(*) FROM override.lessons WHERE "Status" = 'Published' AND "IsActivePublished" = TRUE
UNION ALL SELECT 'bookmarks', COUNT(*) FROM override.bookmarks
UNION ALL SELECT 'personal_notes', COUNT(*) FROM override.personal_notes
UNION ALL SELECT 'user_topic_progress', COUNT(*) FROM override.user_topic_progress
UNION ALL SELECT 'user_section_progress', COUNT(*) FROM override.user_section_progress
UNION ALL SELECT 'assessment_attempts', COUNT(*) FROM override.assessment_attempts
UNION ALL SELECT 'revision_schedules', COUNT(*) FROM override.revision_schedules
UNION ALL SELECT 'user_xp_transactions', COUNT(*) FROM override.user_xp_transactions
UNION ALL SELECT 'user_activity', COUNT(*) FROM override.user_activity
ORDER BY table_name;

-- A3. Check pg_trgm availability & schema location on Supabase
SELECT e.extname, n.nspname AS installed_schema, e.extversion
FROM pg_extension e
JOIN pg_namespace n ON n.oid = e.extnamespace
WHERE e.extname = 'pg_trgm';

SELECT name, default_version, installed_version
FROM pg_available_extensions
WHERE name = 'pg_trgm';

-- A4. Confirm restricted runtime role exists and has least-privilege flags
SELECT rolname, rolcanlogin, rolsuper, rolcreatedb, rolcreaterole, rolinherit, rolbypassrls
FROM pg_roles
WHERE rolname = 'override_app_runtime';

-- A5. Check existing indexes on override.bookmarks
SELECT indexname, indexdef
FROM pg_indexes
WHERE schemaname = 'override' AND tablename = 'bookmarks'
ORDER BY indexname;

-- =============================================================================
-- PART B: POST-MIGRATION READ-ONLY VERIFICATION CHECKS
-- =============================================================================

-- B1. Confirm ALL 4 EF migrations are recorded
--     Expected rows:
--       20261224130559_InitialOverrideSchema
--       20261224144214_WidenCatalogNodeSubtopicName
--       20261224184148_IndependentKnowledgeLibrary
--       20261224190138_SearchBookmarksDeletionAnalytics
SELECT "MigrationId", "ProductVersion"
FROM override."__EFMigrationsHistory"
ORDER BY "MigrationId";

-- B2. Compare row counts against Part A baseline (must match exactly!)
SELECT 'user_profiles' AS table_name, COUNT(*) AS row_count FROM override.user_profiles
UNION ALL SELECT 'catalog_nodes', COUNT(*) FROM override.catalog_nodes
UNION ALL SELECT 'lessons', COUNT(*) FROM override.lessons
UNION ALL SELECT 'lessons_active_published', COUNT(*) FROM override.lessons WHERE "Status" = 'Published' AND "IsActivePublished" = TRUE
UNION ALL SELECT 'bookmarks', COUNT(*) FROM override.bookmarks
UNION ALL SELECT 'personal_notes', COUNT(*) FROM override.personal_notes
UNION ALL SELECT 'user_topic_progress', COUNT(*) FROM override.user_topic_progress
UNION ALL SELECT 'user_section_progress', COUNT(*) FROM override.user_section_progress
UNION ALL SELECT 'assessment_attempts', COUNT(*) FROM override.assessment_attempts
UNION ALL SELECT 'revision_schedules', COUNT(*) FROM override.revision_schedules
UNION ALL SELECT 'user_xp_transactions', COUNT(*) FROM override.user_xp_transactions
UNION ALL SELECT 'user_activity', COUNT(*) FROM override.user_activity
UNION ALL SELECT 'lesson_search_entries', COUNT(*) FROM override.lesson_search_entries
UNION ALL SELECT 'admin_audit_logs', COUNT(*) FROM override.admin_audit_logs
UNION ALL SELECT 'learning_engagement_daily', COUNT(*) FROM override.learning_engagement_daily
UNION ALL SELECT 'learning_heartbeat_states', COUNT(*) FROM override.learning_heartbeat_states
ORDER BY table_name;

-- B3. Verify legacy catalog backfill (expect IsLegacy=true on OVR-* nodes,
--     and IsActiveLibrary=true on topics with existing lessons/progress)
SELECT "NodeType", "IsLegacy", "IsActiveLibrary", "IsArchived", COUNT(*) AS node_count
FROM override.catalog_nodes
GROUP BY 1, 2, 3, 4
ORDER BY 1, 2, 3, 4;

-- B4. Verify every existing active published lesson's topic is active and has CategoryId
SELECT l."TopicId", t."Name", t."CategoryId", t."IsActiveLibrary", t."IsArchived", t."IsLegacy", l."Revision"
FROM override.lessons l
JOIN override.catalog_nodes t ON t."Id" = l."TopicId"
WHERE l."Status" = 'Published' AND l."IsActivePublished" = TRUE
ORDER BY t."Name";

-- B5. Verify bookmark migration preserved all existing bookmarks
SELECT "BookmarkType", "TargetKey", COUNT(*) AS bookmark_count
FROM override.bookmarks
GROUP BY 1, 2
ORDER BY 1, 2;

-- B6. Verify new FTS and pg_trgm GIN indexes exist on override.lesson_search_entries
SELECT indexname, indexdef
FROM pg_indexes
WHERE schemaname = 'override'
  AND tablename = 'lesson_search_entries'
ORDER BY indexname;

-- B7. Verify pg_trgm extension is installed
SELECT e.extname, n.nspname AS installed_schema, e.extversion
FROM pg_extension e
JOIN pg_namespace n ON n.oid = e.extnamespace
WHERE e.extname = 'pg_trgm';

-- B8. Verify `override` SCHEMA effective permissions (runtime, PUBLIC ACL, anon, authenticated)
--     PUBLIC is checked via `aclexplode` where grantee = 0 (never has_schema_privilege('public',...)).
--     Expected:
--       runtime_usage = TRUE, runtime_create = FALSE
--       public_any_privs = 0
--       anon_usage = FALSE, anon_create = FALSE
--       auth_usage = FALSE, auth_create = FALSE
SELECT
    has_schema_privilege('override_app_runtime', 'override', 'USAGE')  AS runtime_usage,
    has_schema_privilege('override_app_runtime', 'override', 'CREATE') AS runtime_create,
    (
        SELECT COUNT(*)
        FROM pg_namespace n
        CROSS JOIN LATERAL aclexplode(COALESCE(n.nspacl, acldefault('n', n.nspowner))) acl
        WHERE n.nspname = 'override'
          AND acl.grantee = 0
    ) AS public_schema_acl_entries,
    CASE WHEN EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'anon')
         THEN has_schema_privilege('anon', 'override', 'USAGE') ELSE FALSE END AS anon_usage,
    CASE WHEN EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'anon')
         THEN has_schema_privilege('anon', 'override', 'CREATE') ELSE FALSE END AS anon_create,
    CASE WHEN EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'authenticated')
         THEN has_schema_privilege('authenticated', 'override', 'USAGE') ELSE FALSE END AS auth_usage,
    CASE WHEN EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'authenticated')
         THEN has_schema_privilege('authenticated', 'override', 'CREATE') ELSE FALSE END AS auth_create;

-- B9. Verify EFFECTIVE runtime table permissions & PUBLIC/anon/authenticated isolation
--     on all 4 new tables.
--     Expected:
--       rt_select, rt_insert, rt_update, rt_delete = TRUE
--       rt_truncate, rt_references, rt_trigger     = FALSE
--       public_acl_entries                         = 0
--       anon_any_priv, auth_any_priv               = FALSE
SELECT
    n.nspname || '.' || c.relname AS table_name,
    has_table_privilege('override_app_runtime', c.oid, 'SELECT')     AS rt_select,
    has_table_privilege('override_app_runtime', c.oid, 'INSERT')     AS rt_insert,
    has_table_privilege('override_app_runtime', c.oid, 'UPDATE')     AS rt_update,
    has_table_privilege('override_app_runtime', c.oid, 'DELETE')     AS rt_delete,
    has_table_privilege('override_app_runtime', c.oid, 'TRUNCATE')   AS rt_truncate,
    has_table_privilege('override_app_runtime', c.oid, 'REFERENCES') AS rt_references,
    has_table_privilege('override_app_runtime', c.oid, 'TRIGGER')    AS rt_trigger,
    (
        SELECT COUNT(*)
        FROM aclexplode(COALESCE(c.relacl, acldefault('r', c.relowner))) acl
        WHERE acl.grantee = 0
    ) AS public_acl_entries,
    CASE WHEN EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'anon')
         THEN (
             has_table_privilege('anon', c.oid, 'SELECT')
             OR has_table_privilege('anon', c.oid, 'INSERT')
             OR has_table_privilege('anon', c.oid, 'UPDATE')
             OR has_table_privilege('anon', c.oid, 'DELETE')
         )
         ELSE FALSE END AS anon_any_priv,
    CASE WHEN EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'authenticated')
         THEN (
             has_table_privilege('authenticated', c.oid, 'SELECT')
             OR has_table_privilege('authenticated', c.oid, 'INSERT')
             OR has_table_privilege('authenticated', c.oid, 'UPDATE')
             OR has_table_privilege('authenticated', c.oid, 'DELETE')
         )
         ELSE FALSE END AS auth_any_priv
FROM pg_class c
JOIN pg_namespace n ON n.oid = c.relnamespace
WHERE n.nspname = 'override'
  AND c.relname IN (
      'lesson_search_entries',
      'admin_audit_logs',
      'learning_engagement_daily',
      'learning_heartbeat_states'
  )
ORDER BY c.relname;
