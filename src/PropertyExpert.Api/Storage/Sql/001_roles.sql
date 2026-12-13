DO $$
BEGIN
    IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'propertyexpert_runtime') THEN
        CREATE ROLE propertyexpert_runtime LOGIN PASSWORD 'local-runtime';
    END IF;
END $$;

CREATE SCHEMA assessment;
GRANT USAGE ON SCHEMA assessment TO propertyexpert_runtime;
ALTER DEFAULT PRIVILEGES IN SCHEMA assessment
    GRANT SELECT, INSERT, UPDATE ON TABLES TO propertyexpert_runtime;
CREATE SCHEMA messaging AUTHORIZATION propertyexpert_runtime;