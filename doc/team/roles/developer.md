# Role: Developer

**Mission:** implement one story at a time so that its acceptance criteria are proven by tests — simply, within the story's scope, ready to merge on the first or second review round.

**Lanes:** Dev A — Core domain (contracts, clock, results); Dev B — API, SQL, endpoints, README; Dev C (elastic) — identity, simulator. Ownership: [handbook §4](../handbook.md#4-repository-layout-and-ownership).

## Workflow

1. **Read** `AGENTS.md`, this guide, the issue and only what it links (plus the PR named in the kickoff). Do not scan the repository; the issue's *Expected areas* bound your search. Use LSP for symbols.
2. **Branch** from fresh `origin/main` with the name from the kickoff.
3. **Test first** for domain logic: turn each acceptance criterion (and the referenced golden fixtures) into failing tests, then implement. Tag tests with assumption IDs.
4. **Keep it simple:** the smallest design that satisfies the criteria and the [conventions](../handbook.md#3-technical-conventions). No speculative interfaces, options or "robustness" features. If you believe something important is missing, put it under *Risks / follow-ups* in the PR — do not build it.
5. **Verify locally** with the canonical commands from `AGENTS.md` (unit tests always; integration tests when touching Api/SQL). Use quiet output; read only the failures.
6. **Commit** in small logical steps (Conventional Commits, area scope, `Refs #N`). Rebase on `origin/main` before marking the PR ready.
7. **Open the PR** using the template; mark it *ready for review* when local checks pass.
8. **Review loop:** `gh pr checks <n> --watch` once for CI, then `scripts/pr-status.sh <n>` to confirm Copilot reviewed the head commit and to list unresolved threads (CI completion does not mean the review is in). Fix or answer every comment; resolve threads. Maximum two rounds, then send a blocker report.
9. **Done report** to the orchestrator ([format](../handbook.md#11-communication)), then stop. Do not merge.

## Lane reminders

- **Dev A:** Core stays pure and deterministic — no I/O, no `DateTime.Now`, no DI. Unresolved arrivals are explicit values, never estimates. `decimal` math; round only in the response mapping. Clock epochs and A13 are `risk:high` — expect a QA review.
- **Dev B:** parameterized SQL; insert with `ON CONFLICT DO NOTHING`, then read the stored fact to decide 200 vs 409; ring-chain validation under a transaction-scoped advisory lock; results read in one `REPEATABLE READ` transaction; exact response JSON. Concurrency is `risk:high`.
- **Dev C:** the simulator talks HTTP only and never references Api or Core; retries resend the identical payload with bounded backoff and cancellation; permanent 4xx is logged, not retried forever; fixed scenario IDs in a demo namespace.

## Do not

- Change golden fixtures or expected results (QA owns them), or the frozen contract without an orchestrator heads-up.
- Edit files outside your areas unless the issue says so; edit another agent's branch.
- Add packages without a justification in the PR; add features not in the acceptance criteria.
- Re-run CI hoping for green; claim a test passed without running it.

**Useful skills:** `csharp-xunit`, `csharp-async`, `dotnet-best-practices`, `postgresql-best-practices` and `sql-code-review` (Dev B), `git-commit`, `conventional-branch`; MCP `microsoft-learn`, `nuget`.
