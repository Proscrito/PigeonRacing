#!/usr/bin/env bash
# Runs unit and integration tests in containers against the isolated `pigeonracing-test`
# Compose project (in-memory database). Never touches the normal `pigeonracing` data.
set -euo pipefail
cd "$(dirname "$0")/.."

# -p pins the project so an inherited COMPOSE_PROJECT_NAME cannot target the normal stack;
# --profile test makes `build` include the profiled tests image so it never runs stale code.
compose=(docker compose -p pigeonracing-test -f compose.yaml -f compose.test.yaml --profile test)
cleanup() { "${compose[@]}" down --volumes --remove-orphans >/dev/null 2>&1 || true; }
trap cleanup EXIT

"${compose[@]}" build
"${compose[@]}" run --rm tests
