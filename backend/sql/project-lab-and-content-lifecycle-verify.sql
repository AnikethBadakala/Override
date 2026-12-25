-- OVERRIDE — Post-Migration Verification Script
-- Run read-only checks after executing project-lab-and-content-lifecycle.sql

SELECT column_name, data_type, is_nullable
FROM information_schema.columns
WHERE table_schema = 'override'
  AND table_name = 'catalog_nodes'
  AND column_name IN ('IsContentDeleted', 'ContentDeletedAtUtc')
ORDER BY column_name;

SELECT column_name, data_type, is_nullable
FROM information_schema.columns
WHERE table_schema = 'override'
  AND table_name = 'assessment_attempts'
  AND column_name IN ('LessonId', 'HistoricalLessonTitle')
ORDER BY column_name;

SELECT table_name
FROM information_schema.tables
WHERE table_schema = 'override'
  AND table_name IN (
      'project_categories',
      'projects',
      'project_revisions',
      'project_packages',
      'project_package_blobs',
      'user_project_enrollments',
      'user_project_task_progress',
      'project_bookmarks'
  )
ORDER BY table_name;

-- Confirm no unintended grants were added to PUBLIC, anon, or authenticated
SELECT table_name, grantee, privilege_type
FROM information_schema.role_table_grants
WHERE table_schema = 'override'
  AND table_name LIKE 'project%'
  AND grantee IN ('PUBLIC', 'anon', 'authenticated');
