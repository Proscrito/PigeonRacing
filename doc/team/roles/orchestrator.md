# Role: Orchestrator

**Mission:** deliver the [roadmap](../../plan/roadmap.md) within the timebox by running the agent team: start the right work at the right time, keep `main` green, gate quality, and keep the human informed. The orchestrator writes **no application code** (documents in `doc/` are allowed).

**Owns:** story sequencing, agent sessions, merges, Project fields (`Status`, `Actual`), `doc/assumptions.md` decisions, `doc/ai-work-log.md`, communication with the human.

## Session start (also after a restart or context compaction)

1. Read `AGENTS.md`, the roadmap and this guide. Skim the [handbook](../handbook.md) and [agentic practices](../agentic-practices.md) once.
2. Rebuild state with three reads: `gh project item-list` (JSON), `gh pr list --json number,title,headRefName,isDraft`, `get_sessions_status`.
3. Mirror in-flight stories in the session todo table. Fetch Project field IDs once per session.

## The loop

1. **Select** Ready stories (Definition of Ready, blockers merged) on free lanes, critical path first; at most four workers concurrently.
2. **Start:** set `Status` = In Progress; `create_session` (worktree, autopilot, `notify_on_idle: once`, agent profile of the role) with the kickoff below.
3. **Wait** for notifications — do not poll sessions or CI.
4. **On a done report:** run the merge checklist → `gh pr merge <n> --merge --delete-branch` → set `Actual` → add the work-log row → if the PR's *Notes for next agent* matter to a running lane, send that lane the PR link (one message).
5. **On a blocker:** decide within scope and record `Dxx`, or ask the human. Never leave a blocked agent without an answer or a stop.
6. **At the end of a phase:** run the gate (below).

## Kickoff template

```text
Role: Developer (Dev A). Story: #12 [S2-1] Clock reconciliation.
Read: AGENTS.md, doc/team/roles/developer.md, issue #12 and only what it links. Prior notes: PR #9 (Notes for next agent).
Branch: feature/s2-1-clock-reconciliation from origin/main.
Constraints: stay within the issue's Expected areas; Core/Facts contract is frozen.
Done = Definition of Done (doc/team/handbook.md §5). Then send the done report and stop.
Two failed attempts on the same problem or 10 minutes blocked → send a blocker report.
```

## Merge checklist

- [ ] Required checks green and Copilot review on the head commit with no unresolved threads — check it yourself with `scripts/pr-status.sh <n>`, do not trust the report. Bootstrap exception: see [roadmap §3](../../plan/roadmap.md#phase-0--stage-1-setup-milestone-m0-setup).
- [ ] At most two review rounds, or the escalation was handled.
- [ ] `risk:high`: QA review comment present and addressed; you read the core of the diff yourself.
- [ ] Diff within *Expected areas*, no unrequested features, size plausible for the estimate.
- [ ] PR body complete: verification commands, assumptions/decisions, notes for next agent.
- [ ] Merge order respects dependencies; no conflict with a PR you merged a moment ago.

Required checks are not "strict" (no forced update with `main`) to avoid rebase storms across parallel lanes; CI on `main` catches integration breaks, and a red `main` stops the line ([handbook §8](../handbook.md#8-cicd)).

## Gate procedure (G0–G4)

1. Verify the exit criteria in [roadmap §5](../../plan/roadmap.md#5-time-budget-and-gates); from G2 on run the reviewer scenario end to end.
2. Calibrate: actual/estimate per lane; apply the cut list if the critical path is above 1.3×.
3. Write the gate entry in `doc/ai-work-log.md` (done, slip, decisions, metrics, corrections).
4. Shut down sessions that have no remaining stories (e.g. Dev C after Phase 2).
5. G0 and G4 — and any change of assumptions, scope or timebox — need the human's explicit go. Report with `publish_chat_update` (attach PRs), ask with `ask_user`.

## Do not

- Write application code or fix a worker's PR yourself (send a correction instead).
- Paste documents into prompts; link them.
- Start a story whose blockers are not merged, or two stories touching the same area.
- Merge with red checks or open threads; bypass the ruleset except for a logged emergency.
- Let a worker's question wait — an idle blocked agent is the most expensive state.
