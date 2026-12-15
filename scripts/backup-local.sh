#!/usr/bin/env bash
set -euo pipefail

cd "$(dirname "${BASH_SOURCE[0]}")/.."

backup_dir="${BACKUP_DIR:-$HOME/eft-unlock-local-backups}"
passphrase_file="${BACKUP_PASSPHRASE_FILE:-}"
if [[ -z "$passphrase_file" || ! -r "$passphrase_file" ]]; then
  echo "Set BACKUP_PASSPHRASE_FILE to a protected passphrase file outside the repository." >&2
  exit 1
fi
mkdir -p "$backup_dir"
chmod 700 "$backup_dir"
timestamp="$(date -u +%Y%m%dT%H%M%SZ)"
plain_dump="$(mktemp "$backup_dir/.eft-unlock-$timestamp.XXXXXX.dump")"
encrypted_dump="$backup_dir/eft-unlock-local-$timestamp.dump.enc"
manifest="$backup_dir/eft-unlock-local-$timestamp.sha256"
trap 'rm -f "$plain_dump"' EXIT
chmod 600 "$plain_dump"

docker compose exec -T postgres pg_dump \
  --format=custom --no-owner --no-privileges \
  --username="${POSTGRES_USER:-eft_unlock_app}" \
  --dbname="${POSTGRES_DB:-eft_unlock}" > "$plain_dump"

openssl enc -aes-256-cbc -salt -pbkdf2 -iter 600000 \
  -in "$plain_dump" -out "$encrypted_dump" -pass "file:$passphrase_file"
chmod 600 "$encrypted_dump"
(cd "$backup_dir" && shasum -a 256 "$(basename "$encrypted_dump")" > "$(basename "$manifest")")
printf 'Encrypted local backup: %s\nChecksum manifest: %s\n' "$encrypted_dump" "$manifest"
