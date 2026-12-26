START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM override."__EFMigrationsHistory" WHERE "MigrationId" = '20261226130515_SimplifyReferencesAndMetadataOnlyLessons') THEN
    ALTER TABLE override.reference_documents DROP CONSTRAINT "FK_reference_documents_reference_categories_CategoryId";
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM override."__EFMigrationsHistory" WHERE "MigrationId" = '20261226130515_SimplifyReferencesAndMetadataOnlyLessons') THEN
    ALTER TABLE override.reference_documents ALTER COLUMN "Status" SET DEFAULT 'Published';
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM override."__EFMigrationsHistory" WHERE "MigrationId" = '20261226130515_SimplifyReferencesAndMetadataOnlyLessons') THEN
    ALTER TABLE override.reference_documents ALTER COLUMN "CategoryId" DROP NOT NULL;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM override."__EFMigrationsHistory" WHERE "MigrationId" = '20261226130515_SimplifyReferencesAndMetadataOnlyLessons') THEN
    ALTER TABLE override.reference_documents ADD "ExternalUrl" character varying(2048);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM override."__EFMigrationsHistory" WHERE "MigrationId" = '20261226130515_SimplifyReferencesAndMetadataOnlyLessons') THEN
    ALTER TABLE override.reference_documents ADD "ReferenceType" character varying(32) NOT NULL DEFAULT 'markdown';
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM override."__EFMigrationsHistory" WHERE "MigrationId" = '20261226130515_SimplifyReferencesAndMetadataOnlyLessons') THEN
    ALTER TABLE override.lessons ADD "PayloadPurged" boolean NOT NULL DEFAULT FALSE;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM override."__EFMigrationsHistory" WHERE "MigrationId" = '20261226130515_SimplifyReferencesAndMetadataOnlyLessons') THEN
    ALTER TABLE override.lessons ADD "PayloadPurgedAtUtc" timestamp with time zone;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM override."__EFMigrationsHistory" WHERE "MigrationId" = '20261226130515_SimplifyReferencesAndMetadataOnlyLessons') THEN
    CREATE INDEX "IX_reference_documents_ReferenceType" ON override.reference_documents ("ReferenceType");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM override."__EFMigrationsHistory" WHERE "MigrationId" = '20261226130515_SimplifyReferencesAndMetadataOnlyLessons') THEN
    ALTER TABLE override.reference_documents ADD CONSTRAINT "FK_reference_documents_reference_categories_CategoryId" FOREIGN KEY ("CategoryId") REFERENCES override.reference_categories ("Id") ON DELETE SET NULL;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM override."__EFMigrationsHistory" WHERE "MigrationId" = '20261226130515_SimplifyReferencesAndMetadataOnlyLessons') THEN
    INSERT INTO override."__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261226130515_SimplifyReferencesAndMetadataOnlyLessons', '10.0.15');
    END IF;
END $EF$;
COMMIT;

