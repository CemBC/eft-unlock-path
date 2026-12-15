#!/usr/bin/env bash
set -euo pipefail

cd "$(dirname "${BASH_SOURCE[0]}")/.."
echo "This removes the local Compose containers and named PostgreSQL volume only: eft_unlock_pgdata"
read -r -p "Type RESET to continue: " confirmation
[[ "$confirmation" == "RESET" ]] || { echo "Reset cancelled."; exit 1; }
docker compose down -v --remove-orphans
