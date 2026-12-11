# Agentic practices

How the team of agents is composed, configured and kept efficient. For the orchestrator and the human lead; workers need only the sections their role guide links to.

## 1. Team composition

| Role | Count | Active | Why |
| --- | --- | --- | --- |
| Human lead | 1 | Gates G0 and G4, assumption/scope changes | Owns decisions that change the contract with the reviewer. |
| Orchestrator | 1 | Whole project | Follows the roadmap, starts agents, gates and merges. Writes no application code. |
| Developer | 2 + 1 elastic | Phase 1–3 (Dev C only in Phase 2) | Two lanes cover the critical path (Core) and the I/O path (API/DB). Dev C takes the independent stories S2-2 and S2-6 and is then shut down. |
| DevOps | 1 | Front-loaded (Phase 0), on call for CI, then S3-2/S4-3 | Setup determines the speed of every later loop. |
| QA | 1 | From Phase 1 | Writes the independent oracle before the code exists; not just a final tester. |
| Backlog agent | 1 (one-off) | Stage 1 only | Keeps planning bulk out of the orchestrator's context. |

**Why not more:** the Core is three tightly coupled pieces on one critical path; a third permanent developer adds contract churn and merge conflicts, not speed. The orchestrator's attention is the real bottleneck — keep **at most four workers running concurrently**. No architect (strategy + handbook), no dedicated reviewer agent (Copilot code review in the cloud), no separate PM (orchestrator + one-off backlog agent).

## 2. Agent setup

- **Sessions:** each worker runs in its own Copilot app session created by the orchestrator with `create_session` — `workspace_type: worktree` (isolated checkout, no file collisions), `mode: autopilot`, `notify_on_idle: once`, coordinated with the orchestrator.
- **Agent profiles:** `.github/agents/{developer,qa,devops}.agent.md` (created in S0-4) pin the model and point to the role guide. Kick off with `agent: developer` etc. Before S0-4 lands, use the default agent and name the role guide in the kickoff.
- **Session lifetime:** one fresh session per story (prevents context rot and stale assumptions). Review fixes for the same PR reuse that session — its context is valuable there. Exception: the DevOps bootstrap S0-1 → S0-4 runs in one session, one PR per story.
- **Permissions:** workers push their branch and open PRs. Only the orchestrator merges, updates Project items after Stage 1 and talks to the human. The backlog agent creates and populates the Project once in Stage 1. Only DevOps changes repository settings (S0-4).
- **Kickoff prompt:** short and link-based; template in the [orchestrator guide](roles/orchestrator.md#kickoff-template).
- **Optional:** the Copilot cloud coding agent (assign an issue to Copilot) suits isolated, low-risk stories, but needs `copilot-setup-steps.yml` for Docker and gives slower feedback. Not used by default.

## 3. Model selection

Principles:
1. Choose by **ambiguity and risk**, not by size. Domain reasoning (clock epochs, A13 withholding, idempotency under concurrency) gets the strongest model; well-specified plumbing gets a fast coding model.
2. **Diversify the oracle:** QA uses a different model family from the developers so errors are not correlated.
3. **Escalate, do not repeat:** after two failed attempts on the same problem, switch to a stronger model or reshape the task instead of retrying.
4. Cheap models for search/explore subagents and mechanical steps.

Defaults (model catalogue as of December 2026; revisit when it changes):

| Role / task | Model | Reasoning effort |
| --- | --- | --- |
| Orchestrator | `claude-opus-5.5` | high |
| Dev A — Core domain (critical path) | `claude-opus-5.5` | high |
| Dev B — API, SQL, endpoints | `claude-sonnet-5.5` | medium; high for S2-4 |
| Dev C — identity, simulator | `claude-sonnet-5.5` | medium |
| QA | `gpt-6.2-sol` | high |
| DevOps | `claude-sonnet-5.5` (alt. `gpt-5.3-codex`) | medium |
| Backlog agent | `claude-sonnet-5.5` | medium |
| Explore/search subagents | `claude-haiku-5.5` | low |
| Copilot code review | platform-managed | — |

## 4. Skills, plugins and MCP servers

| Who | Use | For |
| --- | --- | --- |
| All | `git-commit`, `conventional-branch`, `gh` skills | Commits, branch names, efficient `gh` usage |
| All | C# LSP, `search_code_subagent` | Symbol navigation instead of repeated grep |
| Dev | `csharp-xunit`, `csharp-async`, `dotnet-best-practices` | Tests, async correctness, idiomatic code |
| Dev B, DevOps | `postgresql-best-practices`, `sql-code-review` | Schema, locking, transactions |
| Dev, DevOps | MCP `microsoft-learn`, MCP `nuget` | Official docs; package versions and vulnerabilities |
| QA | `code-testing`, `run-tests`, `test-gap-analysis`, `assertion-quality`, `test-anti-patterns` | Writing and auditing tests |
| QA, Dev B | MCP `postgres-mcp` | Inspecting stored facts while debugging or exploring |
| DevOps | `msbuild` skill; `containers` and `repo-actions-hub` canvases | Build issues, container logs, CI runs |
| Orchestrator | `get_sessions_status`, `session_store_sql`, `publish_chat_update` | Monitoring, metrics, reporting to the human |

**Avoid:** the `ai-team-orchestration` plugin agents and the `git-workflow` skill (their own personas/branching models would compete with these documents), `test-engineer` pipelines and dynamic multi-agent workflows (overkill at this size), OpenAPI/Swagger scaffolding (not required).

## 5. Context: preserve, share, economize

| Layer | Content | Loaded |
| --- | --- | --- |
| L0 | `AGENTS.md`: commands, layout, ownership, hard rules, links | Automatically, every session |
| L1 | Own role guide | Once at session start |
| L2 | The issue (self-contained task) + linked *Notes for next agent* | Once at session start |
| L3 | Specification, strategy, assumptions, handbook sections | Only the sections the issue links to |

Rules:
1. **Link, don't paste.** Kickoff prompts are ≤ 10 lines; documents are referenced by path and section.
2. **Handoffs through artifacts, not chat:** PR *Notes for next agent*, issue comments for blockers, decisions in `doc/assumptions.md`. The next kickoff links the relevant PR.
3. **GitHub is the memory.** After a restart or context compaction the orchestrator rebuilds state with three reads: `gh project item-list`, `gh pr list`, `get_sessions_status`. Its session todo table mirrors only in-flight stories.
4. **No discovery work:** canonical commands come from `AGENTS.md`; the issue's *Expected areas* bound code search; LSP for symbols.
5. **Quiet tools:** `dotnet build -v q`, `gh … --json … --jq …`, `gh pr checks <n> --watch` once instead of polling, `scripts/pr-status.sh <n>` for checks + review + threads in one call, `gh run view --log-failed`. Batch independent reads in one turn.
6. **Messages only when actionable** (kickoff, blocker, done report, correction) — formats in the [handbook](handbook.md#11-communication).
7. **Persistent memory** (`store_memory`) only for verified durable conventions, never for task status.

## 6. Estimation

- Unit: wall-clock agent minutes **including** the review/CI loop. S ≤ 20, M ≤ 45; larger stories are split before they become Ready.
- Base size from the number of acceptance criteria and areas touched; one size up for `risk:high` or unfamiliar technology.
- Plan on the **critical path** with parallel lanes (roadmap §4), keep a small buffer and an explicit cut list.
- Calibrate at every gate: actual/estimate per lane. If the critical path runs above **1.3×**, apply the cut list immediately.
- Cost: premium requests and tool calls per story are recorded; outliers are investigated (usually a loop or a vague issue).

## 7. Metrics

Few metrics, each tied to a decision:

| Metric | Source | Acts on |
| --- | --- | --- |
| Actual vs estimate per story; critical-path slip | Project `Estimate`/`Actual` | Cut list, re-planning |
| Review rounds per PR (> 2 is a smell) | PR timeline | Issue clarity, self-check discipline |
| CI first-pass rate | `gh run list` | Local verification discipline |
| Copilot comments: fixed / answered / false positive | PR threads | Tuning `.github/copilot-instructions.md` |
| Escaped defects by layer | `type:bug` issues | Test gaps, QA focus |
| Premium requests, tokens, tool calls per story | `session_store_sql` (`session_usage`, `tool_executions`) | Cost, loop detection |
| Blocked/idle agent time | `get_sessions_status`, `blocked` label | Orchestration bottlenecks |
| Golden scenarios passing; assumptions with tests (of 30) | Test run, `Assumption` traits | Quality trend toward release |

`doc/ai-work-log.md` format:

```markdown
## Stories
| Story | PR | Owner / model | Est | Actual | Review rounds | CI reds | Copilot fixed/answered | Notes |

## Gates
### G1 — <clock time>
Done · Slip · Decisions (Dxx) · Metrics · Corrections

## Incidents
<time> — what happened · impact · recovery · prevention
```

## 8. Quality monitoring and correction

- **Independent oracle:** golden fixtures by QA, written before the code, with a different model family.
- **Traceability:** tests carry assumption IDs; QA reports coverage of A01–A30 at G2 and G3.
- **Scope drift:** Copilot review instructions flag unrequested features; the orchestrator compares the diff size and touched areas with the issue. Extra code is removed, not kept "because it is done".
- **Trust but verify:** a done report must cite the PR and CI; the orchestrator checks `gh pr checks` itself and reads the diff of `risk:high` PRs (clock epochs, A13, idempotency SQL).
- **End-to-end checks:** from G2 on, the orchestrator runs the reviewer scenario (Compose up + golden fixtures over HTTP) at every gate.
- **Correction loop:** finding → bug issue with reproduction → prioritized → fix with a regression test. If the **same kind of mistake happens twice**, fix the process: update `AGENTS.md`, the role guide or the Copilot review instructions, and record it in the work log.

## 9. Recovery playbook

| Situation | Detection | Action |
| --- | --- | --- |
| Agent loops or stalls | > 1.5× estimate; the same CI failure twice; tool-call spike | Interrupt; read the PR and last failure; narrow or split the task; restart in a fresh session with a handoff summary; escalate the model. |
| Agent goes off scope | Diff outside *Expected areas* or beyond the acceptance criteria | Ask to remove the extra parts; tighten the issue. |
| Session crashed or lost context | Idle without a report | New session: "continue PR #N for issue #M" — branch, PR and issue hold the state. |
| Orchestrator restarted or compacted | — | Rebuild state (§5 rule 3); gate history is in the work log. |
| Red `main` | CI on `main` | `git revert -m 1 <merge>` via PR first, reopen the issue, fix forward. |
| Conflict cascade | Several PRs conflict | Serialize merges along the critical path; later PRs rebase. |
| Specification ambiguity | Agent question | Orchestrator records `Dxx` if within scope, otherwise asks the human; the agent continues with the other criteria meanwhile (`blocked` label). |
| Disputed golden expectation | Developer claims a fixture is wrong | QA re-derives independently; the orchestrator decides and records `Dxx`. |
| Timebox slip | Gate check | Apply the cut list (roadmap §5). |
| Tool outage (CI, GitHub, sandbox) | Errors in several sessions | Continue with local verification; log the incident; re-run CI when available. |
