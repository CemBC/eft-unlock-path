#!/usr/bin/env bash
set -euo pipefail

# This exports through Cloud SQL Auth Proxy and writes only outside the repository.
# It never prints or stores the database connection secret in the repository.
project_id="${GCP_PROJECT_ID:-eft-unlock-path}"
instance_connection_name="${INSTANCE_CONNECTION_NAME:-$project_id:europe-west1:eft-unlock-postgres}"
secret_name="${DB_CONNECTION_SECRET_NAME:-eft-unlock-db-connection}"
backup_dir="${BACKUP_DIR:-$HOME/eft-unlock-production-backups}"
passphrase_file="${BACKUP_PASSPHRASE_FILE:-}"

command -v gcloud >/dev/null || { echo "gcloud is required." >&2; exit 1; }
command -v cloud-sql-proxy >/dev/null || { echo "cloud-sql-proxy is required." >&2; exit 1; }
command -v pg_dump >/dev/null || { echo "pg_dump is required." >&2; exit 1; }
command -v openssl >/dev/null || { echo "openssl is required." >&2; exit 1; }
[[ -n "$passphrase_file" && -r "$passphrase_file" ]] || { echo "Set BACKUP_PASSPHRASE_FILE to a protected file outside the repository." >&2; exit 1; }

mkdir -p "$backup_dir"
chmod 700 "$backup_dir"
timestamp="$(date -u +%Y%m%dT%H%M%SZ)"
connection_file="$(mktemp /tmp/eft-unlock-db-connection.XXXXXX)"
plain_dump="$(mktemp "$backup_dir/.eft-unlock-production-$timestamp.XXXXXX.dump")"
encrypted_dump="$backup_dir/eft-unlock-production-$timestamp.dump.enc"
manifest="$backup_dir/eft-unlock-production-$timestamp.sha256"
proxy_log="$(mktemp /tmp/eft-unlock-cloud-sql-proxy.XXXXXX.log)"
cleanup() {
  rm -f "$connection_file" "$plain_dump" "$proxy_log"
  if [[ -n "${proxy_pid:-}" ]]; then kill "$proxy_pid" 2>/dev/null || true; wait "$proxy_pid" 2>/dev/null || true; fi
}
trap cleanup EXIT
chmod 600 "$connection_file" "$plain_dump" "$proxy_log"

gcloud secrets versions access latest --secret="$secret_name" --project="$project_id" > "$connection_file"
connection_value() {
  python3 - "$connection_file" "$1" <<'PY'
import pathlib, sys

values = {}
for part in pathlib.Path(sys.argv[1]).read_text().strip().split(';'):
    if '=' in part:
        key, value = part.split('=', 1)
        values[key.strip().lower()] = value
print(values.get(sys.argv[2].lower(), ''))
PY
}
db_user="$(connection_value username)"
db_password="$(connection_value password)"
db_name="$(connection_value database)"
[[ -n "$db_user" && -n "$db_password" && -n "$db_name" ]] || { echo "Database secret is missing required fields." >&2; exit 1; }

cloud-sql-proxy --gcloud-auth --address 127.0.0.1 --port 6543 \
  --health-check --http-address 127.0.0.1 --http-port 6544 \
  "$instance_connection_name" >"$proxy_log" 2>&1 &
proxy_pid=$!
for _ in $(seq 1 60); do
  if curl --silent --fail http://127.0.0.1:6544/readiness >/dev/null 2>&1; then break; fi
  sleep 1
done
curl --silent --fail http://127.0.0.1:6544/readiness >/dev/null || { echo "Cloud SQL Auth Proxy did not become ready." >&2; exit 1; }

PGPASSWORD="$db_password" pg_dump --host=127.0.0.1 --port=6543 \
  --username="$db_user" --dbname="$db_name" \
  --format=custom --no-owner --no-privileges --verbose > "$plain_dump" 2>>"$proxy_log"

openssl enc -aes-256-cbc -salt -pbkdf2 -iter 600000 \
  -in "$plain_dump" -out "$encrypted_dump" -pass "file:$passphrase_file"
chmod 600 "$encrypted_dump"
(cd "$backup_dir" && shasum -a 256 "$(basename "$encrypted_dump")" > "$(basename "$manifest")")
printf 'Encrypted production backup: %s\nChecksum manifest: %s\n' "$encrypted_dump" "$manifest"
