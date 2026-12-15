#!/usr/bin/env bash
set -euo pipefail

cd "$(dirname "${BASH_SOURCE[0]}")/.."
base_url="http://127.0.0.1:${FRONTEND_HOST_PORT:-3000}"

curl --fail --silent --show-error "$base_url/health/live" >/dev/null
for mode in regular pvp-season pve; do
  response="$(curl --silent --show-error --write-out $'\n%{http_code}' "$base_url/health/ready?gameMode=$mode")"
  status="${response##*$'\n'}"
  body="${response%$'\n'*}"
  if [[ "$status" != "200" ]]; then
    echo "$mode readiness is not healthy (HTTP $status): $body" >&2
    exit 1
  fi
  echo "$mode: $body"
done
echo "Frontend and API health checks passed at $base_url"
