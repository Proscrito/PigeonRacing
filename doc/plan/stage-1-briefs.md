# Stage 1 briefs

Self-contained briefs for the three parallel Stage 1 lanes. The orchestrator pastes the **kickoff line** into a new session; the agent reads this section, `AGENTS.md` (once it exists) and its role guide. Everything else is in the linked documents — do not copy them into prompts.

---

## A. DevOps: scaffold, containers, CI, GitHub configuration (S0-1 → S0-4)

**Kickoff line:** `You are the DevOps agent. Execute doc/plan/stage-1-briefs.md section A, story by story (S0-1..S0-4), one PR per story; start the next story only after the orchestrator merges the previous one. Follow doc/team/roles/devops.md.`

This is the one exception to "one fresh session per story": the bootstrap is a single coherent setup context.

**Constraints:** versions and images exactly as in [strategy §1–2](../tech-lead-implementation-strategy.md#1-technology-stack); layout as in [strategy §3](../tech-lead-implementation-strategy.md#3-architecture-and-project-organization). No business logic. Placeholders only where a later story owns the code.

### S0-1 Solution scaffold
- `PigeonRacing.slnx` with `src/PigeonRacing.{Api,Core,Simulator}` and `tests/PigeonRacing.{UnitTests,IntegrationTests}`. Core references nothing but the BCL.
- `global.json`: SDK `10.0.405`, `rollForward: latestPatch`, `test.runner: Microsoft.Testing.Platform`.
- `Directory.Build.props`: `net10.0`, nullable, implicit usings, `TreatWarningsAsErrors` in CI/Release, `RestorePackagesWithLockFile`. `Directory.Packages.props` (central package management) with pinned versions. Commit `packages.lock.json`.
- `.editorconfig` (minimal), `.gitignore`, `.gitattributes` (`* text=auto`, `*.sh text eol=lf` — Windows agents must not break scripts).
- API: `GET /health/live` and `GET /health/ready` (both 200 for now; S1-3 makes readiness check the database and schema, so Compose and smoke checks can poll `/health/ready` from the start without a bootstrap cycle). One trivial unit test per test project so the pipeline is real.
- `AGENTS.md` at the root (≤ 120 lines): purpose in two lines, links to `doc/README.md`, exact build/test/run commands, layout and ownership map (from the [handbook](../team/handbook.md#4-repository-layout-and-ownership)), hard rules, workflow summary. Links, not copies.

**Done when:** `dotnet build -c Release` and `dotnet test` pass locally from a clean clone; the PR lists the commands used.

### S0-2 Containers and Compose
- Multi-stage Dockerfiles for API and simulator (SDK → runtime images, non-root `app` user, no hard-coded platform). Use the standard .NET cross-build pattern: `FROM --platform=$BUILDPLATFORM mcr.microsoft.com/dotnet/sdk:… AS build`, `ARG TARGETARCH`, `dotnet restore/publish -a $TARGETARCH`. The SDK then always runs natively and only the runtime stage uses the target architecture — no SDK under QEMU (slow and unreliable).
- Local arm64 check (Docker Desktop emulation, verified in P1): `docker buildx build --platform linux/amd64,linux/arm64 -f src/PigeonRacing.Api/Dockerfile .` must succeed, and `DOCKER_DEFAULT_PLATFORM=linux/arm64 docker compose up --build` must reach `/health/ready`. Record it as *emulated*, not native.
- `compose.yaml`: `db` (named volume, `pg_isready` health check), `api` (port 8080, `depends_on: db: service_healthy`), `simulator` (stub that logs and retries; real code in S2-6). Local-only default credentials.
- `compose.test.yaml`: isolated project/database (tmpfs volume), `tests` service built from the SDK image that runs the integration tests against `api`. Normal `up` never runs tests.
- `scripts/test.sh` (unit + integration) and `scripts/smoke.sh` (bash; on Windows run via Git Bash). Bounded readiness polling, no fixed sleeps.

**Done when:** `docker compose up --build` starts all three services; `docker compose -f compose.yaml -f compose.test.yaml run --rm tests` passes; `down` + `up` keeps the volume.

### S0-3 CI workflow
`.github/workflows/ci.yml`, triggers: `pull_request`, `push` to `main`, `workflow_dispatch`. `permissions: contents: read`, concurrency group per ref with cancel-in-progress, `timeout-minutes` on every job.

| Job | Runner | Steps |
| --- | --- | --- |
| `build-test` | `ubuntu-24.04` | `setup-dotnet` from `global.json` → `restore --locked-mode` → `build -c Release` → unit tests → upload results on failure |
| `integration` | `ubuntu-24.04` | Compose test run (as S0-2) |
| `smoke` | matrix `ubuntu-24.04`, `ubuntu-24.04-arm` | `scripts/smoke.sh` including `down`/`up` persistence check. If arm64 runners are unavailable (prerequisite P4), run the arm64 smoke on `ubuntu-24.04` under QEMU (`docker/setup-qemu-action`) and name the job `smoke (arm64-emulated)`. |

Optional `workflow_dispatch` job `clean-clone`: fresh checkout → `docker compose up --build` → smoke (used in S4-3). No deployment: the reviewer builds locally; release = tag + GitHub Release notes.

**Done when:** all jobs green on the PR; total runtime ≤ 10 min.

### S0-4 GitHub configuration
- Repository settings: merge commits **only** (squash and rebase off — history must not be squashed), delete branch on merge, allow auto-merge.
- Ruleset `main`: block deletion and force push; require PR (0 approvals — all agents share one GitHub identity, so approvals are impossible); require conversation resolution; required checks `build-test`, `integration`, `smoke (ubuntu-24.04)` — **not strict** (no forced update with `main`; avoids rebase storms across parallel lanes); **automatic Copilot code review** with review on new pushes; admin bypass for emergencies only (logged in the work log).
- `.github/ISSUE_TEMPLATE/story.yml` and `bug.yml` matching the [story](#story-body) and [bug](../team/handbook.md#bug-report) formats; `config.yml` disables blank issues.
- `.github/pull_request_template.md` (fields in the [handbook](../team/handbook.md#pull-requests)).
- `.github/copilot-instructions.md`: review focus for Copilot code review, ≤ 4,000 characters (only the beginning is read). Source: [handbook §6](../team/handbook.md#6-code-review).
- `.github/agents/developer.agent.md`, `qa.agent.md`, `devops.agent.md`: name, description, model (see [agentic practices §3](../team/agentic-practices.md#3-model-selection)) and a short body pointing to the role guide. No duplicated rules.
- `.github/dependabot.yml`: `github-actions`, `nuget`, `docker`; monthly, grouped (avoid PR noise inside the timebox).
- `scripts/pr-status.sh <pr>`: one call that prints required checks, whether Copilot has reviewed the **head commit**, and unresolved review threads (GraphQL `reviewThreads`). `gh pr checks --watch` waits for CI only, not for reviews; this script replaces several manual `gh` calls for every agent. Document it in `AGENTS.md`.

**Done when:** a test PR shows the required checks and an automatic Copilot review; direct push to `main` is rejected.

---

## B. Backlog agent: GitHub Project and stories (S0-5)

**Kickoff line:** `You are the backlog agent. Execute doc/plan/stage-1-briefs.md section B. Source of stories: doc/plan/roadmap.md §3. Report the summary table to the orchestrator.`

**Principle:** issues are the only context a developer agent receives besides `AGENTS.md` and its role guide. Each story must be understandable on its own and link to the exact specification/strategy sections — linking, not pasting.

**Authority:** the backlog agent creates and populates the Project, labels, milestones and issues once. After its report, only the orchestrator updates items (`Status`, `Actual`, new bugs).

### Steps
1. **Labels** (delete GitHub defaults first): `type:story`, `type:bug`, `type:chore`, `area:core`, `area:api`, `area:db`, `area:simulator`, `area:devops`, `area:tests`, `area:docs`, `risk:high` (domain algorithms, SQL concurrency), `blocked`, `stretch`.
2. **Milestones** `M0 Setup` … `M4 Release`; description = gate criteria from [roadmap §5](roadmap.md#5-time-budget-and-gates).
3. **Project** `Pigeon Racing Club — Season Results`, owned by `Proscrito`, linked to the repository.
   - Short description: *Agent-driven delivery of the pigeon racing results service (4-hour timebox).*
   - README: purpose, how to read the board, field meanings, links to the roadmap and handbook (≤ 20 lines).
   - Fields: `Status` (default Todo / In Progress / Done), `Priority` (P0 required, P1 cut-list candidate, P2 stretch), `Size` (S, M), `Estimate` (number, minutes), `Actual` (number, minutes, set by the orchestrator at Done), `Owner` (Orchestrator, DevOps, Dev A, Dev B, Dev C, QA). The phase is the built-in Milestone field.
   - Views: **Board** (by Status, grouped by Owner); **Roadmap** (table grouped by Milestone, sorted by Title; columns Status, Owner, Priority, Size, Estimate, Actual, Linked PRs); **Bugs** (`label:type:bug`). Built-in workflows: auto-add repository issues and PRs, item closed → Done, PR merged → Done.
   - If views or workflows cannot be created through the API, do not fight it: list the exact remaining UI steps in the report (prerequisite P5).
4. **Issues**: one per roadmap story, plus the two stretch items (P2, no milestone). Title `[S2-1] Clock reconciliation`. Labels: type, area, `risk:high` where applicable. Milestone by phase. Add to the project and set every field. Record dependencies as GitHub "blocked by" relationships.
5. **Verify** with a single `gh project item-list --format json` query: every item has Status, Priority, Size, Estimate, Owner, milestone, labels and at least three acceptance criteria. Report a table (ID, issue number, owner, estimate, blocked-by) and the open UI steps.

**Tool economy:** build the story data once (a table/JSON in the session files) and create everything with one script loop; fetch project and field IDs once. Do not re-read documents per issue.

### Story body

```markdown
## Story
As a <club member | race official | reviewer | team member>, I want <capability>, so that <outcome>.

## Context
Spec: <link to section> · Assumptions: <A-IDs> · Strategy: <section link> · Roadmap: <story ID>

## Acceptance criteria
- [ ] Given …, when …, then …   (3–7 items, each verifiable by a test or a command)

## Test notes
Layers: unit / invariant / integration / smoke. Key cases: …

## Scope
In: … · Out (explicit non-goals): …

## Expected areas
src/… , tests/…   (from the ownership map; signals conflicts early)

## Dependencies
Blocked by #…
```

Rules: acceptance criteria describe observable behavior, not implementation; reference assumptions by ID instead of restating them; non-goals are explicit (agents tend to add "robustness" features); the Definition of Done lives in the handbook and is not repeated.

---

## C. Orchestrator: assumptions register and work log (S0-6)

- Create `doc/assumptions.md`: table `ID | Assumption | Rationale | Source | Tests`, plus an empty **Decisions** table (`D01+`, date, decision, reason, story).
- The [review analysis](../tech-lead-test-assignment-review-analysis.md) has no IDs. Number its assumptions (§10) and the policies it asks to document (§3.1–§3.6) as A01–A30 so they match the ranges the strategy already cites: A01–A06 identity/ring replacement, A07–A14 clocks (A13 = withholding results that an unresolved arrival could precede), A15–A17 arrival selection/speed/ranking, A18–A21 ingestion/idempotency/conflicts, A22–A24 API contract (A23 = exact response shape), A25–A26 simulator namespace, A27–A30 remaining (timer-to-loft mapping, release boundary, race closure, acceptance semantics). Merge or split items to fit; never invent rules that the specification or analysis does not support.
- Mark the register **draft** and get the human's approval at G0. Domain stories must not start before approval.
- Create `doc/ai-work-log.md` with the structure from [agentic practices §7](../team/agentic-practices.md#7-metrics).
