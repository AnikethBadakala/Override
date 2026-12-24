START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM override."__EFMigrationsHistory" WHERE "MigrationId" = '20261224144214_WidenCatalogNodeSubtopicName') THEN
    ALTER TABLE override.catalog_nodes ALTER COLUMN "SubtopicName" TYPE character varying(500);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM override."__EFMigrationsHistory" WHERE "MigrationId" = '20261224144214_WidenCatalogNodeSubtopicName') THEN
    INSERT INTO override."__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261224144214_WidenCatalogNodeSubtopicName', '10.0.15');
    END IF;
END $EF$;
COMMIT;

