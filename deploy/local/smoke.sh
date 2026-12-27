#!/bin/sh
set -eu
cd "$(dirname "$0")/../.."

# Isolate the test from the developer's project, credentials, ports and volume.
project="gym-one-check-$(openssl rand -hex 8)"
scratch=$(mktemp -d)
export GYM_SECRETS_DIR="$scratch/secrets"
export API_PORT=0 IDENTITY_PORT=0 WORKER_PORT=0 GYM_TIME_ZONE=Europe/London

compose() {
    docker compose --project-name "$project" --file compose.yaml --env-file .env.example "$@"
}

cleanup() {
    compose down --volumes --rmi local
    rm -rf "$scratch"
}
trap cleanup EXIT
trap 'exit 1' HUP INT TERM

sql() {
    compose exec -T postgres psql -X -qAt -v ON_ERROR_STOP=1 -U postgres -d gym_one_fitness "$@"
}

check_hosts() {
    for service in api identity worker; do
        address=$(compose port "$service" 8080)
        case "$address" in
            127.0.0.1:*) ;;
            *) echo "Unexpected binding for $service" >&2; exit 1 ;;
        esac
        for probe in live ready; do
            body=$(curl --fail --silent --show-error --max-time 5 "http://$address/health/$probe")
            [ "$body" = Healthy ] || { echo "$service failed $probe" >&2; exit 1; }
        done
        echo "$service is live and ready."
    done
}

./deploy/local/init-secrets.sh
compose config --quiet
compose up --build --wait --wait-timeout 180
check_hosts

sql <<'SQL'
DO $$
DECLARE
    runtime text;
BEGIN
    FOREACH runtime IN ARRAY ARRAY['gym_api', 'gym_identity', 'gym_worker'] LOOP
        IF has_database_privilege(runtime, 'gym_one_identity', 'CONNECT') <> (runtime = 'gym_identity')
           OR has_database_privilege(runtime, 'gym_one_fitness', 'CONNECT') <> (runtime <> 'gym_identity')
           OR EXISTS (SELECT FROM pg_roles WHERE rolname = runtime AND (rolsuper OR rolcreatedb OR rolcreaterole))
        THEN
            RAISE EXCEPTION 'Unexpected privileges for %', runtime;
        END IF;
    END LOOP;
END
$$;
CREATE TABLE public.compose_fixture (id integer PRIMARY KEY);
INSERT INTO public.compose_fixture VALUES (42);
SQL
echo "Runtime role checks passed. Wrote a fictional marker."

# Recreate all containers so retention depends on the named volume.
compose down
./deploy/local/init-secrets.sh
compose up --no-build --wait --wait-timeout 180
check_hosts
[ "$(sql -c 'SELECT id FROM public.compose_fixture')" = 42 ] || {
    echo "The marker did not survive recreation." >&2
    exit 1
}
echo "The marker survived recreation."

cleanup
trap - EXIT
volumes=$(docker volume ls --quiet --filter "label=com.docker.compose.project=$project")
[ -z "$volumes" ] || { echo "The fixture volume still exists." >&2; exit 1; }
echo "Disposable Compose environment removed."
