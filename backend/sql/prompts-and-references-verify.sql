-- OVERRIDE — Post-Migration Verification: Assessment Prompt Templates & Reference Library
-- Expected MigrationId: 20261226091201_PromptsAndReferences

-- 1. Verify EF Core migration history entry
SELECT "MigrationId", "ProductVersion"
FROM override."__EFMigrationsHistory"
WHERE "MigrationId" = '20261226091201_PromptsAndReferences';

-- 2. Verify all 4 new tables exist in schema override
SELECT table_name
FROM information_schema.tables
WHERE table_schema = 'override'
  AND table_name IN (
      'assessment_prompt_templates',
      'assessment_prompt_revisions',
      'reference_categories',
      'reference_documents'
  )
ORDER BY table_name;

-- 3. Verify least-privilege grants for override_app_runtime
SELECT table_name, privilege_type
FROM information_schema.role_table_grants
WHERE grantee = 'override_app_runtime'
  AND table_schema = 'override'
  AND table_name IN (
      'assessment_prompt_templates',
      'assessment_prompt_revisions',
      'reference_categories',
      'reference_documents'
  )
ORDER BY table_name, privilege_type;

-- 3b. Verify NO unintended grants exist for PUBLIC, anon, or authenticated
SELECT grantee, table_name, privilege_type
FROM information_schema.role_table_grants
WHERE grantee IN ('PUBLIC', 'anon', 'authenticated')
  AND table_schema = 'override'
  AND table_name IN (
      'assessment_prompt_templates',
      'assessment_prompt_revisions',
      'reference_categories',
      'reference_documents'
  )
ORDER BY grantee, table_name, privilege_type;

-- 4. Verify ON DELETE SET NULL on shared ownership user FKs
SELECT
    tc.table_name,
    tc.constraint_name,
    rc.delete_rule
FROM information_schema.table_constraints tc
JOIN information_schema.referential_constraints rc
    ON tc.constraint_name = rc.constraint_name
   AND tc.constraint_schema = rc.constraint_schema
WHERE tc.table_schema = 'override'
  AND tc.table_name IN (
      'assessment_prompt_templates',
      'assessment_prompt_revisions',
      'reference_documents'
  )
ORDER BY tc.table_name, tc.constraint_name;

-- 5. Verify existing data row counts are preserved (non-destructive sanity check)
SELECT
    (SELECT COUNT(*) FROM override.user_profiles) AS users,
    (SELECT COUNT(*) FROM override.lessons) AS lessons,
    (SELECT COUNT(*) FROM override.independent_assessments) AS independent_assessments,
    (SELECT COUNT(*) FROM override.assessment_prompt_templates) AS prompt_templates,
    (SELECT COUNT(*) FROM override.reference_documents) AS reference_documents;
