# Pigeon Racing

Build a reproducible pigeon-racing results API, pure calculation core, and independent simulator.
The same accepted facts must yield the same results despite delivery order, duplicates, and restarts.

## Read first

- [Documentation index](doc/README.md)
- [Team handbook](doc/team/handbook.md) (sources of truth, conventions, ownership, workflow)
- [Implementation strategy](doc/tech-lead-implementation-strategy.md)
- [Roadmap and human gates](doc/plan/roadmap.md)
- [Stage 1 briefs](doc/plan/stage-1-briefs.md)
- Read your assigned issue and [role guide](doc/team/roles/) before changing code.
- Use `doc/assumptions.md` once merged; assumptions require human approval at G0.

## Commands (repository root; .NET SDK 10.0.405)

```text
dotnet restore --locked-mode
dotnet build -c Release --no-restore
dotnet test
dotnet test -c Release --no-build
dotnet test --project tests/PigeonRacing.UnitTests/PigeonRacing.UnitTests.csproj
dotnet test --project tests/PigeonRacing.IntegrationTests/PigeonRacing.IntegrationTests.csproj
dotnet run --project src/PigeonRacing.Api -- --urls http://localhost:8080
dotnet run --project src/PigeonRacing.Simulator
```

`GET http://localhost:8080/health/live` and `/health/ready` return 200 on the scaffold.
Readiness becomes a database/schema check in S1-3; the scaffold does not connect to a database.
Integration tests currently host the real API in process; PostgreSQL scenarios arrive in later stories.

Docker-only (no host SDK; on Windows run scripts with Git Bash):

```text
docker compose up --build                                    # db, api (localhost:8080), simulator
docker compose -p pigeonracing-test -f compose.yaml -f compose.test.yaml run --rm --build tests
scripts/test.sh                                              # same (isolated), then removes the test project
scripts/smoke.sh                                             # readiness + down/up persistence check
```

`docker compose down` keeps data; `docker compose down -v` deletes it (never the default).
Set `API_PORT` if host port 8080 is taken. Compose-only tests skip unless `PIGEONRACING_API_URL` is set.

## Layout and ownership

The [handbook ownership map](doc/team/handbook.md#4-repository-layout-and-ownership) is authoritative.

| Path | Owner / responsibility |
| --- | --- |
| `src/PigeonRacing.Core/Facts`, `Clock`, `Results` | Dev A; pure domain and frozen shared facts |
| `src/PigeonRacing.Core/Identity` | Dev C (else Dev A) |
| `src/PigeonRacing.Api` | Dev B; HTTP, persistence, hosting |
| `src/PigeonRacing.Simulator` | Dev C (else Dev B); independent HTTP producer |
| `tests/PigeonRacing.UnitTests` | Owner of the tested area |
| `tests/PigeonRacing.IntegrationTests`, `tests/scenarios` | QA |
| Root build configuration, containers, `.github`, `scripts` | DevOps |
| `doc`, `README.md` | Orchestrator (README delegated in S4-1) |
| `AGENTS.md` | DevOps creates; orchestrator maintains |

## Hard rules

- Core uses only the BCL: no HTTP, SQL, DI, or system clock. API must not calculate domain results.
- Simulator references neither Api nor Core; it uses HTTP, never direct SQL.
- Follow the exact assignment contract; preserve identifiers, UTC timestamps, decimal precision,
  order independence, idempotency, and append-only accepted facts.
- No invented domain policies, speculative abstractions, ORM, caches, UI, authentication, or AOT.
- Pin dependencies centrally and commit lock files; justify new packages and check vulnerabilities.
- Use nullable types, SDK analyzers, async I/O and cancellation; Release/CI warnings are errors.
- Keep hotspot edits minimal; do not alter QA expected results to make implementation pass.
- Never squash history, rewrite `main`, commit secrets, or delete reviewer data.
- G0/G4 are human gates. Do not extend the four-hour timebox or start blocked stories.

## Workflow

Follow [issue-to-merge](doc/team/handbook.md#5-workflow-issue-to-merge) and
[review duties](doc/team/handbook.md#6-code-review): one story per PR, focused commits with
Conventional Commit scope and `Refs #N`, exact verification evidence, and notes for the next agent.
Only the orchestrator merges (merge commits) and updates Project status after backlog setup.
Ruleset `main`: PR required, threads resolved, required checks `build-test`, `integration`,
`smoke (ubuntu-24.04)` (not strict); Copilot reviews every ready PR and push automatically.
`scripts/pr-status.sh <pr>` prints required checks, whether Copilot reviewed the head commit, and
unresolved threads; exit 0 means ready for the orchestrator gate.
Agent profiles: `.github/agents/{developer,qa,devops}.agent.md`.
Report blockers and completed PRs to the orchestrator; do not silently retry flaky failures.
