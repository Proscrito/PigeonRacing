# Roadmap

The orchestrator follows this document. It defines **what** is built, **in which order**, **by whom** and **when to stop**. How to run the loop is in the [orchestrator guide](../team/roles/orchestrator.md); team rules are in the [handbook](../team/handbook.md).

## 1. Goal and constraints

- Deliver the [mandatory requirements](../tech-lead-ai-driven-development-test-assignment.md#mandatory-requirements) and the exact protocol, correct under failures (retries, reordering, clock resets, ring replacement).
- Timebox: **4 hours wall clock** from the Stage 1 kickoff. When time is up, stop and document gaps.
- Keep the implementation simple; the process (issues, PRs, reviews, tests, logs) is the showcase. No features beyond the stories below without an explicit human decision.
- Commit history is never squashed (assignment rule): PRs are merged with **merge commits**.

## 2. Prerequisites (human, before or during Stage 1)

| ID | Prerequisite | Blocks | Fallback |
| --- | --- | --- | --- |
| P1 | Docker Desktop on **Linux containers** with the local `default` builder (containerd image store) — **done, verified 2026-12-11**: `docker run --platform linux/arm64 alpine uname -m` → `aarch64`; a `--platform linux/amd64,linux/arm64` buildx build succeeded and both variants ran; `mcr.microsoft.com/dotnet/runtime:10.0.16-noble` starts on arm64. Arm64 here is **QEMU emulation** (bundled with Docker Desktop), not native hardware — enough for local build and smoke checks; native arm64 evidence comes from CI (P4). | — | — |
| P2 | .NET SDK **10.0.405** installed — **done**. `global.json` pins it. | — | — |
| P3 | [Review analysis](../tech-lead-test-assignment-review-analysis.md) added — **done**. It lists assumptions without IDs; the A01–A30 numbering cited by the strategy is created in S0-6. | S1-2, all domain stories | — |
| P4 | Confirm that hosted `ubuntu-24.04-arm` runners are available for this **private** repository (S0-3 tries it; the first run answers the question). | S0-3 (arm64 job) | Run the arm64 smoke job under QEMU (`docker/setup-qemu-action`), the same emulation verified locally in P1, and label arm64 as *emulated* in the README; or make the repository public. |
| P5 | One-time UI step for what the API cannot do: Project views and built-in workflows (auto-add from repo, item closed → Done, PR merged → Done). The backlog agent lists exactly what remains. | S0-5 | Default table view; orchestrator moves cards manually. |

**Merge authority (confirmed):** The orchestrator merges implementation PRs after the [merge checklist](../team/roles/orchestrator.md#merge-checklist) passes, using the bootstrap rules below where applicable. This planning branch remains for human review; the G0 and G4 approvals still apply.

## 3. Phases, stories and owners

Estimates are wall-clock agent minutes **including** the review/CI loop. Sizes: S ≤ 20, M ≤ 45; anything larger is split. `Dev C` is an elastic slot (see [team composition](../team/agentic-practices.md#1-team-composition)). Story IDs appear in issue titles, e.g. `[S2-1] Clock reconciliation`.

### Phase 0 — Stage 1: setup (milestone `M0 Setup`)

| ID | Story | Owner | Size / est. | Depends on |
| --- | --- | --- | --- | --- |
| S0-1 | Solution scaffold: `.slnx`, projects, `global.json`, `Directory.Build.props`, central package management + lock files, health endpoint, `AGENTS.md` | DevOps | S / 20 | P2 |
| S0-2 | Containers: multi-stage Dockerfiles, `compose.yaml` (api, db, simulator stub), `compose.test.yaml` with test runner, readiness | DevOps | M / 30 | S0-1, P1 |
| S0-3 | CI workflow: build + unit tests, integration via Compose, Compose smoke, amd64/arm64 | DevOps | S / 20 | S0-2 |
| S0-4 | GitHub configuration: ruleset, merge settings, issue/PR templates, Copilot review instructions, agent profiles, Dependabot | DevOps | S / 20 | S0-3 (required checks) |
| S0-5 | Backlog: labels, milestones, GitHub Project (fields, views), one issue per story in this roadmap | Backlog agent | M / 30 | this roadmap |
| S0-6 | Assumptions register `doc/assumptions.md` (A01–A30, decisions D01+) | Orchestrator + human | S / 15 | P3 |

Stage 1 runs three lanes in parallel: **DevOps** (S0-1 → S0-4), **Backlog** (S0-5), **Orchestrator** (S0-6, setting up the work log). Detailed briefs: [stage-1-briefs.md](stage-1-briefs.md). Only S0-1 must finish before G0; S0-2 → S0-4 continue in parallel with Phase 1.

**Bootstrap rules** (until the pipeline exists): every change still goes through a PR. Until S0-3 merges, the orchestrator merges on the local verification evidence in the PR; until S0-4 merges, it requests the Copilot review manually.

### Phase 1 — Contracts and oracle (milestone `M1 Foundations`)

| ID | Story | Owner | Size / est. | Depends on |
| --- | --- | --- | --- | --- |
| S1-1 | Protocol contracts: event and result DTOs, validation, mapping to Core fact types | Dev A | M / 30 | S0-1 |
| S1-2 | Reference scenarios: event sets with independently calculated expected results (golden fixtures), one or more per assumption cluster | QA | M / 40 | S0-6 |
| S1-3 | Database schema and event store: tables, idempotent startup schema, readiness check | Dev B | M / 30 | S0-2 |

S1-1 freezes the shared contract. After it merges, contract changes need a note in the PR and an orchestrator heads-up to the other lanes.

### Phase 2 — Core build (milestone `M2 Core`)

| ID | Story | Owner | Size / est. | Depends on |
| --- | --- | --- | --- | --- |
| S2-1 | Clock reconciliation (A07–A14) | Dev A | M / 45 | S1-1 |
| S2-2 | Bird identity resolution from ring replacements (A01–A06) | Dev C (else Dev A) | S / 20 | S1-1 |
| S2-3 | Results calculation and ranking (A13, A15–A17) | Dev A | M / 40 | S2-1, S2-2 |
| S2-4 | `POST /events`: validation, idempotency (200 equal retry, 409 conflict), ring-chain guard | Dev B | M / 45 | S1-1, S1-3 |
| S2-5 | `GET /races/{race_id}/results`: consistent snapshot → Core → exact contract; 404 vs empty | Dev B | S / 25 | S2-3, S2-4 |
| S2-6 | Timer simulator: scenario replay, retries with backoff, demo race | Dev C (else Dev B after S2-4) | M / 40 | S1-1, S1-2 |
| S2-7 | Invariant tests: golden fixtures in seeded permutations with duplicates, at Core level | QA | M / 30 | S1-2; runs green after S2-3 |
| S2-8 | Ingestion integration tests (HTTP + PostgreSQL): every event type, 400, equal retry → 2xx, conflicting duplicate → 409, events before their race, concurrent ring replacements | QA | S / 20 | S2-4 |

### Phase 3 — Integration and hardening (milestone `M3 Hardening`)

| ID | Story | Owner | Size / est. | Depends on |
| --- | --- | --- | --- | --- |
| S3-1 | Results integration tests: golden fixtures over HTTP, 404 vs empty, read-after-write | QA | S / 20 | S2-5 |
| S3-2 | Compose smoke and persistence: `up` → results → `down` → `up` → identical results; both architectures | DevOps | S / 25 | S2-5, S2-6 |
| S3-3 | Exploratory reviewer-style run; bugs filed and triaged | QA | S / 20 | S2-8, S3-1, S3-2 |
| —    | Bug-fix buffer (bugs are separate issues, `type:bug`) | Devs | ~25 | S3-x |

### Phase 4 — Release (milestone `M4 Release`)

| ID | Story | Owner | Size / est. | Depends on |
| --- | --- | --- | --- | --- |
| S4-1 | README: what it does, run, test, demo race, architecture, decisions, known gaps | Dev B (orchestrator reviews) | S / 25 | S2-5 (drafted during Phase 3, finalized after G3) |
| S4-2 | Finalize AI work log, agent instructions and metrics summary | Orchestrator | S / 15 | M3 |
| S4-3 | Clean-clone verification on amd64 (and arm64 per P4), release tag `v1.0.0` | DevOps + QA | S / 15 | S4-1 |

**Stretch (label `stretch`, only with explicit human approval after G3):** timing diagnostics per timer (resets, unresolved calibrations); a read-only results page. Not planned by default.

## 4. Dependencies and parallel lanes

```mermaid
flowchart LR
  S01[S0-1 scaffold] --> S02[S0-2 containers] --> S03[S0-3 CI] --> S04[S0-4 GitHub config]
  S06[S0-6 assumptions] --> S12[S1-2 golden fixtures]
  S01 --> S11[S1-1 contracts]
  S02 --> S13[S1-3 schema]
  S11 --> S21[S2-1 clock] --> S23[S2-3 results]
  S11 --> S22[S2-2 identity] --> S23
  S11 --> S24[S2-4 POST events]
  S13 --> S24
  S23 --> S25[S2-5 GET results]
  S24 --> S25
  S11 --> S26[S2-6 simulator]
  S12 --> S26
  S12 --> S27[S2-7 invariants]
  S24 --> S28[S2-8 ingestion tests] --> S33
  S25 --> S31[S3-1 results tests] --> S33[S3-3 exploratory]
  S25 --> S32[S3-2 smoke] --> S33
  S26 --> S32
  S33 --> S4[S4 release]
```

| Lane | Phase 0 | Phase 1 | Phase 2 | Phase 3 | Phase 4 |
| --- | --- | --- | --- | --- | --- |
| Dev A (critical path) | — | S1-1 | S2-1 → S2-3 (+S2-2 if no Dev C) | bugs | bugs |
| Dev B | — | S1-3 | S2-4 → S2-5 (+S2-6 if no Dev C) | S4-1 draft, bugs | S4-1 final |
| Dev C (elastic) | — | — | S2-2, S2-6 | — | — |
| QA | — | S1-2 | S2-7, S2-8 | S3-1 → S3-3 | S4-3 |
| DevOps | S0-1 | S0-2 → S0-4 | support (CI health) | S3-2 | S4-3 |
| Orchestrator | S0-6, backlog review | gates, merges | gates, merges | triage | S4-2 |

**Gates are checkpoints, not barriers:** a story starts as soon as its blockers are merged. The exception is G0 — nothing beyond Stage 1 starts before the human's go.

**Critical path:** S0-1 (20) → S1-1 (30) → S2-1 (45) → S2-3 (40) → S2-5 (25) → S3-1 (20) → S3-3 (20) → S4-3 (15) ≈ **215 min**; the remaining ~25 minutes are the bug-fix buffer, with no slack beyond it. Everything else (S2-8, S4-1 draft, S4-2) runs beside the critical path, so the cut list below is part of the plan, not an afterthought.

## 5. Time budget and gates

| Clock (min) | Phase | Gate (exit criteria) |
| --- | --- | --- |
| 0–30 | 0 Setup | **G0:** human approved docs, backlog and assumptions; S0-1 merged and the solution builds. |
| 30–80 | 1 Foundations | **G1:** contracts, schema and golden fixtures merged; QA and orchestrator signed off the expected results; CI and ruleset active (S0-2 → S0-4). |
| 80–165 | 2 Core | **G2:** all Phase 2 stories merged; golden and invariant tests green at Core level; simulator posts events to the API. |
| 165–210 | 3 Hardening | **G3:** integration and smoke green (both architectures or documented); no open P0/P1 bugs. |
| 210–240 | 4 Release | **G4:** clean-clone verification passed; README and AI work log complete; human final go; tag. |

**Cut list when behind** (apply in order at the next gate, record in the work log): drop stretch → simulator to a single fixed scenario replay → exploratory run reduced to the reviewer scenario → bug buffer limited to P0 → arm64 documented as build-verified only → remaining gaps listed in the README. Correctness of the results endpoint is never cut.
