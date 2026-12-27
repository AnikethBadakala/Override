-- =============================================================================
-- OVERRIDE — AI Project Lab Superseded Payload Inventory & Safe Cleanup
-- =============================================================================
-- SCOPE: AI Project Lab (override.project_revisions, override.project_packages,
--        override.project_package_blobs) ONLY.
--        Does NOT touch active published projects, unpublished replacement drafts,
--        shared/deduplicated blobs still referenced by active or draft revisions,
--        or any learner enrollment/task progress/bookmark records.
-- SAFETY:
--   1. Verify the target database before running.
--   2. Create and verify a production backup (pg_dump / Supabase backup) FIRST.
--   3. Run Section A (Read-Only Inventory) first.
--   4. Run Section B (Idempotent Cleanup) only after backup verification.
--   5. Run Section C (Post-Cleanup Verification).
--   6. Do NOT run VACUUM FULL automatically.
-- =============================================================================

-- -----------------------------------------------------------------------------
-- SECTION A: Read-Only Inventory & Logical Storage Report (Before Cleanup)
-- -----------------------------------------------------------------------------
SELECT
    current_database() AS target_database,
    pg_size_pretty(pg_database_size(current_database())) AS db_total_size,
    pg_size_pretty(pg_total_relation_size('override.project_revisions')) AS project_revisions_size,
    pg_size_pretty(pg_total_relation_size('override.project_package_blobs')) AS project_blobs_size;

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
FROM override.project_revisions
GROUP BY 1
ORDER BY 1;

SELECT
    COUNT(*) AS obsolete_unshared_packages,
    COALESCE(SUM(b.blob_bytes), 0) AS obsolete_blob_bytes,
    pg_size_pretty(COALESCE(SUM(b.blob_bytes), 0)::bigint) AS obsolete_blob_pretty
FROM override.project_packages p
JOIN override.project_revisions r ON r."Id" = p."ProjectRevisionId"
LEFT JOIN (
    SELECT "PackageId", octet_length("ContentBytes") AS blob_bytes
    FROM override.project_package_blobs
) b ON b."PackageId" = p."Id"
WHERE r."Status" = 'Published'
  AND r."IsActivePublished" = FALSE
  AND r."PayloadPurged" = FALSE
  AND p."Sha256Checksum" NOT IN (
      SELECT kp."Sha256Checksum"
      FROM override.project_packages kp
      JOIN override.project_revisions kr ON kr."Id" = kp."ProjectRevisionId"
      WHERE kr."IsActivePublished" = TRUE
         OR (kr."Status" = 'Draft' AND kr."PayloadPurged" = FALSE)
  );

-- -----------------------------------------------------------------------------
-- SECTION B: Safe, Idempotent Superseded Payload Cleanup
-- -----------------------------------------------------------------------------
BEGIN;

DELETE FROM override.project_package_blobs b
USING override.project_packages p, override.project_revisions r
WHERE b."PackageId" = p."Id"
  AND p."ProjectRevisionId" = r."Id"
  AND r."Status" = 'Published'
  AND r."IsActivePublished" = FALSE
  AND r."PayloadPurged" = FALSE
  AND p."Sha256Checksum" NOT IN (
      SELECT kp."Sha256Checksum"
      FROM override.project_packages kp
      JOIN override.project_revisions kr ON kr."Id" = kp."ProjectRevisionId"
      WHERE kr."IsActivePublished" = TRUE
         OR (kr."Status" = 'Draft' AND kr."PayloadPurged" = FALSE)
  );

DELETE FROM override.project_packages p
USING override.project_revisions r
WHERE p."ProjectRevisionId" = r."Id"
  AND r."Status" = 'Published'
  AND r."IsActivePublished" = FALSE
  AND r."PayloadPurged" = FALSE
  AND p."Sha256Checksum" NOT IN (
      SELECT kp."Sha256Checksum"
      FROM override.project_packages kp
      JOIN override.project_revisions kr ON kr."Id" = kp."ProjectRevisionId"
      WHERE kr."IsActivePublished" = TRUE
         OR (kr."Status" = 'Draft' AND kr."PayloadPurged" = FALSE)
  );

UPDATE override.project_revisions
SET
    "DocumentJson" = '{}'::jsonb,
    "PayloadPurged" = TRUE,
    "PayloadPurgedAtUtc" = NOW(),
    "UpdatedAtUtc" = NOW()
WHERE "Status" = 'Published'
  AND "IsActivePublished" = FALSE
  AND "PayloadPurged" = FALSE;

COMMIT;

-- -----------------------------------------------------------------------------
-- SECTION C: Post-Cleanup Verification (Read-Only)
-- -----------------------------------------------------------------------------
SELECT
    COUNT(*) FILTER (WHERE "IsActivePublished" = TRUE AND octet_length("DocumentJson"::text) > 2) AS active_published_with_payload,
    COUNT(*) FILTER (WHERE "Status" = 'Draft' AND "IsActivePublished" = FALSE AND octet_length("DocumentJson"::text) > 2) AS drafts_with_payload,
    COUNT(*) FILTER (WHERE "Status" = 'Published' AND "IsActivePublished" = FALSE AND "PayloadPurged" = FALSE) AS remaining_unpurged_superseded,
    COUNT(*) FILTER (WHERE "PayloadPurged" = TRUE) AS purged_metadata_only_rows,
    pg_size_pretty(COALESCE(SUM(octet_length("DocumentJson"::text)), 0)::bigint) AS total_logical_json_remaining
FROM override.project_revisions;
