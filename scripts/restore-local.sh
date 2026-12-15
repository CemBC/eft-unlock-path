#!/usr/bin/env bash
set -euo pipefail

cd "$(dirname "${BASH_SOURCE[0]}")/.."

backup_file="${BACKUP_FILE:-}"
passphrase_file="${BACKUP_PASSPHRASE_FILE:-}"
if [[ -z "$backup_file" || ! -r "$backup_file" ]]; then
  echo "Set BACKUP_FILE to an encrypted .dump.enc file outside the repository." >&2
  exit 1
fi
if [[ -z "$passphrase_file" || ! -r "$passphrase_file" ]]; then
  echo "Set BACKUP_PASSPHRASE_FILE to the protected passphrase file used for the backup." >&2
  exit 1
fi

docker compose up -d postgres
until docker compose exec -T postgres pg_isready -U "${POSTGRES_USER:-eft_unlock_app}" -d "${POSTGRES_DB:-eft_unlock}" >/dev/null 2>&1; do sleep 1; done

plain_dump="$(mktemp /tmp/eft-unlock-restore.XXXXXX.dump)"
trap 'rm -f "$plain_dump"' EXIT
chmod 600 "$plain_dump"
openssl enc -d -aes-256-cbc -pbkdf2 -iter 600000 \
  -in "$backup_file" -out "$plain_dump" -pass "file:$passphrase_file"

docker compose exec -T postgres pg_restore \
  --clean --if-exists --no-owner --no-privileges \
  --username="${POSTGRES_USER:-eft_unlock_app}" \
  --dbname="${POSTGRES_DB:-eft_unlock}" < "$plain_dump"

docker compose up -d api frontend
echo "Local database restore completed. Run bash scripts/health-local.sh after the API reports healthy."
