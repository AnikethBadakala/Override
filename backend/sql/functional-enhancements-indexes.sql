-- =============================================================================
-- OVERRIDE — Functional Enhancements: PostgreSQL Search Indexes & Runtime Grants
-- =============================================================================
-- PURPOSE:
--   Supplemental SQL to run AFTER applying the approved EF Core migration
--   `SearchBookmarksDeletionAnalytics` (see backend/sql/functional-enhancements-ef.sql).
--
-- IMPORTANT:
--   - DO NOT run automatically in production without review and approval.
--   - Take a database backup / snapshot before applying schema changes.
--   - All table objects and grants are strictly scoped to the `override` schema.
--   - After deploying the updated API, run POST /api/admin/search/reindex once as
--     an Admin to populate `override.lesson_search_entries` for any previously
--     published lessons.
-- =============================================================================

-- 1. Enable PostgreSQL trigram extension for fast partial & technical-term matching
--    (e.g., C#, .NET, OAuth 2.0, HTTP/2, IAsyncEnumerable).
--    NOTE: On Supabase, pg_trgm is available by default in the extensions schema.
CREATE EXTENSION IF NOT EXISTS pg_trgm;

-- 2. Full-text search GIN index using the 'simple' dictionary so technical terms
--    and identifiers are preserved verbatim without aggressive English stemming.
CREATE INDEX IF NOT EXISTS ix_lesson_search_entries_fts_simple
ON override.lesson_search_entries
USING GIN (
    to_tsvector(
        'simple',
        coalesce("TopicTitle", '') || ' ' ||
        coalesce("SectionTitle", '') || ' ' ||
        coalesce("TagsText", '') || ' ' ||
        coalesce("TopicDescription", '') || ' ' ||
        coalesce("ObjectivesText", '') || ' ' ||
        coalesce("BodyText", '')
    )
);

-- 3. Trigram GIN indexes accelerating case-insensitive partial ILIKE queries
CREATE INDEX IF NOT EXISTS ix_lesson_search_entries_topic_title_trgm
ON override.lesson_search_entries USING GIN ("TopicTitle" gin_trgm_ops);

CREATE INDEX IF NOT EXISTS ix_lesson_search_entries_section_title_trgm
ON override.lesson_search_entries USING GIN ("SectionTitle" gin_trgm_ops);

CREATE INDEX IF NOT EXISTS ix_lesson_search_entries_tags_trgm
ON override.lesson_search_entries USING GIN ("TagsText" gin_trgm_ops);

CREATE INDEX IF NOT EXISTS ix_lesson_search_entries_body_trgm
ON override.lesson_search_entries USING GIN ("BodyText" gin_trgm_ops);

-- 4. Least-privilege DML grants for restricted runtime role (`override_app_runtime`)
--    Only grants SELECT, INSERT, UPDATE, DELETE on the new `override` tables.
--    Never grants CREATE, TRUNCATE, REFERENCES, or TRIGGER.
DO $$
BEGIN
    IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'override_app_runtime') THEN
        GRANT SELECT, INSERT, UPDATE, DELETE ON TABLE
            override.lesson_search_entries,
            override.admin_audit_logs,
            override.learning_engagement_daily,
            override.learning_heartbeat_states
        TO override_app_runtime;
    END IF;
END
$$;

-- 5. Rollback notes (manual, review before running):
--    DROP INDEX IF EXISTS override.ix_lesson_search_entries_body_trgm;
--    DROP INDEX IF EXISTS override.ix_lesson_search_entries_tags_trgm;
--    DROP INDEX IF EXISTS override.ix_lesson_search_entries_section_title_trgm;
--    DROP INDEX IF EXISTS override.ix_lesson_search_entries_topic_title_trgm;
--    DROP INDEX IF EXISTS override.ix_lesson_search_entries_fts_simple;
--    To roll back the EF migration tables:
--      DROP TABLE IF EXISTS override.learning_heartbeat_states;
--      DROP TABLE IF EXISTS override.learning_engagement_daily;
--      DROP TABLE IF EXISTS override.admin_audit_logs;
--      DROP TABLE IF EXISTS override.lesson_search_entries;
--      (Restore previous unique index on override.bookmarks(UserId, TopicId) ONLY
--       after removing non-topic bookmark rows if downgrading.)
