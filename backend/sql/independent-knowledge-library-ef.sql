START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM override."__EFMigrationsHistory" WHERE "MigrationId" = '20261224184148_IndependentKnowledgeLibrary') THEN
    ALTER TABLE override.catalog_nodes ADD "CategoryId" character varying(32);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM override."__EFMigrationsHistory" WHERE "MigrationId" = '20261224184148_IndependentKnowledgeLibrary') THEN
    ALTER TABLE override.catalog_nodes ADD "Description" text;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM override."__EFMigrationsHistory" WHERE "MigrationId" = '20261224184148_IndependentKnowledgeLibrary') THEN
    ALTER TABLE override.catalog_nodes ADD "DisplayOrder" integer NOT NULL DEFAULT 0;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM override."__EFMigrationsHistory" WHERE "MigrationId" = '20261224184148_IndependentKnowledgeLibrary') THEN
    ALTER TABLE override.catalog_nodes ADD "IsActiveLibrary" boolean NOT NULL DEFAULT FALSE;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM override."__EFMigrationsHistory" WHERE "MigrationId" = '20261224184148_IndependentKnowledgeLibrary') THEN
    ALTER TABLE override.catalog_nodes ADD "IsArchived" boolean NOT NULL DEFAULT FALSE;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM override."__EFMigrationsHistory" WHERE "MigrationId" = '20261224184148_IndependentKnowledgeLibrary') THEN
    ALTER TABLE override.catalog_nodes ADD "IsLegacy" boolean NOT NULL DEFAULT FALSE;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM override."__EFMigrationsHistory" WHERE "MigrationId" = '20261224184148_IndependentKnowledgeLibrary') THEN
    ALTER TABLE override.catalog_nodes ADD "TagsJson" jsonb;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM override."__EFMigrationsHistory" WHERE "MigrationId" = '20261224184148_IndependentKnowledgeLibrary') THEN
    CREATE INDEX "IX_catalog_nodes_CategoryId" ON override.catalog_nodes ("CategoryId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM override."__EFMigrationsHistory" WHERE "MigrationId" = '20261224184148_IndependentKnowledgeLibrary') THEN
    CREATE INDEX "IX_catalog_nodes_DisplayOrder" ON override.catalog_nodes ("DisplayOrder");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM override."__EFMigrationsHistory" WHERE "MigrationId" = '20261224184148_IndependentKnowledgeLibrary') THEN
    CREATE INDEX "IX_catalog_nodes_NodeType_IsActiveLibrary_IsArchived" ON override.catalog_nodes ("NodeType", "IsActiveLibrary", "IsArchived");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM override."__EFMigrationsHistory" WHERE "MigrationId" = '20261224184148_IndependentKnowledgeLibrary') THEN
    INSERT INTO override."__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261224184148_IndependentKnowledgeLibrary', '10.0.15');
    END IF;
END $EF$;
COMMIT;

