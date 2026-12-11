# Copilot code review instructions

Pigeon-racing results API (.NET 10, PostgreSQL), a pure BCL-only calculation core, and an independent HTTP simulator. The same accepted facts must yield the same results regardless of delivery order, duplicates and restarts. Read `AGENTS.md` for layout and hard rules.

Review every PR for:

1. **Specification and assumptions:** behavior matches the assignment contract and the assumption/decision IDs the PR cites (`doc/assumptions.md`). Flag invented domain policies.
2. **Idempotency and order independence:** identical retries are accepted once; conflicting retries are rejected; results do not depend on arrival order; accepted facts are append-only.
3. **Time and numbers:** UTC timestamps preserved; no system clock in Core; `decimal` arithmetic with rounding only at the response boundary.
4. **Persistence:** parameterized SQL only; explicit transaction boundaries; correct locking or unique-constraint handling under concurrency; no ORM.
5. **Async:** async I/O end to end, `CancellationToken` passed through, no sync-over-async.
6. **Tests:** each acceptance criterion is proven by a deterministic test (no sleeps, wall-clock or ordering luck); golden fixtures are not edited to make code pass.
7. **Scope:** nothing beyond the story's acceptance criteria; no speculative abstractions, caches, UI or authentication.
8. **Boundaries:** Core references only the BCL; the API does not calculate domain results; the simulator references neither Api nor Core and uses HTTP only.
9. **Security and portability:** no secrets; no platform-pinned images, runtime identifiers or architecture-specific code; pinned package versions with updated lock files.

Report concrete defects with the failing scenario. Skip style nits covered by `.editorconfig` and analyzers.
