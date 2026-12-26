-- =============================================================================
-- OVERRIDE — Knowledge Library Superseded Payload Inventory & Safe Cleanup
-- =============================================================================
-- SCOPE: Knowledge Library (override.lessons) ONLY.
--        Does NOT touch AI Project Lab, Assessment Prompt Templates,
--        Reference Library, active published content, unpublished drafts,
--        or any learner/assessment history.
-- SAFETY:
--   1. Verify the target database before running.
--   2. Create and verify a production backup (pg_dump / Supabase backup) FIRST.
--   3. Run Section A (Read-Only Inventory) first to inspect affected rows & sizes.
--   4. Run Section B (Idempotent Cleanup) only after backup verification.
--   5. Run Section C (Post-Cleanup Verification).
--   6. Do NOT run disruptive VACUUM FULL automatically.
-- =============================================================================

-- -----------------------------------------------------------------------------
-- SECTION A: Read-Only Inventory & Storage Report (Before Cleanup)
-- -----------------------------------------------------------------------------
SELECT
    current_database() AS target_database,
    current_schema()   AS target_schema,
    pg_size_pretty(pg_database_size(current_database())) AS db_total_size,
    pg_size_pretty(pg_total_relation_size('override.lessons')) AS lessons_table_total_size,
    pg_size_pretty(pg_relation_size('override.lessons')) AS lessons_heap_size,
    pg_size_pretty(pg_total_relation_size('override.lessons') - pg_relation_size('override.lessons')) AS lessons_toast_and_index_size;

SELECT
    CASE
        WHEN "IsActivePublished" = TRUE THEN 'Active Published (KEEP)'
        WHEN "Status" = 'Draft' AND "IsActivePublished" = FALSE THEN 'Unpublished Draft (KEEP)'
        WHEN "Status" = 'Published' AND "IsActivePublished" = FALSE AND "PayloadPurged" = FALSE THEN 'Superseded Published (PURGE PAYLOAD)'
        WHEN "Status" = 'Published' AND "IsActivePublished" = FALSE AND "PayloadPurged" = TRUE THEN 'Superseded Published (Already Purged)'
        ELSE 'Other'
    END AS revision_category,
    COUNT(*) AS row_count,
    COALESCE(SUM(octet_length("DocumentJson"::text)), 0) AS logical_json_bytes,
    pg_size_pretty(COALESCE(SUM(octet_length("DocumentJson"::text)), 0)::bigint) AS logical_json_pretty
FROM override.lessons
GROUP BY 1
ORDER BY 1;

-- Foreign-key dependency check: assessment attempts referencing superseded lessons
SELECT COUNT(*) AS attempts_referencing_superseded_lessons
FROM override.assessment_attempts a
JOIN override.lessons l ON l."Id" = a."LessonId"
WHERE l."Status" = 'Published'
  AND l."IsActivePublished" = FALSE
  AND l."PayloadPurged" = FALSE;

-- -----------------------------------------------------------------------------
-- SECTION B: Safe, Idempotent Superseded Payload Cleanup
-- (Uncomment BEGIN / COMMIT only after verifying target DB & backup!)
-- -----------------------------------------------------------------------------
/*
BEGIN;

-- 1. Snapshot historical lesson titles onto any linked assessment attempts
--    where HistoricalLessonTitle is not yet populated.
UPDATE override.assessment_attempts a
SET "HistoricalLessonTitle" = l."Title"
FROM override.lessons l
WHERE a."LessonId" = l."Id"
  AND (a."HistoricalLessonTitle" IS NULL OR a."HistoricalLessonTitle" = '')
  AND l."Status" = 'Published'
  AND l."IsActivePublished" = FALSE
  AND l."PayloadPurged" = FALSE;

-- 2. Remove superseded educational JSON payloads while keeping metadata rows
--    and all foreign-key identifiers intact.
UPDATE override.lessons
SET
    "DocumentJson" = '{}'::jsonb,
    "PayloadPurged" = TRUE,
    "PayloadPurgedAtUtc" = NOW(),
    "UpdatedAtUtc" = NOW()
WHERE "Status" = 'Published'
  AND "IsActivePublished" = FALSE
  AND "PayloadPurged" = FALSE;

COMMIT;
*/

-- -----------------------------------------------------------------------------
-- SECTION C: Post-Cleanup Verification (Read-Only)
-- -----------------------------------------------------------------------------
SELECT
    COUNT(*) FILTER (WHERE "IsActivePublished" = TRUE AND octet_length("DocumentJson"::text) > 2) AS active_published_with_payload,
    COUNT(*) FILTER (WHERE "Status" = 'Draft' AND "IsActivePublished" = FALSE AND octet_length("DocumentJson"::text) > 2) AS drafts_with_payload,
    COUNT(*) FILTER (WHERE "Status" = 'Published' AND "IsActivePublished" = FALSE AND "PayloadPurged" = FALSE) AS remaining_unpurged_superseded,
    COUNT(*) FILTER (WHERE "PayloadPurged" = TRUE) AS purged_metadata_only_rows,
    pg_size_pretty(COALESCE(SUM(octet_length("DocumentJson"::text)), 0)::bigint) AS total_logical_json_remaining
FROM override.lessons;

-- NOTE ON DISK SPACE RECLAMATION:
-- Updating "DocumentJson" to '{}'::jsonb immediately removes logical payload bytes
-- and allows PostgreSQL autovacuum to mark dead tuples as reusable for future writes.
-- Physical OS file size may remain unchanged until autovacuum/pg_repack runs.
-- Do NOT execute VACUUM FULL during peak hours because it takes an ACCESS EXCLUSIVE lock.
