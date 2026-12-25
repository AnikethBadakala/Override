-- OVERRIDE — Post-Migration Verification Script (Fail-Fast)
-- Run read-only checks after executing project-lab-and-content-lifecycle.sql.
-- Raises an explicit exception on any missing object, constraint mismatch, or privilege leak.

DO $$
DECLARE
    missing_count integer;
    leak_count integer;
    tbl text;
    required_tables text[] := ARRAY[
        'project_categories',
        'projects',
        'project_revisions',
        'project_packages',
        'project_package_blobs',
        'user_project_enrollments',
        'user_project_task_progress',
        'project_bookmarks'
    ];
    required_indexes text[] := ARRAY[
        'IX_project_categories_Slug',
        'IX_project_categories_DisplayOrder',
        'IX_projects_CategoryId',
        'IX_projects_Difficulty',
        'IX_projects_Title',
        'IX_projects_IsArchived_IsContentDeleted',
        'IX_project_revisions_ProjectId_Revision',
        'ix_project_revisions_single_active_published',
        'IX_project_revisions_PublishedByUserId',
        'IX_project_revisions_Status',
        'IX_project_packages_ProjectRevisionId_PackageKind_Language',
        'IX_project_packages_ProjectId_ResourceKey',
        'IX_project_packages_UploadedByUserId',
        'IX_user_project_enrollments_UserId_ProjectId',
        'IX_user_project_enrollments_ProjectId_SelectedLanguage',
        'IX_user_project_task_progress_UserId_ProjectId_Language_Milest~',
        'IX_user_project_task_progress_ProjectId_UserId',
        'IX_project_bookmarks_ProjectId',
        'IX_project_bookmarks_UserId_ProjectId',
        'IX_project_bookmarks_UserId_CreatedAtUtc'
    ];
    idx text;
    fk_deltype "char";
BEGIN
    -- 1. Required runtime role exists
    IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'override_app_runtime') THEN
        RAISE EXCEPTION 'VERIFY FAILED: runtime role override_app_runtime does not exist.';
    END IF;

    -- 2. Workstream A columns on catalog_nodes and assessment_attempts
    SELECT COUNT(*) INTO missing_count
    FROM (VALUES
        ('catalog_nodes', 'IsContentDeleted', 'boolean', 'NO'),
        ('catalog_nodes', 'ContentDeletedAtUtc', 'timestamp with time zone', 'YES'),
        ('assessment_attempts', 'HistoricalLessonTitle', 'character varying', 'YES'),
        ('assessment_attempts', 'LessonId', 'uuid', 'YES')
    ) AS req(t, c, dt, n)
    WHERE NOT EXISTS (
        SELECT 1 FROM information_schema.columns col
        WHERE col.table_schema = 'override'
          AND col.table_name = req.t
          AND col.column_name = req.c
          AND col.data_type = req.dt
          AND col.is_nullable = req.n
    );
    IF missing_count > 0 THEN
        RAISE EXCEPTION 'VERIFY FAILED: % required Workstream A column(s) missing or mismatched.', missing_count;
    END IF;

    -- 3. Verify FK_assessment_attempts_lessons_LessonId uses ON DELETE SET NULL ('n')
    SELECT con.confdeltype INTO fk_deltype
    FROM pg_constraint con
    JOIN pg_class rel ON rel.oid = con.conrelid
    JOIN pg_namespace nsp ON nsp.oid = rel.relnamespace
    WHERE nsp.nspname = 'override'
      AND rel.relname = 'assessment_attempts'
      AND con.conname = 'FK_assessment_attempts_lessons_LessonId'
      AND con.contype = 'f';
    IF fk_deltype IS DISTINCT FROM 'n' THEN
        RAISE EXCEPTION 'VERIFY FAILED: FK_assessment_attempts_lessons_LessonId confdeltype is %, expected n (SET NULL).', fk_deltype;
    END IF;

    -- 4. Verify all 8 Project Lab tables exist
    FOREACH tbl IN ARRAY required_tables LOOP
        IF NOT EXISTS (
            SELECT 1 FROM information_schema.tables
            WHERE table_schema = 'override' AND table_name = tbl
        ) THEN
            RAISE EXCEPTION 'VERIFY FAILED: table override.% is missing.', tbl;
        END IF;
    END LOOP;

    -- 5. Verify all 20 Project Lab indexes exist
    FOREACH idx IN ARRAY required_indexes LOOP
        IF NOT EXISTS (
            SELECT 1 FROM pg_indexes
            WHERE schemaname = 'override' AND indexname = idx
        ) THEN
            RAISE EXCEPTION 'VERIFY FAILED: index override.% is missing.', idx;
        END IF;
    END LOOP;

    -- 6. Verify schema override runtime isolation
    IF NOT has_schema_privilege('override_app_runtime', 'override', 'USAGE') THEN
        RAISE EXCEPTION 'VERIFY FAILED: override_app_runtime lacks USAGE on schema override.';
    END IF;
    IF has_schema_privilege('override_app_runtime', 'override', 'CREATE') THEN
        RAISE EXCEPTION 'VERIFY FAILED: override_app_runtime unexpectedly has CREATE on schema override.';
    END IF;
    IF has_schema_privilege('public', 'override', 'USAGE')
       OR (EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'anon') AND has_schema_privilege('anon', 'override', 'USAGE'))
       OR (EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'authenticated') AND has_schema_privilege('authenticated', 'override', 'USAGE')) THEN
        RAISE EXCEPTION 'VERIFY FAILED: PUBLIC/anon/authenticated has unexpected USAGE on schema override.';
    END IF;

    -- 7. Verify exact least-privilege DML on all 8 new tables and zero PUBLIC/anon/authenticated ACLs
    FOREACH tbl IN ARRAY required_tables LOOP
        IF NOT (
            has_table_privilege('override_app_runtime', format('override.%I', tbl), 'SELECT')
            AND has_table_privilege('override_app_runtime', format('override.%I', tbl), 'INSERT')
            AND has_table_privilege('override_app_runtime', format('override.%I', tbl), 'UPDATE')
            AND has_table_privilege('override_app_runtime', format('override.%I', tbl), 'DELETE')
        ) THEN
            RAISE EXCEPTION 'VERIFY FAILED: override_app_runtime lacks full DML on override.%.', tbl;
        END IF;

        IF (
            has_table_privilege('override_app_runtime', format('override.%I', tbl), 'TRUNCATE')
            OR has_table_privilege('override_app_runtime', format('override.%I', tbl), 'REFERENCES')
            OR has_table_privilege('override_app_runtime', format('override.%I', tbl), 'TRIGGER')
        ) THEN
            RAISE EXCEPTION 'VERIFY FAILED: override_app_runtime has excessive privileges on override.%.', tbl;
        END IF;

        SELECT COUNT(*) INTO leak_count
        FROM pg_class c
        JOIN pg_namespace n ON n.oid = c.relnamespace
        CROSS JOIN LATERAL aclexplode(COALESCE(c.relacl, acldefault('r', c.relowner))) acl
        WHERE n.nspname = 'override'
          AND c.relname = tbl
          AND (
              acl.grantee = 0 -- PUBLIC
              OR pg_get_userbyid(acl.grantee) IN ('anon', 'authenticated')
          );
        IF leak_count > 0 THEN
            RAISE EXCEPTION 'VERIFY FAILED: % unintended ACL entry(ies) for PUBLIC/anon/authenticated on override.%.', leak_count, tbl;
        END IF;
    END LOOP;

    -- 8. Verify key FK delete behaviors
    IF EXISTS (
        SELECT 1
        FROM (VALUES
            ('projects', 'FK_projects_project_categories_CategoryId', 'r'),
            ('project_revisions', 'FK_project_revisions_projects_ProjectId', 'r'),
            ('project_revisions', 'FK_project_revisions_user_profiles_PublishedByUserId', 'n'),
            ('project_packages', 'FK_project_packages_projects_ProjectId', 'r'),
            ('project_packages', 'FK_project_packages_project_revisions_ProjectRevisionId', 'c'),
            ('project_packages', 'FK_project_packages_user_profiles_UploadedByUserId', 'n'),
            ('project_package_blobs', 'FK_project_package_blobs_project_packages_PackageId', 'c'),
            ('user_project_enrollments', 'FK_user_project_enrollments_user_profiles_UserId', 'c'),
            ('user_project_enrollments', 'FK_user_project_enrollments_projects_ProjectId', 'r'),
            ('user_project_task_progress', 'FK_user_project_task_progress_user_profiles_UserId', 'c'),
            ('user_project_task_progress', 'FK_user_project_task_progress_projects_ProjectId', 'r'),
            ('project_bookmarks', 'FK_project_bookmarks_user_profiles_UserId', 'c'),
            ('project_bookmarks', 'FK_project_bookmarks_projects_ProjectId', 'r')
        ) AS req(t, cname, deltype)
        WHERE NOT EXISTS (
            SELECT 1 FROM pg_constraint con
            JOIN pg_class rel ON rel.oid = con.conrelid
            JOIN pg_namespace nsp ON nsp.oid = rel.relnamespace
            WHERE nsp.nspname = 'override'
              AND rel.relname = req.t
              AND con.conname = req.cname
              AND con.contype = 'f'
              AND con.confdeltype::text = req.deltype
        )
    ) THEN
        RAISE EXCEPTION 'VERIFY FAILED: one or more Project Lab foreign key constraints or delete behaviors mismatched.';
    END IF;

    RAISE NOTICE 'VERIFY PASSED: Project Lab and Content Lifecycle schema, FKs, indexes, and runtime ACLs verified.';
END $$;

-- Summary outputs
SELECT table_name, column_name, data_type, character_maximum_length, is_nullable
FROM information_schema.columns
WHERE table_schema = 'override'
  AND (
      (table_name = 'catalog_nodes' AND column_name IN ('IsContentDeleted', 'ContentDeletedAtUtc'))
      OR (table_name = 'assessment_attempts' AND column_name IN ('LessonId', 'HistoricalLessonTitle'))
  )
ORDER BY table_name, column_name;

SELECT table_name,
       has_table_privilege('override_app_runtime', format('override.%I', table_name), 'SELECT') AS rt_sel,
       has_table_privilege('override_app_runtime', format('override.%I', table_name), 'INSERT') AS rt_ins,
       has_table_privilege('override_app_runtime', format('override.%I', table_name), 'UPDATE') AS rt_upd,
       has_table_privilege('override_app_runtime', format('override.%I', table_name), 'DELETE') AS rt_del,
       has_table_privilege('override_app_runtime', format('override.%I', table_name), 'TRUNCATE') AS rt_trunc
FROM information_schema.tables
WHERE table_schema = 'override'
  AND table_name IN (
      'project_categories', 'projects', 'project_revisions', 'project_packages',
      'project_package_blobs', 'user_project_enrollments', 'user_project_task_progress', 'project_bookmarks'
  )
ORDER BY table_name;

SELECT 'user_profiles' AS tbl, COUNT(*) AS cnt FROM override.user_profiles
UNION ALL SELECT 'catalog_nodes', COUNT(*) FROM override.catalog_nodes
UNION ALL SELECT 'lessons', COUNT(*) FROM override.lessons
UNION ALL SELECT 'assessment_attempts', COUNT(*) FROM override.assessment_attempts
UNION ALL SELECT 'bookmarks', COUNT(*) FROM override.bookmarks;
