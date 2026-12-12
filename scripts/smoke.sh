#!/usr/bin/env bash
# Starts the stack, checks the demo ranking and verifies it survives `down`/`up`.
# Non-destructive: never removes volumes; leaves the stack running.
# Env: API_PORT (host port, default 18765), API_URL (default http://localhost:$API_PORT),
# COMPOSE_PROJECT_NAME (optional isolation), SMOKE_TIMEOUT_SECONDS (default 120).
set -euo pipefail
cd "$(dirname "$0")/.."

api_url="${API_URL:-http://localhost:${API_PORT:-18765}}"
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
simulator_sees_api() { docker compose logs --no-color simulator | grep "API ready" >/dev/null; }
simulator_completed_replay() { docker compose logs --no-color simulator | grep "replay complete" >/dev/null; }
demo_results() {
  curl -fsS --connect-timeout 5 --max-time 10 "$api_url/races/PR-DEMO-RACE-01/results" |
    tr -d '[:space:]'
}
db_identifier() {
  docker compose exec -T db sh -c \
    'psql -U "$POSTGRES_USER" -d "$POSTGRES_DB" -tAc "select system_identifier from pg_control_system()"'
}

check_stack() {
  wait_for "API readiness at $api_url/health/ready" api_ready
  for service in db api simulator; do
    docker compose ps --status running --services | grep -x "$service" >/dev/null || fail "$service is not running"
  done
  echo "ok: db, api and simulator running"
  wait_for "simulator reached the API" simulator_sees_api
}

docker compose up -d --build
check_stack
wait_for "simulator completed demo replay" simulator_completed_replay
before_results="$(demo_results)" || fail "cannot read demo results"
# The demo's fixed distances and 20-minute flight independently give 1500 and 1200 m/min.
expected='^\[\{"ring":"PR-DEMO-RING-A","speed_m_per_min":1500(\.0+)?\},\{"ring":"PR-DEMO-RING-B-OLD","speed_m_per_min":1200(\.0+)?\}\]$'
[[ "$before_results" =~ $expected ]] || fail "unexpected demo results: $before_results"
echo "ok: expected demo ranking: $before_results"
api_logs="$(docker compose logs --no-color api)" || fail "cannot read API logs"
if grep -i "libgssapi" <<<"$api_logs" >/dev/null; then
  fail "API logs contain a libgssapi error"
fi
echo "ok: no libgssapi error in API logs"
root_status="$(curl -sS -o /dev/null -w '%{http_code}' --connect-timeout 5 --max-time 10 "$api_url/")" || fail "GET / failed"
[[ "$root_status" == "200" ]] || fail "GET / returned $root_status, expected 200"
before="$(db_identifier)" || fail "cannot read database identifier"
[[ -n "$before" ]] || fail "empty database identifier"

docker compose down
# Do not restart the simulator until persisted results have been read: replay could
# otherwise repopulate an empty database and make a broken volume appear healthy.
docker compose up -d api
wait_for "API readiness after restart at $api_url/health/ready" api_ready
after="$(db_identifier)" || fail "cannot read database identifier after restart"
[[ "$before" == "$after" ]] || fail "database was re-initialized ($before -> $after)"
after_results="$(demo_results)" || fail "cannot read demo results after restart"
[[ "$before_results" == "$after_results" ]] || fail "demo results changed after restart: $before_results -> $after_results"
echo "ok: identical demo results before simulator restart: $after_results"
docker compose up -d --no-deps simulator
check_stack
wait_for "simulator completed replay after restart" simulator_completed_replay
replayed_results="$(demo_results)" || fail "cannot read demo results after replay"
[[ "$before_results" == "$replayed_results" ]] || fail "demo results changed after replay: $before_results -> $replayed_results"
echo "ok: identical demo results after simulator replay: $replayed_results"
echo "ok: database volume persisted across down/up (system identifier $after)"
echo "SMOKE PASSED"
