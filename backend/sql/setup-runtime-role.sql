-- =============================================================================
-- OVERRIDE — Restricted Runtime Database Role Setup Script (Hardened)
-- =============================================================================
-- PURPOSE:
--   Creates a least-privilege PostgreSQL login role for runtime API access,
--   separate from the privileged migration/owner connection.
--
-- IMPORTANT:
--   - DO NOT execute automatically without explicit review and approval.
--   - Replace <STRONG_RANDOM_PASSWORD> with a generated password stored ONLY
--     in .NET User Secrets (dev) or Render environment variables (prod).
--   - Never commit the actual password into Git or SQL scripts.
--   - Apply the approved EF Core migration FIRST so the `override` schema and
--     tables exist before granting table-level permissions.
-- =============================================================================

-- 1. Create restricted runtime role (idempotent check)
DO $$
BEGIN
    IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'override_app_runtime') THEN
        CREATE ROLE override_app_runtime
            LOGIN
            NOSUPERUSER
            NOCREATEDB
            NOCREATEROLE
            NOREPLICATION
            NOINHERIT
            PASSWORD '<STRONG_RANDOM_PASSWORD>';
    END IF;
END
$$;

-- 2. Revoke ALL privileges on the `override` schema and objects from PUBLIC
--    so no unintended role inherits access.
REVOKE ALL ON SCHEMA override FROM PUBLIC;
REVOKE ALL ON ALL TABLES IN SCHEMA override FROM PUBLIC;
REVOKE ALL ON ALL SEQUENCES IN SCHEMA override FROM PUBLIC;
REVOKE ALL ON ALL FUNCTIONS IN SCHEMA override FROM PUBLIC;

ALTER DEFAULT PRIVILEGES IN SCHEMA override REVOKE ALL ON TABLES FROM PUBLIC;
ALTER DEFAULT PRIVILEGES IN SCHEMA override REVOKE ALL ON SEQUENCES FROM PUBLIC;
ALTER DEFAULT PRIVILEGES IN SCHEMA override REVOKE ALL ON FUNCTIONS FROM PUBLIC;

-- 3. Explicitly block Supabase Data API roles (anon, authenticated) from `override`.
DO $$
DECLARE
    api_role text;
BEGIN
    FOREACH api_role IN ARRAY ARRAY['anon', 'authenticated'] LOOP
        IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = api_role) THEN
            EXECUTE format('REVOKE ALL ON SCHEMA override FROM %I', api_role);
            EXECUTE format('REVOKE ALL ON ALL TABLES IN SCHEMA override FROM %I', api_role);
            EXECUTE format('REVOKE ALL ON ALL SEQUENCES IN SCHEMA override FROM %I', api_role);
            EXECUTE format('REVOKE ALL ON ALL FUNCTIONS IN SCHEMA override FROM %I', api_role);
            EXECUTE format('ALTER DEFAULT PRIVILEGES IN SCHEMA override REVOKE ALL ON TABLES FROM %I', api_role);
            EXECUTE format('ALTER DEFAULT PRIVILEGES IN SCHEMA override REVOKE ALL ON SEQUENCES FROM %I', api_role);
            EXECUTE format('ALTER DEFAULT PRIVILEGES IN SCHEMA override REVOKE ALL ON FUNCTIONS FROM %I', api_role);
        END IF;
    END LOOP;
END
$$;

-- 4. Grant ONLY USAGE on the `override` schema (explicitly no CREATE privilege).
REVOKE CREATE ON SCHEMA override FROM override_app_runtime;
GRANT USAGE ON SCHEMA override TO override_app_runtime;

-- 5. Grant ONLY DML permissions required by the API on application tables.
--    Explicitly exclude TRUNCATE, REFERENCES, and TRIGGER.
GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA override TO override_app_runtime;
REVOKE TRUNCATE, REFERENCES, TRIGGER ON ALL TABLES IN SCHEMA override FROM override_app_runtime;
GRANT USAGE, SELECT ON ALL SEQUENCES IN SCHEMA override TO override_app_runtime;

-- 6. Deny runtime role modification of the EF Core migrations history table.
REVOKE INSERT, UPDATE, DELETE, TRUNCATE, REFERENCES, TRIGGER
    ON TABLE override."__EFMigrationsHistory" FROM override_app_runtime;
GRANT SELECT ON TABLE override."__EFMigrationsHistory" TO override_app_runtime;

-- 7. Ensure future tables created by the migration owner automatically grant
--    only DML privileges to the runtime role (never DDL/TRUNCATE).
ALTER DEFAULT PRIVILEGES IN SCHEMA override
    GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO override_app_runtime;
ALTER DEFAULT PRIVILEGES IN SCHEMA override
    GRANT USAGE, SELECT ON SEQUENCES TO override_app_runtime;

-- 8. Block runtime role from creating objects in `public` and from accessing
--    Supabase-managed schemas (auth, storage, realtime, vault, etc.).
REVOKE CREATE ON SCHEMA public FROM override_app_runtime;

DO $$
DECLARE
    managed_schema text;
BEGIN
    FOREACH managed_schema IN ARRAY ARRAY['auth', 'storage', 'realtime', 'vault', 'supabase_functions', 'graphql', 'graphql_public'] LOOP
        IF EXISTS (SELECT 1 FROM pg_namespace WHERE nspname = managed_schema) THEN
            EXECUTE format('REVOKE ALL ON SCHEMA %I FROM override_app_runtime', managed_schema);
            EXECUTE format('REVOKE ALL ON ALL TABLES IN SCHEMA %I FROM override_app_runtime', managed_schema);
            EXECUTE format('REVOKE ALL ON ALL SEQUENCES IN SCHEMA %I FROM override_app_runtime', managed_schema);
            EXECUTE format('REVOKE ALL ON ALL FUNCTIONS IN SCHEMA %I FROM override_app_runtime', managed_schema);
        END IF;
    END LOOP;
END
$$;

-- 9. Lock down database-level CREATE privilege for runtime role (defense in depth).
DO $$
BEGIN
    EXECUTE format('REVOKE CREATE, TEMPORARY ON DATABASE %I FROM override_app_runtime', current_database());
    EXECUTE format('GRANT CONNECT ON DATABASE %I TO override_app_runtime', current_database());
END
$$;

-- 10. Read-only verification queries (run in Checkpoint B after applying):
-- SELECT has_schema_privilege('override_app_runtime', 'override', 'USAGE') AS runtime_usage;   -- expect: true
-- SELECT has_schema_privilege('override_app_runtime', 'override', 'CREATE') AS runtime_create; -- expect: false
-- SELECT has_table_privilege('override_app_runtime', 'override."__EFMigrationsHistory"', 'INSERT') AS runtime_migrate; -- expect: false
-- SELECT has_schema_privilege('anon', 'override', 'USAGE') AS anon_usage;                      -- expect: false
-- SELECT has_schema_privilege('authenticated', 'override', 'USAGE') AS auth_usage;             -- expect: false
-- SELECT has_schema_privilege('override_app_runtime', 'auth', 'USAGE') AS runtime_auth_usage;  -- expect: false
-- SELECT has_schema_privilege('override_app_runtime', 'storage', 'USAGE') AS runtime_storage;  -- expect: false

-- 11. Connection string format for .NET User Secrets / Render env var:
--     Key: ConnectionStrings:RuntimeConnection (or ConnectionStrings__RuntimeConnection)
--     Host=<supabase-pooler-host>;Port=5432;Database=postgres;
--     Username=override_app_runtime.<project-ref>;
--     Password=<STRONG_RANDOM_PASSWORD>;
--     SSL Mode=VerifyFull;Root Certificate=<path-to-supabase-root-ca>;
--     Maximum Pool Size=5
