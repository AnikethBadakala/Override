-- OVERRIDE — Post-Migration Verification: Independent Assessment Module V1.0
-- Run read-only after executing migration 20261226084904_IndependentAssessmentsV1
-- (or backend/sql/independent-assessments-v1.sql).

-- 1. Verify EF Core migration history
SELECT "MigrationId", "ProductVersion"
FROM override."__EFMigrationsHistory"
ORDER BY "MigrationId";

-- 2. Verify tables exist (expected: 3 tables)
SELECT table_name
FROM information_schema.tables
WHERE table_schema = 'override'
  AND table_name IN (
      'independent_assessments',
      'independent_assessment_versions',
      'independent_assessment_attempts'
  )
ORDER BY table_name;

-- 3. Verify indexes exist (expected: 13 total = 3 PK + 10 secondary/unique indexes)
SELECT tablename, indexname, indexdef
FROM pg_indexes
WHERE schemaname = 'override'
  AND tablename IN (
      'independent_assessments',
      'independent_assessment_versions',
      'independent_assessment_attempts'
  )
ORDER BY tablename, indexname;

-- 4. Verify least-privilege grants (override_app_runtime has SELECT, INSERT, UPDATE, DELETE only; anon/authenticated/PUBLIC have none)
SELECT table_name, grantee, string_agg(privilege_type, ', ' ORDER BY privilege_type) AS privileges
FROM information_schema.role_table_grants
WHERE table_schema = 'override'
  AND table_name IN (
      'independent_assessments',
      'independent_assessment_versions',
      'independent_assessment_attempts'
  )
GROUP BY table_name, grantee
ORDER BY table_name, grantee;

-- 5. Verify foreign keys and delete behaviors (expected: 5 FKs)
SELECT tc.table_name, tc.constraint_name, ccu.table_name AS referenced_table, rc.delete_rule
FROM information_schema.table_constraints tc
JOIN information_schema.constraint_column_usage ccu
  ON tc.constraint_name = ccu.constraint_name AND tc.table_schema = ccu.table_schema
JOIN information_schema.referential_constraints rc
  ON tc.constraint_name = rc.constraint_name AND tc.constraint_schema = rc.constraint_schema
WHERE tc.table_schema = 'override'
  AND tc.constraint_type = 'FOREIGN KEY'
  AND tc.table_name IN (
      'independent_assessments',
      'independent_assessment_versions',
      'independent_assessment_attempts'
  )
ORDER BY tc.table_name, tc.constraint_name;

-- 6. Strict parity assertion block (fails fast on any mismatch)
DO $$
DECLARE
    v_missing_indexes text[];
    v_missing_fks text[];
    v_bad_grants integer;
BEGIN
    SELECT array_agg(expected)
    INTO v_missing_indexes
    FROM unnest(ARRAY[
        'PK_independent_assessments',
        'IX_independent_assessments_OwnerUserId_Category',
        'IX_independent_assessments_OwnerUserId_IsRemoved_CreatedAtUtc',
        'IX_independent_assessments_OwnerUserId_SubjectNameNormalized',
        'PK_independent_assessment_versions',
        'IX_independent_assessment_versions_AssessmentId_Version',
        'PK_independent_assessment_attempts',
        'IX_independent_assessment_attempts_AssessmentId',
        'IX_independent_assessment_attempts_AssessmentVersionId',
        'IX_independent_assessment_attempts_UserId_AssessmentId_Attempt~',
        'IX_independent_assessment_attempts_UserId_CompletedAtUtc',
        'IX_independent_assessment_attempts_UserId_Status',
        'IX_independent_assessment_attempts_UserId_SubjectNameNormalized'
    ]) AS expected
    WHERE NOT EXISTS (
        SELECT 1 FROM pg_indexes
        WHERE schemaname = 'override' AND indexname = expected
    );

    IF v_missing_indexes IS NOT NULL THEN
        RAISE EXCEPTION 'VERIFY FAILED: missing indexes: %', v_missing_indexes;
    END IF;

    SELECT array_agg(expected)
    INTO v_missing_fks
    FROM unnest(ARRAY[
        'FK_independent_assessments_user_profiles_OwnerUserId',
        'FK_independent_assessment_versions_independent_assessments_Ass~',
        'FK_independent_assessment_attempts_user_profiles_UserId',
        'FK_independent_assessment_attempts_independent_assessments_Ass~',
        'FK_independent_assessment_attempts_independent_assessment_vers~'
    ]) AS expected
    WHERE NOT EXISTS (
        SELECT 1 FROM information_schema.table_constraints
        WHERE table_schema = 'override'
          AND constraint_type = 'FOREIGN KEY'
          AND constraint_name = expected
    );

    IF v_missing_fks IS NOT NULL THEN
        RAISE EXCEPTION 'VERIFY FAILED: missing foreign keys: %', v_missing_fks;
    END IF;

    SELECT COUNT(*)
    INTO v_bad_grants
    FROM information_schema.role_table_grants
    WHERE table_schema = 'override'
      AND table_name IN (
          'independent_assessments',
          'independent_assessment_versions',
          'independent_assessment_attempts'
      )
      AND (
          grantee IN ('PUBLIC', 'anon', 'authenticated')
          OR (grantee = 'override_app_runtime' AND privilege_type NOT IN ('SELECT', 'INSERT', 'UPDATE', 'DELETE'))
      );

    IF v_bad_grants > 0 THEN
        RAISE EXCEPTION 'VERIFY FAILED: found % disallowed grants on independent assessment tables.', v_bad_grants;
    END IF;
END $$;

-- 7. Verify row counts & zero orphans
SELECT
    (SELECT COUNT(*) FROM override.independent_assessments) AS assessments_count,
    (SELECT COUNT(*) FROM override.independent_assessment_versions) AS versions_count,
    (SELECT COUNT(*) FROM override.independent_assessment_attempts) AS attempts_count,
    (SELECT COUNT(*) FROM override.independent_assessment_versions v
      LEFT JOIN override.independent_assessments a ON a."Id" = v."AssessmentId"
      WHERE a."Id" IS NULL) AS orphaned_versions,
    (SELECT COUNT(*) FROM override.independent_assessment_attempts t
      LEFT JOIN override.independent_assessments a ON a."Id" = t."AssessmentId"
      WHERE a."Id" IS NULL) AS orphaned_attempts;
