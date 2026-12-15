#!/usr/bin/env bash
set -euo pipefail

cd "$(dirname "${BASH_SOURCE[0]}")/.."

if [[ ! -f .env ]]; then
  echo "No .env found. Copy .env.example to .env and review the local-only values." >&2
  exit 1
fi

docker compose up -d --build
echo "Local EFT Unlock Path is starting at http://localhost:3000"
echo "Restore a production/local dump with: BACKUP_FILE=/outside/repo/file.dump.enc BACKUP_PASSPHRASE_FILE=/outside/repo/passphrase bash scripts/restore-local.sh"
