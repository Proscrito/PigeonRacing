#!/usr/bin/env bash
# Runs unit and integration tests in containers against the isolated `pigeonracing-test`
# Compose project (in-memory database). Never touches the normal `pigeonracing` data.
set -euo pipefail
cd "$(dirname "$0")/.."

compose=(docker compose -f compose.yaml -f compose.test.yaml)
cleanup() { "${compose[@]}" down --volumes --remove-orphans >/dev/null 2>&1 || true; }
trap cleanup EXIT

"${compose[@]}" build
"${compose[@]}" run --rm tests
