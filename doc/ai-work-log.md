# AI work log

**Status: G4 passed and v1.0.0 was released on 2026-12-12.** Format follows [agentic practices section 7](team/agentic-practices.md#7-metrics); recovery follows [section 9](team/agentic-practices.md#9-recovery-playbook). GitHub issues, PRs and the Project remain the state of record.

## Recording rules

Estimates and Actual are wall-clock agent minutes including review/CI. `Unknown` means evidence was not supplied or observed, not zero. Only the orchestrator sets Project Actual at Done; do not derive it from issue timestamps or session age. The original kickoff and elapsed time remain unknown; the human subsequently approved a four-hour extension, conservatively ending 2026-12-12 at 07:16 UTC.

For each merged story, record its PR, role and actual model if known, estimate/actual, review rounds, observed CI reds and Copilot fixed/answered counts. Record false positives separately in Notes. Do not turn an unmerged draft or an empty CI list into a completed story or passing CI claim.

## Stories

| Story | PR | Owner / model | Est | Actual | Review rounds | CI reds | Copilot fixed/answered | Notes |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| [S0-5 / #5](https://github.com/Proscrito/PigeonRacing/issues/5) | Unknown | Backlog agent / Unknown | 30 | Unknown | Unknown | Unknown | Unknown | Issue closure verified at `2026-12-11T13:16:30Z`. Coordinator reports card Done, 25 existing cards preserved, and all Project UI steps complete. Closure is not evidence of a PR merge or measured Actual. |
| [S0-1 / #1](https://github.com/Proscrito/PigeonRacing/issues/1) | [#26](https://github.com/Proscrito/PigeonRacing/pull/26) | DevOps / Auto (underlying model not recorded) | 20 | Unknown | Unknown | Unknown | Unknown | Merged `2026-12-11T13:25:06Z` as `faf5fca379d3ad4dc765a285329bf9809eb293ec`. Copilot APPROVED exact head `1742b9ad222482d8b1eca425e0103bab6bd8732d`; zero unresolved threads. Coordinator inspected clean-clone Release build/test evidence. Actual is set by the orchestrator. |
| [S0-6 / #6](https://github.com/Proscrito/PigeonRacing/issues/6) | [#27](https://github.com/Proscrito/PigeonRacing/pull/27) | Orchestrator (documentation worker) / Auto (underlying model not recorded) | 15 | Unknown | Unknown | Unknown | Unknown | Merged `2026-12-11T13:29:56Z` as `2c594765a1757c1eb4f52686cffd1df309a1f941`, before the [final-head Copilot review](https://github.com/Proscrito/PigeonRacing/pull/27#pullrequestreview-6299480331) of `8f4017a0d18f54b3b6f4c766fe0f2565087c830f` arrived at `13:30:28Z`. Its one comment (S0-1 owner/estimate in this table) is addressed in this follow-up. |
| [S0-2 / #2](https://github.com/Proscrito/PigeonRacing/issues/2) | [#31](https://github.com/Proscrito/PigeonRacing/pull/31) | DevOps / Unknown | 30 | Unknown | Unknown | Unknown | Unknown | Merged. |
| [S0-3 / #3](https://github.com/Proscrito/PigeonRacing/issues/3) | [#37](https://github.com/Proscrito/PigeonRacing/pull/37) | DevOps / Unknown | 20 | Unknown | Unknown | Unknown | Unknown | Merged. |
| [S0-4 / #4](https://github.com/Proscrito/PigeonRacing/issues/4) | [#39](https://github.com/Proscrito/PigeonRacing/pull/39) | DevOps / Unknown | 20 | Unknown | Unknown | Unknown | Unknown | Merged. |
| [S1-1 / #7](https://github.com/Proscrito/PigeonRacing/issues/7) | [#29](https://github.com/Proscrito/PigeonRacing/pull/29) | Developer / Unknown | 30 | Unknown | Unknown | Unknown | Unknown | Merged. |
| [S1-2 / #8](https://github.com/Proscrito/PigeonRacing/issues/8) | [#30](https://github.com/Proscrito/PigeonRacing/pull/30) | QA / Unknown | 40 | Unknown | Unknown | Unknown | Unknown | Merged; orchestrator independently recomputed 14 snapshots. |
| [S1-3 / #9](https://github.com/Proscrito/PigeonRacing/issues/9) | [#38](https://github.com/Proscrito/PigeonRacing/pull/38) | Developer / Unknown | 30 | Unknown | Unknown | Unknown | Unknown | Merged. |
| [S2-1 / #10](https://github.com/Proscrito/PigeonRacing/issues/10) | [#34](https://github.com/Proscrito/PigeonRacing/pull/34) | Developer / Unknown | 45 | Unknown | Unknown | Unknown | Unknown | Merged. |
| [S2-2 / #11](https://github.com/Proscrito/PigeonRacing/issues/11) | [#33](https://github.com/Proscrito/PigeonRacing/pull/33) | Developer / Unknown | 20 | Unknown | Unknown | Unknown | Unknown | Merged. |
| [S2-3 / #12](https://github.com/Proscrito/PigeonRacing/issues/12) | [#35](https://github.com/Proscrito/PigeonRacing/pull/35) | Developer / Unknown | 40 | Unknown | Unknown | Unknown | Unknown | Merged. |
| [S2-4 / #13](https://github.com/Proscrito/PigeonRacing/issues/13) | [#42](https://github.com/Proscrito/PigeonRacing/pull/42) | Developer / Auto | 45 | Unknown | Unknown | Unknown | Unknown | Merged; [independent QA review](https://github.com/Proscrito/PigeonRacing/pull/42#pullrequestreview-6300531837) found no blockers. |
| [S2-5 / #14](https://github.com/Proscrito/PigeonRacing/issues/14) | [#43](https://github.com/Proscrito/PigeonRacing/pull/43) | Developer / Unknown | 25 | Unknown | Unknown | Unknown | Unknown | Merged after identity collision and encoded-route regressions were addressed. |
| [S2-6 / #15](https://github.com/Proscrito/PigeonRacing/issues/15) | [#36](https://github.com/Proscrito/PigeonRacing/pull/36) | Developer / Unknown | 40 | Unknown | Unknown | Unknown | Unknown | Merged; fresh database startup race tracked separately as [#44](https://github.com/Proscrito/PigeonRacing/issues/44). |
| [S2-7 / #16](https://github.com/Proscrito/PigeonRacing/issues/16) | [#32](https://github.com/Proscrito/PigeonRacing/pull/32) | QA / Unknown | 30 | Unknown | Unknown | Unknown | Unknown | Merged. |
| [S2-8 / #17](https://github.com/Proscrito/PigeonRacing/issues/17) | [#45](https://github.com/Proscrito/PigeonRacing/pull/45) | QA / Unknown | 20 | Unknown | Unknown | Unknown | Unknown | Merged. |
| [S3-1 / #18](https://github.com/Proscrito/PigeonRacing/issues/18) | [#47](https://github.com/Proscrito/PigeonRacing/pull/47) | QA / Auto | 20 | Unknown | Unknown | Unknown | Unknown | Merged; five golden fixtures exercised through HTTP. |
| [S3-2 / #19](https://github.com/Proscrito/PigeonRacing/issues/19) | [#48](https://github.com/Proscrito/PigeonRacing/pull/48) | DevOps / Auto | 25 | Unknown | Unknown | Unknown | Unknown | Merged; verifies results before and after restart and replay. |
| [S3-3 / #20](https://github.com/Proscrito/PigeonRacing/issues/20) | N/A | QA / Unknown | 20 | Unknown | N/A | N/A | N/A | [Exploratory evidence](https://github.com/Proscrito/PigeonRacing/issues/20/artifacts/1); no product bug reproduced. |
| [S4-1 / #21](https://github.com/Proscrito/PigeonRacing/issues/21) | [#50](https://github.com/Proscrito/PigeonRacing/pull/50) | Developer / Unknown | 25 | Unknown | Unknown | Unknown | Unknown | Merged reviewer README. |
| [S4-2 / #22](https://github.com/Proscrito/PigeonRacing/issues/22) | [#49](https://github.com/Proscrito/PigeonRacing/pull/49) | Orchestrator / Auto | 15 | Unknown | Unknown | Unknown | Unknown | Merged work-log reconciliation. |
| [S4-3 / #23](https://github.com/Proscrito/PigeonRacing/issues/23) | N/A | DevOps and QA / Unknown | 15 | Unknown | N/A | Unknown | N/A | [Verification evidence](https://github.com/Proscrito/PigeonRacing/issues/23/artifacts/1); release published after G4 approval. |

[Bug #44](https://github.com/Proscrito/PigeonRacing/issues/44), a fresh-database schema bootstrap race, was fixed by [#46](https://github.com/Proscrito/PigeonRacing/pull/46). Story and PR links above are the records for detailed review and verification; unknown review and timing values are not zero.

The planning documents are present on merged `origin/main` at `faeaa29da81bf9867597dfbabcf73160d70950ea` (`docs: merge Stage 1 planning documents`), verified by fetch and log. Their creation times, cost and review history are not reconstructed here.

## Gates

### G0 - passed 2026-12-11

**Done:** merged planning baseline verified; S0-1 merged via [#26](https://github.com/Proscrito/PigeonRacing/pull/26) with coordinator-inspected clean-clone Release build/test evidence; S0-5 issue closure verified and backlog/UI completion reported by the coordinator. Human approved the A01-A30 policies (D01); coordinator reviewed the register as a faithful mapping.

**Slip at G0:** Unknown. Original Stage 1 kickoff, elapsed time and disruption duration have not been established. The later human-approved extension is recorded under G3.

**Human chat approval (2026-12-11, relayed by the coordinator):** after the G0 explanation covering docs, backlog and assumptions, the human replied in chat: "Yeah, got it - just to approve here in chat. Yes - you can go on; I am fine with all of it. Went through the plan before it was merged". This approves the existing plan, backlog and source-document policies. A register that faithfully maps those policies needs no further human prompt; any new or conflicting interpretation still requires escalation. The human-approval criterion is satisfied.

**Decisions (Dxx):** [D01](assumptions.md#decisions) - 2026-12-11 human chat approval of plan, backlog and A01-A30 source policies; story S0-6.

**Metrics:** 30 human-approved assumptions with source/rationale/planned-test mapping; 0/30 verified by executed behavioral tests. Other metrics below remain Unknown unless separately evidenced.

**Corrections:** recover from GitHub state rather than retry backlog creation; preserve all existing cards; record the prior halt and monitoring limitation. Human approval (D01) and S0-1 merge/build are satisfied; S0-6 merged via [#27](https://github.com/Proscrito/PigeonRacing/pull/27), so G0 passed and Phase 1 started. Merge-checklist miss: #27 merged before its final-head Copilot review completed; that review's one comment was fixed in a follow-up PR.

### G1 and G2 - historical evidence

The foundation and Phase 2 stories are merged as linked above. Golden expectations received orchestrator review in [#30](https://github.com/Proscrito/PigeonRacing/pull/30); Core tests, ingestion and simulator evidence are linked from their PRs. Exact gate decision times and phase slip were not reconstructed.

### G3 - passed 2026-12-12

**Done:** [main CI at `6ad7a65`](https://github.com/Proscrito/PigeonRacing/actions/runs/48926772821) passed build and integration on amd64, and smoke on both amd64 and arm64. The [exploratory run](https://github.com/Proscrito/PigeonRacing/issues/20/artifacts/1) checked all five golden finals, nine checkpoints, replay, conflicts and persistence; its local run was amd64 with cached Docker layers. The open-issue snapshot contained no open bugs.

**Slip and metrics:** Project Actual values and critical-path slip remain Unknown; no 1.3x threshold can be calculated. CI's clean-clone job was skipped; exploratory clean-clone work is not the separate S4-3 release gate.

**Decisions and corrections:** the human approved a four-hour extension, conservatively ending at 07:16 UTC on 2026-12-12. Stretch stories were not approved and remain out of scope. The reviewer README was still a draft at G3; finalize it before S4-3. G4, release and tagging remain pending explicit human approval.

### G4 - passed 2026-12-12

**Done:** the reviewer README and work log were merged. Independent QA verified a clean clone on Windows amd64 and Docker Linux amd64; an isolated Compose test run passed 156 tests and persistence was checked before simulator replay. The [manual CI run](https://github.com/Proscrito/PigeonRacing/actions/runs/48930717495) passed clean-clone, build, integration and native amd64 and arm64 smoke on `ba725cbcab1e933ba3419ef648be4fea5eaeaf9e`.

**Decision:** the human explicitly approved release of that revision. [v1.0.0](https://github.com/Proscrito/PigeonRacing/releases/tag/v1.0.0) was published at the verified commit; this post-release documentation is not part of that tag.

**Gaps and metrics:** QA used an isolated equivalent instead of the literal `scripts/test.sh`, and did not locally test arm64, native external-PostgreSQL application launch or the README API fixture example. Details and environment are in the [S4-3 evidence](https://github.com/Proscrito/PigeonRacing/issues/23/artifacts/1). Actual effort and critical-path slip remain Unknown; stretch work was not approved.

## Metrics

| Metric | Evidence source | Current evidence / status | Decision supported |
| --- | --- | --- | --- |
| Actual vs estimate; critical-path slip | Project Estimate/Actual; roadmap | S0-5 estimate 30, S0-6 estimate 15; Actual/slip Unknown | Coordinator calibrates at a gate; no fabricated timings or new timebox. |
| Review rounds per PR | PR timeline | Unknown | More than two rounds triggers escalation, not repeated unbounded fixes. |
| CI first-pass rate and CI reds | `gh run list`, relevant run results | Aggregate rate and reds Unknown; [G3 main run](https://github.com/Proscrito/PigeonRacing/actions/runs/48926772821) passed integration and both smoke architectures | Local verification discipline and bootstrap merge evidence. |
| Copilot fixed / answered / false positive | PR review threads | Unknown | Review instruction tuning; coordinator requests review manually until S0-4 merges. Agent assessment is disabled. |
| Escaped defects by layer | `type:bug` issues | One observed startup bug [#44](https://github.com/Proscrito/PigeonRacing/issues/44) fixed by [#46](https://github.com/Proscrito/PigeonRacing/pull/46); a complete escaped-defect count is Unknown | QA focus and regression-test priorities. |
| Premium requests, tokens, tool calls per story | `session_store_sql`: session_usage/tool_executions | Unknown; not reconstructed from prose or command count | Investigate expensive loops only from measured evidence. |
| Blocked/idle agent time | Live session status, blocked label, incident timeline | Prior halt duration and cause Unknown | Detect missed handoffs and recover bounded work from persistent state. |
| Golden scenarios passing; assumptions with tests | Executed test reports and Assumption traits | G3 exploratory run: 5/5 finals and 9/9 checkpoints passed; full assumption traceability count Unknown | Maintain independent oracle and report only verified traceability. |

## Incidents

### Recovery observed 2026-12-11 - exact halt time and cause Unknown

**What happened:** the coordinator reports that a prior development halt left S0-5 open even though backlog work had been produced; the cause is unknown. The human requested a restart and periodic checks for disruption. No crash, tool outage or root cause is inferred.

**Impact:** orchestration state needed reconciliation and subsequent development could have remained halted without a handoff. Duration, blocked/idle minutes and impact on the original timebox are Unknown.

**Recovery:** coordinator reports S0-5 now closed and its card Done, all 25 existing cards preserved, all Project UI steps complete, and planning docs merged at `faeaa29da81bf9867597dfbabcf73160d70950ea`. This worker independently verified the merged baseline and issue #5 closure, but did not inspect or modify Project UI state. Work resumed with the bounded S0-6 documentation; human approval is now recorded (D01), and G0 must still pass before Phase 1.

**Prevention and limitation:** the coordinator reports a five-minute **same-session recovery automation** configured on the coordinating session. It requires **Copilot and the execution host to remain running**; it is not an external watchdog and cannot detect or repair an outage while either is stopped. Its configuration and execution were not inspected by this worker. Notifications remain the normal handoff path; the scheduled check is a recovery backstop, not a guarantee of uninterrupted development.

On restart or a missed report, the coordinator rebuilds state with Project items, PRs and live session status per the role guide; resume an existing issue/PR rather than recreate cards. If Copilot or the host was stopped, a human must restart it and the coordinator must reconcile persistent GitHub state. Do not infer success from idle status, repeat an uncertain mutation, assign invented Actual values or start Phase 1 without G0.

### Results work interrupted 2026-12-11/12

The S2-5 session stopped with a reported monthly quota error. The coordinator did not blindly restart it; work resumed later, and [#43](https://github.com/Proscrito/PigeonRacing/pull/43) was reviewed and merged. Duration and underlying quota details remain Unknown. The same-session check is still not an external watchdog.
