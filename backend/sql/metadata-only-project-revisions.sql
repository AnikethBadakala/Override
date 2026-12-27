START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM override."__EFMigrationsHistory" WHERE "MigrationId" = '20261227125529_MetadataOnlyProjectRevisions') THEN
    ALTER TABLE override.project_revisions ADD "PayloadPurged" boolean NOT NULL DEFAULT FALSE;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM override."__EFMigrationsHistory" WHERE "MigrationId" = '20261227125529_MetadataOnlyProjectRevisions') THEN
    ALTER TABLE override.project_revisions ADD "PayloadPurgedAtUtc" timestamp with time zone;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM override."__EFMigrationsHistory" WHERE "MigrationId" = '20261227125529_MetadataOnlyProjectRevisions') THEN
    INSERT INTO override."__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261227125529_MetadataOnlyProjectRevisions', '10.0.15');
    END IF;
END $EF$;
COMMIT;

