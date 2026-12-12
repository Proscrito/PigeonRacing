# Pigeon Racing

PigeonRacing is a reproducible pigeon-racing results API, with a pure
calculation core and an independent HTTP simulator. Accepted facts may arrive
out of order or more than once; the API stores them append-only and reconstructs
race results from the consistent fact set.

G3 is met. G4 and the final `v1.0.0` release still require explicit human
approval.

## Prerequisites

Choose one of these supported reviewer environments:

- **Docker Compose (recommended):** Docker Desktop or Docker Engine with the
  Compose v2 plugin and Linux containers.
- **Native .NET:** the pinned .NET SDK `10.0.405` from `global.json`.
  PostgreSQL is required for integration tests; the Docker Compose test command
  supplies it automatically.
- **Fixture replay example:** Python 3 standard library only on Linux/macOS.
  Windows PowerShell uses `ConvertFrom-Json` and `Invoke-RestMethod` and requires
  no Python installation.

Git Bash or another Bash environment is needed for `scripts/test.sh` and
`scripts/smoke.sh`.

## Quick start: Docker Compose

From the repository root:

```bash
docker compose up --build
```

The stack publishes the API on `http://localhost:18765` by default. To use a
different host port:

```bash
API_PORT=8081 docker compose up --build
```

Then check health:

```bash
curl http://localhost:18765/health/live
curl http://localhost:18765/health/ready
```

Use the port selected by `API_PORT` in both URLs.

Opening `http://localhost:18765/` shows a plain index of the endpoints.

### Troubleshooting

- Host URL: use `http://localhost:${API_PORT:-18765}` from your machine.
- `http://api:18765` in the `api` and `simulator` logs is the container-internal
  Compose address (`Host=db` is likewise the database service). It is expected and
  is not reachable from the host; do not use it in a browser.
- If `http://localhost:18765` is refused, check whether `API_PORT` is set as an
  environment variable (including a persistent Windows user or machine variable);
  Compose then publishes that port instead. Check Docker Desktop for the port.
- One `API readiness attempt 1 failed (Connection refused (api:18765))` line in the
  simulator log during startup is normal; it retries until the API is ready.

Stop the stack without deleting its database volume:

```bash
docker compose down
```

Delete the local database data only when intentionally resetting the reviewer
environment:

```bash
docker compose down -v
```

## Run natively

Start an external PostgreSQL instance and set `ConnectionStrings:PigeonRacing`
to a reachable database. For example, in PowerShell:

```powershell
$env:ConnectionStrings__PigeonRacing = 'Host=127.0.0.1;Port=5432;Database=pigeonracing;Username=pigeonracing;Password=pigeonracing-local;GSS Encryption Mode=Disable'
```

In Bash:

```bash
export ConnectionStrings__PigeonRacing='Host=127.0.0.1;Port=5432;Database=pigeonracing;Username=pigeonracing;Password=pigeonracing-local;GSS Encryption Mode=Disable'
```

Then restore and run the API:

```bash
dotnet restore --locked-mode
dotnet build -c Release --no-restore
dotnet run --project src/PigeonRacing.Api -- --urls http://localhost:18765
```

In another terminal:

```bash
dotnet run --project src/PigeonRacing.Simulator
```

Set `API_BASE_URL` to use another API origin.

## Demo

The simulator replay uses the fixed `PR-DEMO-` namespace for race, ring, timer
and loft identifiers. It sends one event per HTTP `POST /events`, including
duplicates and out-of-order facts, and retries unchanged payloads for temporary
failures.

After the stack is ready and the simulator has replayed, inspect:

```bash
curl http://localhost:18765/races/PR-DEMO-RACE-01/results
```

The demo is described in
[src/PigeonRacing.Simulator/README.md](src/PigeonRacing.Simulator/README.md).
It includes retry behavior and replay details.

## API examples

`POST /events` accepts an event object and returns `200` for an accepted fact or
an equivalent retry, `409` for a conflicting retry, and `400` for invalid input.

```bash
python3 -c 'import json; [print(json.dumps(event, separators=(",", ":"))) for event in json.load(open("tests/scenarios/reverse-calibration/events.json", encoding="utf-8"))]' |
  while IFS= read -r event; do
    curl -fsS -X POST http://localhost:18765/events \
      -H 'Content-Type: application/json' \
      --data-binary "$event"
  done
```

On Windows PowerShell 5.1 or newer, run the equivalent example without Python:

```powershell
Get-Content tests/scenarios/reverse-calibration/events.json -Raw |
  ConvertFrom-Json |
  ForEach-Object {
    Invoke-RestMethod -Uri http://localhost:18765/events `
      -Method Post `
      -ContentType 'application/json' `
      -Body ($_ | ConvertTo-Json -Compress -Depth 20)
  }
```

The scenarios file is an array for storage; send its elements as separate
`POST /events` requests. Query one race:

```bash
curl http://localhost:18765/races/reverse-calibration/results
```

Unknown races return `404`. An existing race with no eligible result returns
`200` with an empty JSON array. Successful result reads use this shape:

```json
[{"ring":"RING-A","speed_m_per_min":1500.00}]
```

## Test commands

Run the locked Release build and unit tests natively:

```bash
dotnet restore --locked-mode
dotnet build -c Release --no-restore
dotnet test --project tests/PigeonRacing.UnitTests/PigeonRacing.UnitTests.csproj -c Release --no-build
```

Run the complete isolated Docker test project:

```bash
bash scripts/test.sh
```

The script uses a separate Compose project and an ephemeral PostgreSQL data
directory. It does not use or reset the normal `pigeonracing` database volume.

Run the persistence smoke:

```bash
API_PORT=8081 bash scripts/smoke.sh
```

The script starts the default stack, waits for readiness and the simulator,
records the PostgreSQL system identifier, restarts with `down` and
`up`, and verifies that the named volume preserved the database.
`scripts/smoke.sh` never runs `down -v`.

Golden and permutation fixtures are independent oracles in
[tests/scenarios](tests/scenarios). Do not change their expected JSON to make an
implementation pass.

## Architecture

```text
Timer simulator  -- HTTP/JSON -->  ASP.NET Core API  -->  PostgreSQL
                                          |
                                          +--> pure PigeonRacing.Core
                                                   (clock, identity, results)
```

- **PigeonRacing.Core** is pure C# and the BCL-only domain implementation.
  It does not reference HTTP, SQL, dependency injection or the system clock.
- **PigeonRacing.Api** owns HTTP contracts, validation, PostgreSQL persistence,
  schema startup and hosting. It does not calculate race results.
- **PigeonRacing.Simulator** is independent, uses HTTP only, and never references
  Api or Core or seeds PostgreSQL directly.
- **PostgreSQL** stores append-only accepted facts. It does not store calculated
  rankings.

The write path validates and normalizes an event, uses an explicit transaction,
and deduplicates with the database uniqueness constraint. Equivalent retries
return `200`; semantically conflicting retries return `409`.

The read path loads the race facts and the relevant timer/identity facts in one
`REPEATABLE READ` snapshot, releases the transaction, and asks Core to
calculate results in memory. Results are not persisted or cached.

See the [documentation index](doc/README.md),
[implementation strategy](doc/tech-lead-implementation-strategy.md),
[approved assumptions](doc/assumptions.md), and
[team handbook](doc/team/handbook.md) for the contract and implementation rules.

## Key decisions

- Pure Core reconciliation and ranking; API owns only transport and persistence.
- Append-only facts; on-demand recomputation instead of persisted rankings.
- `DateTimeOffset` in UTC, `TimeSpan` offsets, `long` sequences and `decimal`
  distances/speeds. Round only at the result response boundary.
- Parameterized SQL, explicit transactions, PostgreSQL uniqueness and
  transaction-scoped concurrency control for ring-chain writes.
- Independent, replayable simulator scenarios with fixed IDs and bounded retries.
- Normal JIT/.NET runtime containers; no Native AOT, ORM or architecture-specific
  runtime identifiers.

These are implementation choices constrained by the assignment and approved
assumption register, not new domain policies.

## Known gaps and evidence limits

- G3 is met on current `main`; G4 and release approval are not implied.
- The S3-3 local clean-clone explorer ran on amd64 only. The Docker build and
  CI smoke evidence cover amd64 and arm64, but no native arm64 host execution
  is claimed.
- The CI clean-clone job is skipped; clean-clone release verification remains
  part of S4-3 and G4.
- This README documents verified commands and outcomes, not exhaustive proof of
  every assumption or edge case. Golden fixtures do not replace HTTP,
  PostgreSQL, concurrency and persistence verification.
- The S3-3 run did not perform exhaustive permutations, load testing or a full
  30-assumption traceability audit.
- The simulator has restart/replay evidence, but it is not an authorization or
  demonstration of final release readiness.

## Verification record

G3 verification is recorded in
[S3-3 exploratory reviewer evidence](https://github.com/Proscrito/PigeonRacing/issues/20/artifacts/1),
at clean-clone detached revision `6ad7a65c8c960a1ad02bc0fd5ddb9fbc07af6baf`.
The report records:

- liveness/readiness `200`, unknown race `404`;
- handwritten facts, idempotency and conflicting duplicates over HTTP;
- all five golden fixture finals and nine published checkpoints over
  PostgreSQL-backed HTTP;
- demo replay results `1500` and `1200`;
- database volume persistence and identical results after API/service restart;
- no reproducible product defects and no open `type:bug` label at that snapshot.

Merged-main CI run `48926772821` passed build-test, integration and both smoke
jobs. The integration log reports 156 tests; CI smoke reports passing amd64 and
arm64 persistence and demo replay.

The following commands were also verified while preparing this README:

| Command | Result |
| --- | --- |
| `dotnet restore --locked-mode && dotnet build -c Release --no-restore` | Passed, 0 warnings, 0 errors |
| `bash scripts/test.sh` | Passed: 156 tests across Unit and Integration projects |
| `$env:API_PORT='8081'; bash scripts/smoke.sh` | Passed; the demo ranking and identical results were confirmed before and after restart, and the database volume persisted across `down`/`up` |
