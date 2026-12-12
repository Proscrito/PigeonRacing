# Pigeon Racing

PigeonRacing is a reproducible pigeon-racing results API, with a pure
calculation core and an independent HTTP simulator. Accepted facts may arrive
out of order or more than once; the API stores them append-only and reconstructs
race results from the consistent fact set.

This README is a **draft for S4-1**. It will be finalized only after G3 and
must not be read as evidence that G3 or G4 has passed. S3 verification is in
progress.

## Prerequisites

Choose one of these supported reviewer environments:

- **Docker Compose (recommended):** Docker Desktop or Docker Engine with the
  Compose v2 plugin and Linux containers.
- **Native .NET:** the pinned .NET SDK `10.0.405` from `global.json`.
  PostgreSQL is required for integration tests; the Docker Compose test command
  supplies it automatically.

Git Bash or another Bash environment is needed for `scripts/test.sh` and
`scripts/smoke.sh`.

## Quick start: Docker Compose

From the repository root:

```bash
docker compose up --build
```

The stack publishes the API on `http://localhost:8080` by default. To use a
different host port:

```bash
API_PORT=8081 docker compose up --build
```

Then check health:

```bash
curl http://localhost:8080/health/live
curl http://localhost:8080/health/ready
```

Use the port selected by `API_PORT` in both URLs.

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

Start PostgreSQL by using Docker for the database only or provide
`ConnectionStrings:PigeonRacing` through the normal ASP.NET Core configuration
mechanisms.

With PostgreSQL available:

```bash
dotnet restore --locked-mode
dotnet build -c Release --no-restore
dotnet run --project src/PigeonRacing.Api -- --urls http://localhost:8080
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
curl http://localhost:8080/races/PR-DEMO-RACE-01/results
```

The demo is described in
[src/PigeonRacing.Simulator/README.md](src/PigeonRacing.Simulator/README.md).
It includes retry behavior and replay details. The README must not present
simulator output as final project evidence until the S3 verification gate has
actually passed.

## API examples

`POST /events` accepts an event object and returns `200` for an accepted fact or
an equivalent retry, `409` for a conflicting retry, and `400` for invalid input.

```bash
python -c 'import json; [print(json.dumps(event, separators=(",", ":"))) for event in json.load(open("tests/scenarios/reverse-calibration/events.json", encoding="utf-8"))]' |
  while IFS= read -r event; do
    curl -fsS -X POST http://localhost:8080/events \
      -H 'Content-Type: application/json' \
      --data-binary "$event"
  done
```

The scenarios file is an array for storage; send its elements as separate
`POST /events` requests. Query one race:

```bash
curl http://localhost:8080/races/reverse-calibration/results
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

The script starts the default stack, waits for liveness/readiness and the
simulator, records the PostgreSQL system identifier, restarts with `down` and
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

- G3 is not approved while S3 verification remains in progress.
- The S4-1 README draft is not final review evidence.
- Local and Docker verification below describes **executed work at the
  draft-review base** (`7075eaa8e0c6d1dd0cb66bfff442a080395dcc88`), not a
  clean-clone or release-candidate result.
- Architecture verification is limited to the host platform on which commands
  were run. Docker manifest support is not treated as proof of execution on
  another architecture. Native arm64 execution, if not performed, must remain
  documented as unverified.
- S3 exploratory and end-to-end project gates are separate from this README
  and must be recorded only from their own executed evidence.
- The demo does not demonstrate that every mandatory edge case is final.
  Golden fixtures cover specified scenarios but do not replace HTTP,
  PostgreSQL, concurrency and persistence verification.

## Draft verification record

The following commands were verified on the current draft-review base:

| Command | Result |
| --- | --- |
| `dotnet restore --locked-mode && dotnet build -c Release --no-restore` | Passed, 0 warnings, 0 errors |
| `dotnet test --project tests/PigeonRacing.UnitTests/PigeonRacing.UnitTests.csproj -c Release --no-build` | Passed: 111 tests |
| `bash scripts/test.sh` | Passed: 149 tests across Unit and Integration projects |
| `API_PORT=8081 bash scripts/smoke.sh` | Passed; database volume identifier persisted across `down`/`up` |
| Demo result read at `http://localhost:8081/races/PR-DEMO-RACE-01/results` | Returned the two documented demo entries and speeds |

The default `8080` smoke attempt encountered a host port-availability
restriction; retrying with `API_PORT=8081` passed. This is an environment
detail, not evidence of an application failure.
