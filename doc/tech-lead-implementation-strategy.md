# Tech Lead Test Assignment — High-Level Implementation Strategy

**Target:** A correct, reproducible .NET solution that can be implemented and verified within four hours.

**Basis:** [Assignment specification and assumptions A01–A30](tech-lead-ai-driven-development-test-assignment.md) and [review analysis](tech-lead-test-assignment-review-analysis.md). This document proposes implementation choices; it does not amend the assignment or introduce additional protocol requirements.

## 1. Technology stack

| Area | Selected technology / version | Rationale |
| --- | --- | --- |
| Runtime and language | .NET 10 LTS (`net10.0`), C# 14; SDK `10.0.405`, runtime `10.0.16` | Supported LTS baseline, mature tooling, strong existing expertise, and native support for both target architectures. No need for .NET 11 STS or preview features. |
| HTTP API | ASP.NET Core 10 Minimal APIs, built-in DI and `System.Text.Json` | Two mandatory endpoints; minimal ceremony and no third-party web framework. Explicit DTOs preserve the published JSON contract. |
| Database | PostgreSQL 17.12 | Free, mature relational database with transactions, unique constraints, JSONB and native amd64/arm64 images. PostgreSQL 17 remains supported; newer major-version features are unnecessary. |
| Data access | `Npgsql` 10.0.4, parameterized SQL, `NpgsqlDataSource` | The persistence model is small and append-oriented. Direct SQL makes conflict handling, transactions and snapshot reads explicit without ORM or migration-framework overhead. EF Core 10 would also be reasonable, but is not needed here. |
| Simulator | .NET 10 console application using Generic Host / `BackgroundService` and `HttpClient` | Reuse the same toolchain; independently model an external event producer with realistic retries and delivery ordering. |
| Testing | xUnit.net v3 (`xunit.v3` 4.0.4), Microsoft.Testing.Platform v2 | Familiar, straightforward parameterized and integration tests. Use the built-in assertions and `dotnet test` with MTP configured in `global.json`. |
| Runtime orchestration | Docker Compose v2 (`docker compose`), Compose Specification | The required deployment model. A single command starts all three services; no Kubernetes, Aspire orchestration or external infrastructure. |
| Observability | Built-in `ILogger`, console logging, lightweight health endpoints | Sufficient visibility into startup, ingestion failures and simulator behavior without a separate telemetry stack. |
| Interface | HTTP/JSON API, documented examples; optionally a small read-only results page | The review focuses on correctness, not presentation. Avoid a Node.js toolchain, SPA or elaborate UI. |

The versions above are stable, intentionally selected baselines as of **10 December 2026**, not a requirement to use every latest major release. The .NET 10 LTS support window extends to November 2028. Pin package versions and the SDK; commit NuGet lock files and use locked restore. Prefer the existing SDK defaults for the language version. Do not add packages unless they remove meaningful complexity.

## 2. Container and deployment strategy

Use official, public, multi-architecture Linux images with explicit version tags:

| Purpose | Image |
| --- | --- |
| Build and test | `mcr.microsoft.com/dotnet/sdk:10.0.405-noble` |
| API runtime | `mcr.microsoft.com/dotnet/aspnet:10.0.16-noble` |
| Simulator runtime | `mcr.microsoft.com/dotnet/runtime:10.0.16-noble` |
| Database | `postgres:17.12-bookworm` |

Ubuntu 24.04 LTS (Noble) is the conventional .NET base here. Prefer standard glibc-based images over Alpine or chiseled variants: easier troubleshooting, familiar native dependencies, and fewer environment-specific surprises. Image size is not a primary constraint. PostgreSQL uses its own official Debian-based image; there is no need to align every service's distribution.

- Use multi-stage Dockerfiles, Release configuration and framework-dependent `dotnet publish`. Run the .NET applications as the built-in non-root `app` user. Do not copy the SDK into runtime images.
- Let Docker select the native platform for each build and image. Do not hard-code `linux/amd64`, a runtime identifier or an architecture-specific image tag. Native builds on each host are sufficient; cross-compilation is not required.
- Default Compose services: `api`, `db`, `simulator`. Publish only the API port (e.g., `localhost:18765`); use internal DNS names for service-to-service connections. Use local-only database credentials with working defaults and no secret setup for the reviewer.
- Store PostgreSQL 17 data in a named volume mounted at `/var/lib/postgresql/data`. Apply a small idempotent, versioned SQL schema at API startup before readiness; do not recreate the database or reset existing data.
- Use `pg_isready` for database readiness and `depends_on: condition: service_healthy` for API startup. The API exposes a readiness check for database/schema availability; the simulator retries temporary API failures even after startup. Do not assume `curl` is present in a runtime image if adding an HTTP health probe.
- Use an opt-in test service/profile or separate test Compose file; normal startup must not run tests or require a host SDK. Document `docker compose down` versus destructive `down -v`.
- Inspect image manifest lists for both `linux/amd64` and `linux/arm64`; ideally run the same smoke suite on both native architectures. Tags pin release versions but are not immutable; pin multi-platform index digests if stronger reproducibility is needed, not architecture-specific digests. Do not claim an architecture has been tested if only its manifest has been checked.

### Native AOT: explicitly not a target

Native AOT is technically plausible for a small Minimal API and may reduce memory usage, startup time and deployment size. Those benefits are not material for this always-running local application. AOT adds trimming/serialization constraints, package compatibility checks, native build tooling and a larger cross-platform verification matrix.

Use the normal JIT runtime, without trimming, single-file or self-contained deployment. The same managed implementation can run on either CPU architecture. Source-generated JSON serialization is optional, not a prerequisite. Revisit AOT only if measured startup, footprint or deployment requirements justify it. The four-hour budget is better spent on clock reconstruction, concurrency, tests and reviewer experience.

## 3. Architecture and project organization

**A single deployable backend with a small, isolated domain core; a separate simulator process; one database.** Use pragmatic layering and functional-core/imperative-shell principles rather than a full Clean Architecture template.

```text
Timer simulator / external reviewer
              |
              | HTTP / JSON
              v
       ASP.NET Core API
       |              |
       |              +--> Race reconciliation (pure C#)
       |                         ^
       +--> Event store ---------+ (consistent snapshot)
                  |
              PostgreSQL
```

Suggested repository layout:

```text
src/
  PigeonRacing.Api/          # HTTP contracts, ingestion, SQL persistence, hosting
  PigeonRacing.Core/         # Domain facts, clock/identity reconciliation, ranking
  PigeonRacing.Simulator/    # Independent HTTP event producer and fixtures
tests/
  PigeonRacing.UnitTests/    # Pure domain and contract tests
  PigeonRacing.IntegrationTests/ # Real HTTP + PostgreSQL scenarios
docs/                       # Specification, strategy, AI work log
scripts/                    # Repeatable verification commands
AGENTS.md
README.md
compose.yaml
```

Keep the API's logical responsibilities separate (endpoints, application operations, persistence), but do not introduce a project for each layer or a generic repository abstraction. The core must not depend on ASP.NET Core, SQL, wall-clock time or DI. Keep transport JSON naming separate from business concepts where that improves clarity. The simulator must use HTTP and independent test fixtures, not call the application's reconciliation code.

There is a useful command/query distinction (accept facts versus calculate results), but no need for MediatR, a CQRS framework, a message broker, multiple databases, distributed sagas or a full event-sourcing framework. Avoid rich DDD aggregates that assume ordered events or a closed race lifecycle.

## 4. Persistence and processing model

Use an **append-only fact store with on-demand reconciliation**. This is event-sourcing-inspired, but not conventional aggregate event sourcing: the inputs are observations that may arrive out of order, not an authoritative ordered stream of state transitions.

A small schema is sufficient:

| Table | Purpose / key |
| --- | --- |
| `races` | Immutable definition keyed by `race_id`; release, entries and distances can be represented in a typed JSONB payload. |
| `timer_events` | All timer event types, keyed by `(timer_id, seq)`; explicit type and nullable `race_id` for arrivals, plus a payload containing the original domain values. Index `race_id` for arrival lookups. |
| `ring_replacements` | Directed links, keyed by `(old_ring, new_ring)` with uniqueness on each endpoint column separately. |

Store timestamps and identifiers without changing their meaning. Use typed parsing and semantic comparisons, not raw JSON text hashes. Avoid unnecessary foreign keys from arrivals to races or ring identities: valid events can precede their dependencies (A19).

**Write path (`POST /events`):** Validate type and fields, normalize the event for semantic comparison, then insert transactionally. Database uniqueness is the final deduplication guard; `INSERT ... ON CONFLICT DO NOTHING` followed by reading the accepted fact allows equivalent retries to return 200 and differing payloads to return 409. Normalize entry ordering and ignore unknown fields for comparisons (A18–A21). Validate ring chains for branching, merging and cycles under a transaction-scoped database advisory lock shared by all replacement writers; endpoint uniqueness alone does not prevent concurrent cycle creation. Only acknowledge success after commit. Preserve temporarily inconsistent clock observations for later resolution.

**Read path (`GET /races/{race_id}/results`):** Load the race, relevant arrivals, complete histories for their timers (across races), and replacement links from one read-only `REPEATABLE READ` transaction. Materialize the facts, release the transaction and calculate in memory. Return the exact prescribed response (A23). For a small seasonal workload, even loading the entire fact snapshot initially is acceptable if it simplifies the implementation; document that limitation and narrow reads if needed.

Do not persist calculated rankings as authoritative state, maintain asynchronous projections, or cache results initially. Any new event can invalidate past results; recomputing from the accepted facts is simpler, deterministic and immediately consistent after a successful POST. Revisit incremental projections only with evidence of a performance problem.

## 5. Domain calculation strategy

Implement three independently testable pure components:

1. **Clock reconciliation (A07–A14):** Group by timer, sort by `seq`, split into epochs at `power_on`. The initial epoch has zero offset; subsequent epochs need consistent `clock_check` offsets. Apply a valid offset in both directions within its epoch. Keep unresolved arrivals explicit; never estimate their timestamps from receipt time or previous epochs.
2. **Bird identity resolution (A01–A06):** Construct an identity index from valid replacement chains (a dictionary-based traversal is enough). Resolve both registrations and arrivals to the same identity; retain the registered ring for output. Withhold duplicate resolved registrations rather than arbitrarily selecting a loft or distance.
3. **Result calculation (A13, A15–A17):** For each entry, select the earliest corrected arrival strictly after release, only from the requested race. Assess unresolved arrivals using same-timer sequence evidence, including known pre-release observations; withhold a result if one could be earlier. Use the registered loft's distance, calculate unrounded speed, rank, tie-break ordinally, and round only the response value.

Use `DateTimeOffset` normalized to UTC for protocol timestamps, `TimeSpan` for offsets and durations, `long` for sequence values, and `decimal` for distances/speeds. Calculate with fractional minutes (e.g., distance × ticks per minute / elapsed ticks) to avoid integer truncation. If inputs exceed representable timestamp/numeric ranges, handle them explicitly and document the supported precision rather than silently corrupting data. Preserve all original identifiers and use ordinal comparisons.

**Central invariant:** The same consistent set of accepted facts must produce the same final ranking regardless of event delivery permutations, duplicate submissions and restarts. Results are provisional; do not promise monotonicity or completeness. A13 is more subtle than simply ignoring uncalibrated arrivals and warrants focused tests.

## 6. Simulator strategy

Use deterministic, checked-in scenarios with known timestamps and a throttled delivery schedule. Generate events representing a race, pre-release and repeated entries, reset, delayed calibration, duplicate delivery, ring replacement and out-of-order events. Fixed scenario IDs and payloads allow identical replay on restart. Use a documented demo namespace for all identifiers (A25–A26).

Keep the service running and replay periodically at a modest rate (or generate subsequent independent races with non-colliding IDs); prefer fixed replay for the initial implementation. Retries must resend the same payload, use bounded backoff and respect cancellation. Treat unexpected permanent 4xx responses as errors rather than retrying forever. Never seed data directly in SQL or delete existing races. Provide a known demo race ID, expected final result and how to inspect it in the README.

## 7. Testing and quality gates

Favor correctness-driven tests over a coverage percentage. Establish expected outcomes independently of the implementation before asking an agent to implement the algorithms.

| Test layer | Main scenarios |
| --- | --- |
| Pure unit tests | Initial and multiple clock epochs, late reset/check, conflicting offsets, cross-race calibration, unresolved-arrival withholding and safe exceptions, transitive ring changes, duplicate resolved entries, pre-/at-release filtering, repeated entries, fractional durations and ranking/rounding. |
| Invariant tests | Feed fixed scenarios in multiple seeded random permutations, with duplicates; verify identical final results against independently calculated expectations. Include late facts that add, remove or change results. No real-time sleeps. |
| HTTP + PostgreSQL integration | All event types and exact JSON shape; invalid input, 404 vs empty results, identical versus conflicting retries, late references, concurrent writes and ring-cycle prevention, committed read-after-write. Use a real PostgreSQL service, not EF InMemory or SQLite substitutes. |
| Compose smoke and persistence | Clean startup, simulator delivery, independent reviewer-style scenario, `down`/`up` without deleting the volume, identical post-restart results, rerun and both CPU architectures where available. |

Run the unit and integration suites using the pinned SDK image through a documented command such as `docker compose -f compose.yaml -f compose.test.yaml run --rm tests` (provide the actual override and command in the implementation). Use an isolated Compose project/database for integration tests, explicitly start only the API/database and test runner, and do not delete the reviewer's normal data. Poll readiness with a bounded timeout rather than arbitrary delays. The test runner needs no Docker socket or Testcontainers dependency when Compose already supplies the real services.

Enable nullable reference types and standard SDK analyzers, use async database/network operations with cancellation, and keep error responses meaningful. Prefer explicit code over abstraction and avoid an extensive linting or benchmarking setup. Build and test in Release before submission; treat failing correctness or portability checks as higher priority than extra features.

## 8. AI-driven execution and four-hour plan

Use `AGENTS.md` as the authoritative agent guide: reference the specification and A01–A30, architecture boundaries, exact response contract, invariant, test commands and scope restrictions. Delegate small, reviewable tasks with independent acceptance criteria. For example, one agent can draft scenario fixtures and expected results while another implements the pure clock resolver. Review concurrency, SQL, boundary conditions and generated tests personally. Do not let multiple agents modify the same files concurrently without coordination.

| Time budget | Deliverable |
| --- | --- |
| 0–25 min | Confirm contract, scaffold solution/Compose, write agent guidance and independent reference scenarios. |
| 25–100 min | Implement and unit-test clock reconstruction, identity and ranking. In parallel if practical, scaffold persistence and HTTP contracts. |
| 100–165 min | Complete durable ingestion, conflict handling, consistent reads and integration tests. |
| 165–195 min | Finish simulator, health/startup behavior and documented demo scenario. |
| 195–240 min | Clean-clone smoke test, persistence/retry checks, architecture verification, README and AI work log. Stop at the time limit and record any gaps. |

Retain unsquashed commits, actual agent instructions, verification scripts and a concise factual `docs/ai-work-log.md` showing delegation, generated changes reviewed or corrected, and verification outcomes. Do not fabricate AI history or claim tests passed without running them. Optional CI is useful only after local verification works; it must not be a prerequisite for the reviewer.

## 9. Scope and trade-offs

Deliver the fastest-pigeon dispute correctly first. The API and reproducible demo are the minimum usable interface. If all mandatory behavior and tests are complete, a simple race results page or timing diagnostics (reset counts, unresolved calibrations) can improve usability. Do not present clock anomalies as proof of cheating or classify non-arriving birds as permanently lost. Weather analysis, authentication, dashboards, real-time push, queues, cache, distributed infrastructure and Native AOT remain outside the initial scope.

**Definition of done:** a clean clone starts with `docker compose up`, accepts independent scenarios without special prerequisites, returns correct deterministic results, persists across restarts, offers Docker-only verification, and can be understood in the reviewer's 30-minute window. Record deviations and unverified items openly.

## Technology references

Official documentation and package listings consulted for version and platform choices:

- [.NET support policy](https://dotnet.microsoft.com/en-us/platform/support/policy/dotnet-core)
- [.NET SDK container tags](https://github.com/dotnet/dotnet-docker/blob/main/README.sdk.md), [ASP.NET runtime tags](https://github.com/dotnet/dotnet-docker/blob/main/README.aspnet.md), [.NET runtime tags](https://github.com/dotnet/dotnet-docker/blob/main/README.runtime.md)
- [PostgreSQL official Docker image and volume layout](https://hub.docker.com/_/postgres)
- [Npgsql 10.0.4](https://www.nuget.org/packages/Npgsql/10.0.4)
- [xUnit.net v3 4.0.4](https://www.nuget.org/packages/xunit.v3/4.0.4) and [Microsoft.Testing.Platform setup](https://xunit.net/docs/getting-started/v3/microsoft-testing-platform)
- [ASP.NET Core Native AOT support](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/native-aot?view=aspnetcore-10.0)
- [Docker Compose startup order](https://docs.docker.com/compose/how-tos/startup-order/)

Version selections are based on published documentation, not an executed build. Package restore, image pulls, exact manifest inspection and end-to-end execution still need to be verified during implementation.
