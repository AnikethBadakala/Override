-- =============================================================================
-- OVERRIDE — Independent Knowledge Library Migration & Safe Legacy Backfill
-- =============================================================================
-- Migration ID: 20261224184148_IndependentKnowledgeLibrary
-- Target schema: override (strictly additive; no tables dropped, no FKs removed,
--                no legacy catalog or user learning data deleted).
--
-- IMPORTANT:
--   - DO NOT run automatically against production without explicit approval.
--   - Take a database backup / snapshot before applying to production.
--   - Run with the privileged migration role (NOT override_app_runtime).
--   - Runtime role DML permissions on override.catalog_nodes are automatically
--     preserved for the newly added columns.
-- =============================================================================

START TRANSACTION;

-- 1. Additive schema changes (idempotent)
DO $EF$
BEGIN
    IF NOT EXISTS (SELECT 1 FROM override."__EFMigrationsHistory" WHERE "MigrationId" = '20261224184148_IndependentKnowledgeLibrary') THEN
        ALTER TABLE override.catalog_nodes ADD COLUMN IF NOT EXISTS "CategoryId" character varying(32);
        ALTER TABLE override.catalog_nodes ADD COLUMN IF NOT EXISTS "Description" text;
        ALTER TABLE override.catalog_nodes ADD COLUMN IF NOT EXISTS "DisplayOrder" integer NOT NULL DEFAULT 0;
        ALTER TABLE override.catalog_nodes ADD COLUMN IF NOT EXISTS "IsActiveLibrary" boolean NOT NULL DEFAULT FALSE;
        ALTER TABLE override.catalog_nodes ADD COLUMN IF NOT EXISTS "IsArchived" boolean NOT NULL DEFAULT FALSE;
        ALTER TABLE override.catalog_nodes ADD COLUMN IF NOT EXISTS "IsLegacy" boolean NOT NULL DEFAULT FALSE;
        ALTER TABLE override.catalog_nodes ADD COLUMN IF NOT EXISTS "TagsJson" jsonb;

        CREATE INDEX IF NOT EXISTS "IX_catalog_nodes_CategoryId"
            ON override.catalog_nodes ("CategoryId");
        CREATE INDEX IF NOT EXISTS "IX_catalog_nodes_DisplayOrder"
            ON override.catalog_nodes ("DisplayOrder");
        CREATE INDEX IF NOT EXISTS "IX_catalog_nodes_NodeType_IsActiveLibrary_IsArchived"
            ON override.catalog_nodes ("NodeType", "IsActiveLibrary", "IsArchived");

        INSERT INTO override."__EFMigrationsHistory" ("MigrationId", "ProductVersion")
        VALUES ('20261224184148_IndependentKnowledgeLibrary', '10.0.15');
    END IF;
END $EF$;

-- 2. Mark existing Master Catalog V11 nodes as legacy (non-destructive)
UPDATE override.catalog_nodes
SET "IsLegacy" = TRUE
WHERE "Id" LIKE 'OVR-%' AND "IsLegacy" = FALSE;

-- 3. Activate ONLY legacy topics that have existing lessons or user learning records
UPDATE override.catalog_nodes t
SET "IsActiveLibrary" = TRUE
WHERE t."NodeType" = 'Topic'
  AND t."IsActiveLibrary" = FALSE
  AND (
      EXISTS (SELECT 1 FROM override.lessons l WHERE l."TopicId" = t."Id")
      OR EXISTS (SELECT 1 FROM override.user_topic_progress p WHERE p."TopicId" = t."Id")
      OR EXISTS (SELECT 1 FROM override.assessment_attempts a WHERE a."TopicId" = t."Id")
      OR EXISTS (SELECT 1 FROM override.bookmarks b WHERE b."TopicId" = t."Id")
      OR EXISTS (SELECT 1 FROM override.personal_notes n WHERE n."TopicId" = t."Id")
      OR EXISTS (SELECT 1 FROM override.revision_schedules r WHERE r."TopicId" = t."Id")
  );

-- 4. Activate parent Collections (Modules) of active Topics
UPDATE override.catalog_nodes m
SET "IsActiveLibrary" = TRUE
WHERE m."NodeType" = 'Module'
  AND m."IsActiveLibrary" = FALSE
  AND EXISTS (
      SELECT 1 FROM override.catalog_nodes t
      WHERE t."NodeType" = 'Topic'
        AND t."ParentId" = m."Id"
        AND t."IsActiveLibrary" = TRUE
  );

-- 5. Activate parent Categories (Tracks) of active Collections or active Topics
UPDATE override.catalog_nodes c
SET "IsActiveLibrary" = TRUE
WHERE c."NodeType" = 'Track'
  AND c."IsActiveLibrary" = FALSE
  AND (
      EXISTS (
          SELECT 1 FROM override.catalog_nodes m
          WHERE m."NodeType" = 'Module'
            AND m."ParentId" = c."Id"
            AND m."IsActiveLibrary" = TRUE
      )
      OR EXISTS (
          SELECT 1 FROM override.catalog_nodes t
          WHERE t."NodeType" = 'Topic'
            AND t."ParentId" = c."Id"
            AND t."IsActiveLibrary" = TRUE
      )
  );

-- 6. Populate CategoryId for existing active Topics and Collections
UPDATE override.catalog_nodes m
SET "CategoryId" = m."ParentId"
WHERE m."NodeType" = 'Module'
  AND m."CategoryId" IS NULL
  AND m."ParentId" IS NOT NULL;

UPDATE override.catalog_nodes t
SET "CategoryId" = p."ParentId"
FROM override.catalog_nodes p
WHERE t."NodeType" = 'Topic'
  AND t."CategoryId" IS NULL
  AND t."ParentId" = p."Id"
  AND p."NodeType" = 'Module'
  AND p."ParentId" IS NOT NULL;

UPDATE override.catalog_nodes t
SET "CategoryId" = t."ParentId"
FROM override.catalog_nodes p
WHERE t."NodeType" = 'Topic'
  AND t."CategoryId" IS NULL
  AND t."ParentId" = p."Id"
  AND p."NodeType" = 'Track';

COMMIT;

-- =============================================================================
-- POST-MIGRATION VERIFICATION QUERIES (read-only)
-- =============================================================================
-- SELECT "NodeType", "IsLegacy", "IsActiveLibrary", "IsArchived", COUNT(*)
-- FROM override.catalog_nodes
-- GROUP BY 1, 2, 3, 4
-- ORDER BY 1, 2, 3, 4;
--
-- SELECT "Id", "Name", "CategoryId", "ParentId", "IsActiveLibrary", "IsLegacy"
-- FROM override.catalog_nodes
-- WHERE "NodeType" = 'Topic' AND "IsActiveLibrary" = TRUE;
--
-- ROLLBACK NOTES (manual, only if needed before new V2.0 topics are created):
--   ALTER TABLE override.catalog_nodes DROP COLUMN IF EXISTS "CategoryId";
--   ALTER TABLE override.catalog_nodes DROP COLUMN IF EXISTS "Description";
--   ALTER TABLE override.catalog_nodes DROP COLUMN IF EXISTS "DisplayOrder";
--   ALTER TABLE override.catalog_nodes DROP COLUMN IF EXISTS "IsActiveLibrary";
--   ALTER TABLE override.catalog_nodes DROP COLUMN IF EXISTS "IsArchived";
--   ALTER TABLE override.catalog_nodes DROP COLUMN IF EXISTS "IsLegacy";
--   ALTER TABLE override.catalog_nodes DROP COLUMN IF EXISTS "TagsJson";
--   DELETE FROM override."__EFMigrationsHistory" WHERE "MigrationId" = '20261224184148_IndependentKnowledgeLibrary';
