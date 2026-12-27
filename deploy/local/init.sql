-- Runs once on an empty local volume as the image's bootstrap administrator.
CREATE DATABASE gym_one_fitness;
CREATE DATABASE gym_one_identity;

REVOKE ALL ON DATABASE gym_one_fitness, gym_one_identity, postgres, template1 FROM PUBLIC;

DO $$
DECLARE
    service text;
    secret text;
BEGIN
    FOREACH service IN ARRAY ARRAY['api', 'identity', 'worker'] LOOP
        secret := split_part(trim(pg_read_file('/run/secrets/' || service || '.pgpass'), E'\n'), ':', 5);
        IF secret !~ '^[0-9a-f]{64}$' THEN
            RAISE EXCEPTION 'Invalid local password file for %', service;
        END IF;
        EXECUTE format('CREATE ROLE %I LOGIN PASSWORD %L', 'gym_' || service, secret);
    END LOOP;
END
$$;

GRANT CONNECT ON DATABASE gym_one_fitness TO gym_api, gym_worker;
GRANT CONNECT ON DATABASE gym_one_identity TO gym_identity;
-- Apply outbox-grants.sql separately after the business database migration.
-- Do not give runtime roles default access to future tables.
