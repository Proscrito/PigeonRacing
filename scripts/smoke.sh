#!/usr/bin/env bash
# Starts the default stack, checks all services, and verifies the database volume survives
# `down`/`up`. Non-destructive: never removes volumes; leaves the stack running.
# Env: API_PORT (host port, default 8080), API_URL (default http://localhost:$API_PORT),
# SMOKE_TIMEOUT_SECONDS (default 120).
set -euo pipefail
cd "$(dirname "$0")/.."

api_url="${API_URL:-http://localhost:${API_PORT:-8080}}"
timeout_seconds="${SMOKE_TIMEOUT_SECONDS:-120}"

fail() {
  echo "SMOKE FAILED: $*" >&2
  docker compose ps -a >&2 || true
  docker compose logs --no-color --tail 50 >&2 || true
  exit 1
}

# Polls a command until it succeeds or the timeout expires.
wait_for() {
  local description="$1"; shift
  local deadline=$((SECONDS + timeout_seconds))
  until "$@" >/dev/null 2>&1; do
    (( SECONDS < deadline )) || fail "$description not reached within ${timeout_seconds}s"
    sleep 1
  done
  echo "ok: $description"
}

api_ready() { curl -fsS --connect-timeout 5 --max-time 10 "$api_url/health/ready"; }
simulator_sees_api() { docker compose logs --no-color simulator | grep -q "API ready"; }
db_identifier() {
  docker compose exec -T db sh -c \
    'psql -U "$POSTGRES_USER" -d "$POSTGRES_DB" -tAc "select system_identifier from pg_control_system()"'
}

check_stack() {
  wait_for "API readiness at $api_url/health/ready" api_ready
  for service in db api simulator; do
    docker compose ps --status running --services | grep -qx "$service" || fail "$service is not running"
  done
  echo "ok: db, api and simulator running"
  wait_for "simulator reached the API" simulator_sees_api
}

docker compose up -d --build
check_stack
before="$(db_identifier)" || fail "cannot read database identifier"
[[ -n "$before" ]] || fail "empty database identifier"

docker compose down
docker compose up -d
check_stack
after="$(db_identifier)" || fail "cannot read database identifier after restart"
[[ "$before" == "$after" ]] || fail "database was re-initialized ($before -> $after)"
echo "ok: database volume persisted across down/up (system identifier $after)"
echo "SMOKE PASSED"
