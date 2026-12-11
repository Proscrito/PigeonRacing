# AI work log

**Status: Stage 1 recovery record; G0 passed 2026-12-11 (human approval D01, S0-1 merged, S0-6 merged via #27).** Format follows [agentic practices section 7](team/agentic-practices.md#7-metrics); recovery follows [section 9](team/agentic-practices.md#9-recovery-playbook). GitHub issues, PRs and the Project remain the state of record.

## Recording rules

Estimates and Actual are wall-clock agent minutes including review/CI. `Unknown` means evidence was not supplied or observed, not zero. Only the orchestrator sets Project Actual at Done; do not derive it from issue timestamps or session age. No new timebox or reconstructed kickoff/deadline is introduced by this recovery.

For each merged story, record its PR, role and actual model if known, estimate/actual, review rounds, observed CI reds and Copilot fixed/answered counts. Record false positives separately in Notes. Do not turn an unmerged draft or an empty CI list into a completed story or passing CI claim.

## Stories

| Story | PR | Owner / model | Est | Actual | Review rounds | CI reds | Copilot fixed/answered | Notes |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| [S0-5 / #5](https://github.com/Proscrito/PigeonRacing/issues/5) | Unknown | Backlog agent / Unknown | 30 | Unknown | Unknown | Unknown | Unknown | Issue closure verified at `2026-12-11T13:16:30Z`. Coordinator reports card Done, 25 existing cards preserved, and all Project UI steps complete. Closure is not evidence of a PR merge or measured Actual. |
| [S0-1 / #1](https://github.com/Proscrito/PigeonRacing/issues/1) | [#26](https://github.com/Proscrito/PigeonRacing/pull/26) | DevOps / Auto (underlying model not recorded) | 20 | Unknown | Unknown | Unknown | Unknown | Merged `2026-12-11T13:25:06Z` as `faf5fca379d3ad4dc765a285329bf9809eb293ec`. Copilot APPROVED exact head `1742b9ad222482d8b1eca425e0103bab6bd8732d`; zero unresolved threads. Coordinator inspected clean-clone Release build/test evidence. Actual is set by the orchestrator. |
| [S0-6 / #6](https://github.com/Proscrito/PigeonRacing/issues/6) | [#27](https://github.com/Proscrito/PigeonRacing/pull/27) | Orchestrator (documentation worker) / Auto (underlying model not recorded) | 15 | Unknown | Unknown | Unknown | Unknown | Merged `2026-12-11T13:29:56Z` as `2c594765a1757c1eb4f52686cffd1df309a1f941`, before the [final-head Copilot review](https://github.com/Proscrito/PigeonRacing/pull/27#pullrequestreview-6299480331) of `8f4017a0d18f54b3b6f4c766fe0f2565087c830f` arrived at `13:30:28Z`. Its one comment (S0-1 owner/estimate in this table) is addressed in this follow-up. |

The planning documents are present on merged `origin/main` at `faeaa29da81bf9867597dfbabcf73160d70950ea` (`docs: merge Stage 1 planning documents`), verified by fetch and log. Their creation times, cost and review history are not reconstructed here.

## Gates

### G0 - passed 2026-12-11

**Done:** merged planning baseline verified; S0-1 merged via [#26](https://github.com/Proscrito/PigeonRacing/pull/26) with coordinator-inspected clean-clone Release build/test evidence; S0-5 issue closure verified and backlog/UI completion reported by the coordinator. Human approved the A01-A30 policies (D01); coordinator reviewed the register as a faithful mapping.

**Slip:** Unknown. Original Stage 1 kickoff, elapsed time and disruption duration have not been established; do not reset or extend the four-hour timebox.

**Human chat approval (2026-12-11, relayed by the coordinator):** after the G0 explanation covering docs, backlog and assumptions, the human replied in chat: "Yeah, got it - just to approve here in chat. Yes - you can go on; I am fine with all of it. Went through the plan before it was merged". This approves the existing plan, backlog and source-document policies. A register that faithfully maps those policies needs no further human prompt; any new or conflicting interpretation still requires escalation. The human-approval criterion is satisfied.

**Decisions (Dxx):** [D01](assumptions.md#decisions) - 2026-12-11 human chat approval of plan, backlog and A01-A30 source policies; story S0-6.

**Metrics:** 30 human-approved assumptions with source/rationale/planned-test mapping; 0/30 verified by executed behavioral tests. Other metrics below remain Unknown unless separately evidenced.

**Corrections:** recover from GitHub state rather than retry backlog creation; preserve all existing cards; record the prior halt and monitoring limitation. Human approval (D01) and S0-1 merge/build are satisfied; S0-6 merged via [#27](https://github.com/Proscrito/PigeonRacing/pull/27), so G0 passed and Phase 1 started. Merge-checklist miss: #27 merged before its final-head Copilot review completed; that review's one comment was fixed in a follow-up PR.

## Metrics

| Metric | Evidence source | Current evidence / status | Decision supported |
| --- | --- | --- | --- |
| Actual vs estimate; critical-path slip | Project Estimate/Actual; roadmap | S0-5 estimate 30, S0-6 estimate 15; Actual/slip Unknown | Coordinator calibrates at a gate; no fabricated timings or new timebox. |
| Review rounds per PR | PR timeline | Unknown | More than two rounds triggers escalation, not repeated unbounded fixes. |
| CI first-pass rate and CI reds | `gh run list`, relevant run results | Unknown; no CI execution claimed by this documentation task | Local verification discipline and bootstrap merge evidence. |
| Copilot fixed / answered / false positive | PR review threads | Unknown | Review instruction tuning; coordinator requests review manually until S0-4 merges. Agent assessment is disabled. |
| Escaped defects by layer | `type:bug` issues | Unknown; recovery incident is not evidence of an application defect | QA focus and regression-test priorities. |
| Premium requests, tokens, tool calls per story | `session_store_sql`: session_usage/tool_executions | Unknown; not reconstructed from prose or command count | Investigate expensive loops only from measured evidence. |
| Blocked/idle agent time | Live session status, blocked label, incident timeline | Prior halt duration and cause Unknown | Detect missed handoffs and recover bounded work from persistent state. |
| Golden scenarios passing; assumptions with tests | Executed test reports and Assumption traits | No behavioral tests executed for S0-6; 0/30 verified. Tests cells are obligations, not passing evidence. | QA supplies an independent oracle after G0; report traceability at G2/G3. |

## Incidents

### Recovery observed 2026-12-11 - exact halt time and cause Unknown

**What happened:** the coordinator reports that a prior development halt left S0-5 open even though backlog work had been produced; the cause is unknown. The human requested a restart and periodic checks for disruption. No crash, tool outage or root cause is inferred.

**Impact:** orchestration state needed reconciliation and subsequent development could have remained halted without a handoff. Duration, blocked/idle minutes and impact on the original timebox are Unknown.

**Recovery:** coordinator reports S0-5 now closed and its card Done, all 25 existing cards preserved, all Project UI steps complete, and planning docs merged at `faeaa29da81bf9867597dfbabcf73160d70950ea`. This worker independently verified the merged baseline and issue #5 closure, but did not inspect or modify Project UI state. Work resumed with the bounded S0-6 documentation; human approval is now recorded (D01), and G0 must still pass before Phase 1.

**Prevention and limitation:** the coordinator reports a five-minute **same-session recovery automation** configured on the coordinating session. It requires **Copilot and the execution host to remain running**; it is not an external watchdog and cannot detect or repair an outage while either is stopped. Its configuration and execution were not inspected by this worker. Notifications remain the normal handoff path; the scheduled check is a recovery backstop, not a guarantee of uninterrupted development.

On restart or a missed report, the coordinator rebuilds state with Project items, PRs and live session status per the role guide; resume an existing issue/PR rather than recreate cards. If Copilot or the host was stopped, a human must restart it and the coordinator must reconcile persistent GitHub state. Do not infer success from idle status, repeat an uncertain mutation, assign invented Actual values or start Phase 1 without G0.
