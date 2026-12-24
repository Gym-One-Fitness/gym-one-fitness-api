#!/bin/sh
set -eu
cd "$(dirname "$0")/../.."
umask 077

directory=${GYM_SECRETS_DIR:-.local/secrets}
if [ -L "$directory" ]; then
    echo "Use a private directory for local secrets." >&2
    exit 1
fi
mkdir -p "$directory"
if [ -n "$(find "$directory" -prune ! -perm 700 -print)" ]; then
    echo "The local secrets directory must have permissions 0700." >&2
    exit 1
fi

# Keep existing credentials paired with their persistent PostgreSQL volume.
if [ -s "$directory/postgres" ] && [ -s "$directory/api.pgpass" ] &&
   [ -s "$directory/identity.pgpass" ] && [ -s "$directory/worker.pgpass" ]; then
    if [ ! -s "$directory/identity-web-client-secret" ]; then
        set -C
        openssl rand -hex 32 > "$directory/identity-web-client-secret"
        chmod 444 "$directory/identity-web-client-secret"
        echo "Created the missing local identity web client secret. Kept all four existing files."
        exit 0
    fi
    chmod 444 "$directory/identity-web-client-secret"
    echo "Local secrets already exist. Kept all five files."
    exit 0
fi
for name in postgres api.pgpass identity.pgpass worker.pgpass identity-web-client-secret; do
    if [ -e "$directory/$name" ]; then
        echo "Incomplete local secrets. Restore the original set or follow the disposable reset instructions." >&2
        exit 1
    fi
done

set -C
openssl rand -hex 32 > "$directory/postgres"
write_passfile() {
    password=$(openssl rand -hex 32)
    printf 'postgres:5432:%s:gym_%s:%s\n' "$2" "$1" "$password" > "$directory/$1.pgpass"
}
write_passfile api gym_one_fitness
write_passfile identity gym_one_identity
write_passfile worker gym_one_fitness
openssl rand -hex 32 > "$directory/identity-web-client-secret"

# Compose bind-mounts individual files for different non-root container users.
# The parent directory restricts host access to its owner.
chmod 444 "$directory/postgres" "$directory/api.pgpass" "$directory/identity.pgpass" \
    "$directory/worker.pgpass" "$directory/identity-web-client-secret"
echo "Created five local secrets."
