# Team handbook

Rules for every agent. `AGENTS.md` is the short digest that is always loaded; this handbook is the full reference. Role-specific rules are in [roles/](roles/).

## 1. Sources of truth

Precedence when documents disagree: **[assignment](../tech-lead-ai-driven-development-test-assignment.md)** > `doc/assumptions.md` (A-IDs, D-IDs) > [strategy](../tech-lead-implementation-strategy.md) > [review analysis](../tech-lead-test-assignment-review-analysis.md) > this handbook > role guides > issue text. A conflict is reported to the orchestrator, never silently resolved.

State lives in GitHub, not in agent memory: the **issue** is the task, the **PR** is the change and its review, the **Project** is the plan status, `doc/ai-work-log.md` is the history.

## 2. Architecture brief

One API service with a pure domain core, an independent simulator and PostgreSQL — three Compose services: `api`, `db`, `simulator`.

| Component | Responsibility | Must not |
| --- | --- | --- |
| `PigeonRacing.Core` | Pure C#: clock reconciliation, bird identity, results and ranking | Reference ASP.NET Core, SQL, DI or the system clock |
| `PigeonRacing.Api` | HTTP contracts and validation, SQL persistence, startup schema, health | Contain domain calculation logic |
| `PigeonRacing.Simulator` | Replays checked-in scenarios over HTTP with retries | Reference Api or Core; seed SQL directly |
| PostgreSQL | Append-only store of accepted facts | Store calculated results |

**Write path — `POST /events`:** validate → normalize → insert into the fact table with a unique key. On a key conflict, compare semantically: equal → 200 (retry), different → 409. Ring replacements are checked for branching, merging and cycles under a transaction-scoped advisory lock. Respond only after commit. Facts may arrive before the facts they refer to (no foreign keys between them).

**Read path — `GET /races/{race_id}/results`:** load the race, relevant arrivals, complete histories of the involved timers and ring links in one `REPEATABLE READ` transaction → Core calculates in memory → exact response shape `[{"ring","speed_m_per_min"}]`. Unknown race → 404. Nothing is cached or persisted.

**Tables:** `races` (key `race_id`, JSONB definition), `timer_events` (key `timer_id, seq`; type; nullable `race_id`; payload), `ring_replacements` (key `old_ring, new_ring`; each column unique).

**Domain rules in one paragraph** (details: assumptions register): per timer, events are ordered by `seq` and split into epochs at `power_on`; the first epoch has offset zero, later epochs use the offset of their `clock_check`; arrivals in an uncalibrated epoch stay unresolved and are never estimated. Ring replacements map all rings of a bird to one identity; output always uses the registered ring. A timer is only a clock source — no timer-to-loft mapping exists, so arrivals of an entered bird are assumed to be at its home loft. A bird's result is its earliest corrected arrival strictly after release in that race; it is withheld while an unresolved arrival could be earlier (A13). Speed = distance of the registered loft / elapsed minutes, unrounded internally, rounded to 2 decimals only in the response, ranked fastest first with the registered ring as the ordinal tie-break. No race deadline: a missing bird is not "lost".

**Central invariant:** the same set of accepted facts yields the same results regardless of delivery order, duplicates and restarts.

**Non-goals:** authentication, UI beyond the API, queues, caches, projections, ORM, MediatR/CQRS frameworks, Native AOT, weather or "cheating" analysis, defensive features not required by an acceptance criterion.

## 3. Technical conventions

- Stack and versions are pinned in the strategy, `global.json` and `Directory.Packages.props`. A new package needs a one-line justification in the PR and a check with the NuGet MCP tools (latest version, vulnerabilities).
- Types: `DateTimeOffset` in UTC, `TimeSpan`, `long` for `seq`, `decimal` for distances and speeds; ordinal string comparison; identifiers preserved verbatim.
- JSON: `System.Text.Json`, snake_case names, unknown fields ignored; transport DTOs live in Api, domain facts (records) in Core.
- HTTP: 2xx accepted, 400 invalid (problem details), 409 conflicting duplicate, 404 unknown race.
- Data access: `NpgsqlDataSource`, parameterized SQL only, explicit transactions, async with `CancellationToken`. No generic repository layer.
- Code: small explicit types, no speculative abstractions or interfaces with a single implementation (except at the I/O boundary), comments only for *why*. Nullable warnings are errors.
- Logging: `ILogger` with structured properties; rejected events are logged with the reason.

## 4. Repository layout and ownership

The owner reviews intent and resolves conflicts in their area. Others may change it only when their issue says so.

| Path | Owner |
| --- | --- |
| `src/PigeonRacing.Core/Facts/**` (shared contract, frozen after S1-1) | Dev A |
| `src/PigeonRacing.Core/Clock/**`, `Results/**` | Dev A |
| `src/PigeonRacing.Core/Identity/**` | Dev C (else Dev A) |
| `src/PigeonRacing.Api/**` (incl. `Program.cs`, SQL schema) | Dev B |
| `src/PigeonRacing.Simulator/**` | Dev C (else Dev B) |
| `tests/PigeonRacing.UnitTests/<Area>/**` | owner of the area |
| `tests/scenarios/**` (golden fixtures), `tests/PigeonRacing.IntegrationTests/**` | QA |
| `compose*.yaml`, `**/Dockerfile`, `.github/**`, `scripts/**`, `global.json`, `Directory.*.props` | DevOps |
| `doc/**`, `README.md` | Orchestrator (S4-1 delegated to Dev B) |
| `AGENTS.md` | DevOps creates, orchestrator maintains |

Hotspots (`Program.cs`, `Directory.Packages.props`, `compose.yaml`, `AGENTS.md`): keep edits additive and minimal.

## 5. Workflow: issue to merge

**Definition of Ready:** acceptance criteria, estimate, owner and expected areas are set; all blocking issues are merged; the assumptions it references are approved.

1. Orchestrator sets the item to *In Progress* and starts the agent session (one fresh session per story).
2. Branch from fresh `origin/main` using [Conventional Branch](https://conventional-branch.github.io/): `feature/s2-1-clock-reconciliation`, `bugfix/s3-1-duplicate-409`, `chore/s0-3-ci`.
3. Write tests from the acceptance criteria first (domain stories), then the code. Small logical commits.
4. Commits follow Conventional Commits with the area as scope and the issue reference: `feat(core): split timer history into clock epochs` + `Refs #12`. The app adds the `Co-authored-by` trailer.
5. Verify locally (build + the relevant test layers, see §9), rebase on `origin/main`, push, open the PR.
6. Review loop (§6) until CI is green and all threads are resolved.
7. The orchestrator checks the gate and merges with a **merge commit**. `Closes #N` closes the issue and the Project moves it to Done.

Rebasing and `--force-with-lease` are allowed on your own branch only. Never squash, never rewrite `main`.

**Definition of Done:** every acceptance criterion is demonstrated by a test or a documented command; CI is green; each Copilot comment is fixed or answered and every thread is resolved; the diff contains nothing beyond the acceptance criteria; `AGENTS.md`/README/assumptions are updated if commands, behavior or decisions changed; the PR's *Notes for next agent* are filled in.

### Pull requests

Title `[S2-1] Clock reconciliation`. One story per PR; aim for < 400 changed lines excluding fixtures. Open as draft while iterating; mark *ready for review* when local checks pass — this triggers Copilot code review. Body (template):

- `Closes #N`
- **Summary** — what changed and why (3–6 bullets)
- **Verification** — exact commands run and their results
- **Assumptions/decisions** — A/D-IDs used or added
- **Risks / follow-ups** — anything deliberately not done
- **Notes for next agent** — what a dependent story needs to know (APIs, gotchas)
- **Agent** — role, model, session name

### Bug report

Title `[BUG] <observable symptom>`, labels `type:bug` + area, Priority: **P0** wrong result, crash or broken mandatory requirement; **P1** degraded behavior; **P2** cosmetic. Body: found in (story/commit) · steps (commands and exact event JSON) · expected (with spec/assumption reference) · actual (output) · evidence. Every fix includes a regression test that fails before the fix.

## 6. Code review

Code review happens in GitHub; no local reviewer agents by default.

| Reviewer | When | Focus |
| --- | --- | --- |
| **Copilot code review** (automatic, cloud) | Every PR and every push | Correctness, defects, security, scope |
| **QA** (targeted comment review) | PRs labelled `risk:high` | Tests versus acceptance criteria and assumptions; missing edge cases |
| **Orchestrator** (gate) | Before merge | Definition of Done, scope, size, merge order |

Approvals are not used: all agents share one GitHub identity. Reviews are comments; the gate is the orchestrator's checklist.

**Author duties:** answer every Copilot comment — fix it (commit message references it) or reply with the reason (false positive, out of scope; a valid out-of-scope point becomes a follow-up issue). Resolve threads after answering. At most **two review rounds**; then escalate to the orchestrator.

**Review focus** (source for `.github/copilot-instructions.md`): agreement with the specification and the cited assumptions; idempotency and order independence; time zones, `decimal` and rounding only at the response; parameterized SQL, transaction boundaries and locking; async and cancellation; tests that prove each acceptance criterion and are deterministic; no unrequested features or abstractions; no secrets; no platform-pinned images or architecture-specific code.

## 7. Conflict resolution

**Prevention:** ownership map, small PRs, contract freeze after S1-1, rebase before *ready for review*, merge order set by the orchestrator (critical path first).

**Git conflicts:** the author of the PR that merges later rebases and re-runs the tests. Never edit another agent's branch. If the conflict is semantic (both sides changed behavior), stop and ask the orchestrator; it involves the area owner.

**Disagreements** (interpretation, design, review findings): the precedence of §1 applies. Author and reviewer get at most two exchanges; then the orchestrator decides within the plan's scope and records a decision `Dxx` in `doc/assumptions.md`. Anything changing an assumption, scope or the timebox goes to the human.

**Golden fixtures:** expected results are changed only by QA with orchestrator approval — never by a developer to make a test pass.

## 8. CI/CD

| Job | Purpose | Required |
| --- | --- | --- |
| `build-test` | Locked restore, Release build (warnings as errors), unit tests | Yes |
| `integration` | API + PostgreSQL via `compose.test.yaml` | Yes |
| `smoke` (amd64, arm64) | `docker compose up`, scenario, `down`/`up` persistence check | amd64 yes; arm64 per prerequisite P4 |
| `clean-clone` (manual) | Fresh checkout → up → smoke, before release | Gate G4 |

- Red `main` stops the line: the orchestrator reverts the offending merge first, fixes forward afterwards.
- No re-running until green. A flaky test is a P1 bug.
- Read failures with `gh run view <id> --log-failed`; do not download full logs.
- CD is intentionally minimal: the reviewer builds locally. Release = tag `v1.0.0` + GitHub Release notes after G4.

## 9. Testing

| Layer | Location | Owner | Command (final form in `AGENTS.md`) |
| --- | --- | --- | --- |
| Unit (pure Core and contracts) | `tests/PigeonRacing.UnitTests` | Devs | `dotnet test --project tests/PigeonRacing.UnitTests` |
| Golden scenarios + invariants | `tests/scenarios/**` + UnitTests | QA | same as unit |
| Integration (HTTP + PostgreSQL) | `tests/PigeonRacing.IntegrationTests` | QA (Dev B for endpoint basics) | `docker compose -f compose.yaml -f compose.test.yaml run --rm tests` |
| Smoke and persistence | `scripts/smoke.sh` | DevOps | `bash scripts/smoke.sh` |

- Golden fixtures: `tests/scenarios/<name>/events.json`, `expected.json` and a short `README.md` explaining the expected values. Written from the specification and assumptions **before** the implementation, by QA — an independent oracle.
- Deterministic: no sleeps, no wall clock, seeded randomness (print the seed on failure), real PostgreSQL (no in-memory substitutes).
- One behavior per test; names describe scenario and expectation; tag assumptions: `[Trait("Assumption", "A13")]` for traceability.
- Coverage percentage is not a goal; every acceptance criterion and every assumption has a test.

## 10. Documentation and the AI work log

- `doc/assumptions.md`: assumptions (A01–A30) and decisions (D01+). Add a decision whenever an interpretation is chosen.
- `doc/ai-work-log.md`: factual entries per merged story and per gate (format: [agentic practices §7](agentic-practices.md#7-metrics)). Never claim a test ran without running it.
- README (S4-1) is written for a reviewer with 30 minutes: what, run, test, demo, decisions, gaps, AI process.

## 11. Communication

GitHub is the record: blockers and decisions go into issue comments, review into the PR. Cross-session messages are used only for kickoff, a blocker or question, a done report and corrections — no acknowledgements or progress chatter.

Done report (one message): `S2-1 done — PR #N, CI green, Copilot: 3 fixed / 1 answered, est 45 / actual 50 min. Notes: <one line or "none">.`
Blocker report: `S2-1 blocked — <what>, tried <what>, need <decision/info>.`
