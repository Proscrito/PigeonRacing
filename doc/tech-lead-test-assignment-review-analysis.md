# Tech Lead (AI-driven development) — Assignment Analysis

> **Purpose:** Identify likely reviewer expectations, hidden correctness scenarios, specification ambiguities, implementation risks, and priorities for the four-hour assignment.
>
> **Source:** `tech-lead-ai-driven-development-test-assignment.md` (English translation).
>
> **Status:** The assignment explicitly states broad evaluation categories, but does not disclose a scoring rubric or the reviewer’s test scenarios. The criteria, test cases, priorities, and proposed assumptions below are inferred recommendations, not additional employer requirements.

## 1. What the assignment is really testing

This is less a pigeon-racing application than a small event-processing and data-reconciliation system combined with a time-boxed demonstration of technical leadership and AI-assisted engineering.

The domain is deliberately simple, while the input data is deliberately unreliable. The central challenge is to calculate correct results from duplicated, delayed, out-of-order events, clocks that reset after power outages, and bird identifiers that can change between races.

The four-hour limit is part of the assessment. A reviewer is likely to be interested in how the candidate recognizes the essential complexity, controls scope, delegates work to AI agents, validates generated output, and delivers a coherent, reproducible solution rather than how many architectural patterns or features they can introduce.

### Explicit evaluation criteria

The assignment explicitly identifies:

- Decisions and the reasoning behind them.
- Correct results on the reviewer's scenario involving failures.
- Work with AI agents.
- Ease of running and understanding the solution.

It explicitly excludes UI design and the number of features from evaluation. The mandatory runtime and protocol requirements remain non-negotiable. The additional dispute-resolution functionality is discretionary in scope; a working race-results implementation is already the foundation for resolving the main dispute.

## 2. Suggested reviewer rubric

The following is a hypothetical scoring model useful for prioritizing work and performing a self-review. The percentages are illustrative, not disclosed by the employer.

| Evaluation area | Suggested weight | What a reviewer might look for |
| --- | ---: | --- |
| Protocol and result correctness | 40% | Accurate first arrivals, clock reconciliation, deduplication, arbitrary event ordering, ring changes, output contract |
| Architectural and engineering judgment | 20% | Appropriate complexity, clear domain logic, explicit assumptions, persistence, reliability, trade-offs |
| Testing and verification | 15% | Meaningful failure-oriented tests, end-to-end verification, deterministic fixtures, regression coverage |
| AI-driven development | 15% | Clear agent instructions, bounded delegation, review of generated work, evidence of verification and human decisions |
| Operational readiness and reviewability | 10% | One-command startup, persistence, architecture compatibility, clean clone, straightforward documentation and tests |

### Potential pass/fail gates

Even an otherwise impressive solution may fail evaluation if it violates an explicit mandatory requirement:

- `docker compose up` does not start the application, separate database service, and active simulator.
- The reviewer cannot send the specified event types to `POST /events` or retrieve the required JSON from `GET /races/{race_id}/results`.
- Data is lost after `docker compose down` followed by `up`.
- The stack requires paid services, external API keys, or cloud accounts.
- The images or build process are restricted to one CPU architecture.
- The core calculation produces incorrect results for the failure scenario.

The four-hour limit and AI-agent requirement should also be taken seriously. The reviewer needs to see the actual development history, not only the final product.

## 3. Correctness expectations and implementation caveats

### 3.1. Event ingestion, deduplication, and ordering

**Specified:** Events may be delivered multiple times and in arbitrary order. The pair `(timer_id, seq)` uniquely identifies a timer event, and `seq` increases within each timer.

**Likely expectations:**

- Duplicate deliveries must not alter the eventual result.
- Processing the same consistent set of events in different delivery orders should produce the same eventual results.
- A valid arrival can be received before the corresponding `race` event.
- A `power_on` or `clock_check` received late can invalidate or improve a previously calculated result.
- Sequence numbers are local to a timer, not globally unique or comparable across timers.

**Recommended approach:**

- Persist the accepted events and preserve their original timestamps and identifiers. Enforce a database-level unique key on `(timer_id, seq)` across all timer event types.
- Acknowledge an event with 2xx only after it has been durably accepted. Return a successful response for an exact duplicate, including retries following a lost response.
- Accept valid events even when their referenced race or calibration has not yet arrived. Missing dependencies are not necessarily invalid payloads.
- Do not use HTTP receipt time, database insertion order, or the timer's raw `clock` value as the chronological order across clock resets.
- Do not discard an event merely because its `seq` is lower than the largest sequence already received.
- Do not assume sequence numbers are contiguous: the specification guarantees increasing values, not an increment of exactly one. A gap is not proof of a missing event.

**Underspecified:** There are no event IDs for `race` and `ring_replaced`. Use `race_id` as the race's natural identity and `(old_ring, new_ring)` as the natural identity of an identical replacement assertion, assuming a consistent history and no reuse that makes the same pair represent distinct events. Document the treatment of conflicting race definitions, conflicting payloads with the same timer-event identity, and conflicting replacement assertions. A reasonable policy is to reject conflicts rather than silently overwrite accepted facts. The behavior of inconsistent data is not defined by the protocol.

### 3.2. Timer clock reconciliation — the most important algorithm

**Specified:** Timer clocks run at the correct rate. Before the first power outage they show correct time. Each outage resets the clock and produces a `power_on` event; a later `clock_check` supplies the timer's clock value and the correct time.

The straightforward interpretation is a piecewise constant offset, not a clock-drift estimation problem. A clock check calibrates the timer's current uninterrupted period, assuming that checking the clock does not itself modify it (the task does not describe such a modification).

For each timer, order events by `seq` and divide the timeline into clock epochs:

- Initial epoch: offset is zero.
- Every `power_on` begins a new epoch, including the `power_on` event itself.
- A `clock_check` within an epoch establishes `offset = true_time - clock`.
- An arrival in that epoch has `corrected_arrival = arrival.clock + offset`.

A calibration works both retrospectively and prospectively within its own epoch. It must never be applied across a reset.

#### Example

Race release: `2026-06-01T08:00:00Z`; distance: 12,000 m.

| `seq` | Type | Timer `clock` (UTC) | `true_time` (UTC) |
| ---: | --- | --- | --- |
| 10 | `power_on` | 1970-01-01 00:00:00 | — |
| 11 | `arrival` | 1970-01-01 00:05:00 | — |
| 12 | `clock_check` | 1970-01-01 00:20:00 | 2026-06-01 08:30:00 |

The arrival took place 15 minutes before the check, at 08:15 UTC. Its flight time is 15 minutes and its speed is **800.00 m/min**. The result must be correct even when events are delivered in the order 12, 11, 10.

#### Critical caveats

- Multiple outages create multiple independent epochs. The most recent calibration for a timer is not necessarily relevant to an earlier arrival.
- A `clock_check` received before its corresponding `power_on` cannot safely be interpreted solely on the basis of receipt order. Reconstruct epochs from the available sequence-ordered history and revise them as more events arrive.
- An uncalibrated post-reset epoch has no generally recoverable absolute clock offset. A reset event alone does not reveal when the power returned in real time. Never substitute server receipt time or the race release time for missing calibration.
- If a known unresolved arrival might be the bird's true first post-release entry, reporting a later confirmed arrival as definitive can be misleading. Document whether to withhold that bird's result conservatively, or return the best currently computable result and revise it later. Withholding is a defensible choice when the unknown arrival could affect the result.
- A missing or delayed `power_on` can make a timer history look valid temporarily. There is no watermark, completion marker, or guarantee that all earlier events have been delivered. Results are therefore provisional with respect to the events received so far.
- Multiple checks within one epoch should imply the same offset under the stated model. Conflicting offsets are outside the normal model; document the policy instead of averaging them without justification. Do not treat a `clock_check` as an implicit reset unless you explicitly decide to extend the protocol.

The endpoint has no specified uncertainty field. Keep its response shape unchanged; any diagnostic state can be documented or exposed separately if needed.

### 3.3. Arrival selection and speed calculation

**Specified:** A bird is eligible only if registered in `entries`, and its flight time ends at its first entry into its home loft after release.

Correct processing requires filtering by race and bird identity, correcting timestamps, discarding pre-release entries, then selecting the earliest valid post-release arrival rather than the first event received.

```text
flight_time_minutes = (corrected_arrival - release_at) / 60 seconds
speed_m_per_min     = distances_m[entry.loft_id] / flight_time_minutes
```

- Use the distance of the bird's registered loft for that particular race. The winner is the bird with the greatest speed, not necessarily the earliest arrival.
- Use fractional minutes; do not truncate flight duration to whole minutes or use integer division.
- Round speed to two decimal places at the API boundary. Sort by unrounded speed first; otherwise two slightly different speeds may become an artificial tie. Use a deterministic secondary key (e.g., registered ring number) for exact ties.
- Return the registered ring number from `entries`, even when another ring was used to resolve identity.
- Return only eligible birds with a computable result, once each. An existing race without any eligible results should return `[]`.
- Require `corrected_arrival > release_at`; an arrival exactly at release has zero flight duration and cannot produce a finite speed. Document this interpretation of “after release.”
- Define a rounding midpoint policy (e.g., round-half-away-from-zero or the language's documented default), because the assignment does not specify one. JSON numbers should remain numbers; trailing zeroes are presentation, not numeric precision.

### 3.4. The missing timer-to-loft relationship

This is a significant specification gap. `race.entries` contains `loft_id`, but `arrival` contains `timer_id`, not `loft_id`. There is no event that registers a timer or establishes its relationship to a loft.

The domain requires the first arrival at the bird's own loft, yet the protocol cannot generally determine whether an arbitrary timer is located at that loft.

Possible interpretations:

| Interpretation | Advantages | Risks |
| --- | --- | --- |
| Assume `timer_id == loft_id` | Can reject wrong-loft arrivals | The protocol never guarantees equal identifiers; potentially rejects valid reviewer inputs |
| Treat the timer as a clock source only; assume eligible arrivals originate at the correct loft | Works with arbitrary timer IDs and the supplied contract | Cannot detect wrong-loft arrivals |
| Maintain an explicit timer-to-loft registry | Models the real domain accurately | No specified registration mechanism or reviewer-provided mapping; introduces an unsupported prerequisite |

**Recommended for protocol compatibility:** Treat `timer_id` as a clock-source identifier and derive distance from the registered `loft_id`. Assume valid arrivals for an entered bird are reported from its own loft, unless the protocol is extended with an explicit mapping. Keep this limitation visible in the README. Do not require the reviewer to configure a registry or use simulator-specific IDs.

### 3.5. Ring replacement and bird identity

**Specified:** A ring can be replaced between races, a replacement event may be delayed or omitted, and `entries` retains the ring used when registering the bird. No replacements take place during a race.

**Likely expectations:**

- `old_ring -> new_ring` represents continuity of the same bird, not the creation of a second bird.
- A replacement notification received late can cause an unmatched arrival to become eligible.
- Repeated replacement notifications must not create additional birds.
- Replacement chains (A -> B -> C) may need transitive resolution even if the events arrive in reverse order.
- A replacement may have taken place after registration but before release. If so, the timer's ring and the registered ring can legitimately differ.
- Historical results must continue to display the original race-specific registered ring. Never rewrite old `entries` to the latest ring.

**Recommended approach:** Preserve replacement assertions and original event ring values. For consistent, non-reused ring IDs, resolve identity through a replacement graph or equivalent alias mapping. Use alias equivalence when associating arrivals with race entries, and recalculate when new replacement information arrives.

**Caveats and limitations:**

- There is no timestamp, race ID, or effective date on `ring_replaced`. It is impossible to reconstruct the exact ring-validity timeline from the specified events alone.
- The alias approach assumes ring identifiers are not reassigned to unrelated birds. Reuse, branching replacements, cycles, or two entries for the same inferred bird within a race are ambiguous or inconsistent inputs; document the supported domain and the conflict policy.
- An omitted replacement event may leave an arrival permanently unmatchable. Do not guess identity based on proximity of timestamps, loft, or ring number similarity.
- For valid histories, a late replacement may connect an arrival to an existing entry but should not rename its output ring. Exact ring matching alone is insufficient for every plausible valid history.
- Additional season-wide bird statistics should use resolved bird identity rather than raw ring values, and acknowledge incomplete replacement information.

### 3.6. Race lifecycle, validation, and API compatibility

The reviewer's scenario will call the documented endpoints directly. Treat the protocol as an external contract, not an example to redesign.

- Preserve the exact routes, event `type` values, snake_case field names, and response structure. Return a JSON array, not a wrapper object or a paginated result.
- Do not introduce mandatory authentication, extra fields, or manual setup absent from the protocol.
- Parse ISO 8601 UTC timestamps safely, with sufficient date range and precision to handle reset-clock timestamps. Use UTC throughout the calculation.
- Use an integer type for `seq` with sufficient range and an adequate numeric type for distances and speeds. The contract does not explicitly restrict distances to whole meters.
- Validate malformed JSON, missing required fields, invalid timestamps, and unusable distances with appropriate client errors. Avoid rejecting consistent but temporarily incomplete data.
- Document unspecified policies: unknown race response (e.g., 404), conflicting duplicate events, additional JSON fields, exact ties, and invalid or inconsistent inputs.
- No race-end event, deadline, or maximum flight time is defined. Do not impose an arbitrary cutoff or infer that a non-returning bird is permanently lost.
- No eventual-consistency delay is specified. The safest interpretation is that a successful POST makes the event available to a subsequent GET, with reconciliation performed synchronously or on demand. Avoid requiring the reviewer's script to sleep or poll an undocumented projection.

## 4. Architectural and engineering expectations

### 4.1. Prefer the simplest correct architecture

A modular application with a separate database and a simulator service is sufficient. The task does not require microservices, a message broker, a CQRS framework, a distributed event bus, or a full event-sourcing infrastructure.

A practical baseline:

```text
Reviewer / Simulator
        |
        | POST /events
        v
Application API ----> Durable event storage (database)
        |
        | GET /races/{race_id}/results
        v
Domain reconciliation and result calculation
        |
        v
JSON result
```

An append-oriented event store and deterministic read-time calculation are a strong option under this time constraint. Store timer events with an indexed unique identity, race definitions, and ring replacement assertions (whether in separate tables or a unified event table). Reconstruct clock epochs and resolve identities from relevant persisted facts when calculating results.

This makes late-event reconciliation explicit, avoids complicated projection invalidation, and allows the calculation to be exercised independently of HTTP and persistence. It is not necessary to implement a generalized event-sourcing platform.

### 4.2. Engineering quality signals

- Keep transport, persistence, and domain calculation sufficiently separated to make the core logic testable without a database.
- Use database uniqueness constraints and transactional writes rather than in-memory-only deduplication. Concurrent identical submissions should not cause duplicate records or spurious server errors.
- Read a consistent view of relevant facts where practical. A query should not combine unrelated snapshots in a way that creates a result from incompatible versions of the input.
- Avoid fetching the full season for every request if modest indexes and filtering can avoid it. When filtering timer data, retain calibration and reset events outside the requested race: clock epochs span races.
- A database failure should not be reported as successful event acceptance. Log failures and conflicts sufficiently for a reviewer to diagnose them.
- Make performance trade-offs explicit. Read-time reconciliation is reasonable at the stated club scale; cached projections or asynchronous materialization are possible future optimizations, not mandatory features.
- Use a familiar stack and explain the selection in terms of the problem, time budget, portability, and ease of testing. A small ASP.NET Core API with PostgreSQL is one reasonable option for a .NET-oriented candidate, but not a requirement.

## 5. Simulator expectations and isolation from reviewer data

The simulator is a mandatory running service, not simply a file containing seed data or a one-shot script. It must submit events through the same HTTP API as external timers and operate while the application runs.

A strong simulator should be both useful for a demonstration and predictable during evaluation:

- Create race definitions and generate realistic entries, distances, timestamps, arrivals, and optionally failures.
- Include deterministic or seeded examples of duplicate delivery, delayed events, clock resets, and later calibration. A small understandable scenario is preferable to uncontrolled random noise.
- Separate simulator race IDs, ring IDs, and timer IDs from externally supplied ones using a clear demo namespace. Timer collisions could affect clock correction even when race IDs differ. Ring collisions could affect identity resolution across races.
- Do not clear tables, reseed destructively, or overwrite external races on restart. Avoid reusing timer sequence identities for different payloads after restarting the simulator.
- Handle application startup races and transient HTTP failures using retries with a reasonable delay. Retry the same logical event, not a newly generated event with a different sequence number.
- Throttle generation to avoid consuming resources or producing excessively large logs during the review.
- Optionally provide an explicitly documented way to stop the simulator for isolated tests; it should remain enabled under the default `docker compose up` command.

The reviewer should be able to inspect an example race quickly, but automated correctness tests should not depend on the simulator's random behavior or real-time timing.

## 6. Suggested correctness and verification test matrix

The following are proposed tests, not known hidden reviewer fixtures. Favor table-driven cases and a small number of meaningful end-to-end tests over a large count of trivial unit tests.

| Priority | Scenario | Expected behavior |
| --- | --- | --- |
| P0 | Ordinary race with several birds and loft distances | Correct speed and descending speed order; earliest arrival is not necessarily the winner |
| P0 | Several entries by one bird, including pre-release and repeated post-release entries | Exactly one result based on earliest valid post-release entry |
| P0 | Unregistered bird or bird registered only in another race | Excluded |
| P0 | Arrival exactly at release | No division by zero; excluded under the proposed boundary policy |
| P0 | Exact duplicate timer event; concurrent duplicate delivery | Accepted idempotently; no duplicate records/results |
| P0 | Two timers with the same `seq` | Both events accepted independently |
| P0 | Arrival arrives before race definition | Stored and included once the race is known |
| P0 | Arrival after reset; calibration received later | Corrected flight time after calibration; no fabricated absolute time beforehand |
| P0 | `clock_check`, arrival, and `power_on` delivered in reverse order | Correct final reconstruction by `seq` |
| P0 | Two resets with different offsets; calibration between them | Each calibration affects only its own epoch |
| P0 | Corrected arrival falls before release, despite misleading raw timer timestamp | Excluded; earliest remaining valid arrival selected |
| P0 | Ring replacement received after arrival, including a chain in reverse order | Identity reconciled; original registered ring returned |
| P0 | Same consistent event set delivered in multiple permutations | Identical final results; include resets, duplicates, multiple timers and replacements |
| P0 | Fractional-minute duration, differing distances, speeds close enough to round equally | Correct arithmetic and ordering by actual speed |
| P0 | Events submitted through HTTP and queried immediately after successful POST | Correct protocol shape and current computable results, no undocumented delay |
| P0 | Compose down/up with previously accepted external events | Same results after restart |
| P0 | Default Compose startup and simulator activity | All required services healthy; simulator uses the API |
| P1 | Uncalibrated earlier arrival and a later confirmed arrival | Behavior matches documented uncertainty policy |
| P1 | Missing ring replacement or no arrival | No invented identity or completion |
| P1 | Multiple races sharing a timer; calibration belongs to a period spanning races | Correct race isolation with shared timer history |
| P1 | Sequence gap, conflicting duplicate, conflicting calibration, inconsistent alias graph | Behavior follows documented assumptions; no silent corruption |
| P1 | Empty race results, unknown race, malformed payloads | Documented HTTP responses and correct JSON shape |
| P1 | Simulator restarts while reviewer data exists | No destructive initialization, identifier collisions, or corruption |
| P1 | Clean-clone build and both CPU architectures | Verified where infrastructure permits; limitations reported accurately |

**P0** means highest implementation/verification priority; **P1** means useful hardening if time allows. The amd64/arm64 requirement remains mandatory regardless of the practical ability to test on both physical architectures.

A particularly valuable test technique is a permutation-invariance test: use a deterministic fixture with known correct results, shuffle delivery order with a fixed seed, inject exact retries, and assert the same final output. Use independent expected values rather than calculating the expected result with the production algorithm.

## 7. Optional business functionality — what to implement and what to avoid

The assignment mentions several disputes, but the protocol does not supply enough information to resolve all of them reliably.

| Dispute | Feasibility with provided data | Recommendation |
| --- | --- | --- |
| Whose pigeon is fastest? | High: core race-results functionality | Mandatory foundation; get this right first |
| Which bird is most reliable? | Partial: registered entries and observed completions are available | Optional completion-ratio or participation summary, clearly labeled provisional |
| Which bird keeps getting lost? | Limited: non-arrival may mean delay, missing events, missing calibration, or unresolved identity | Do not label birds as lost without a defined deadline and reliable completeness information |
| Which loft cheats on timing? | Limited: resets and clock offsets are observable, but intent is not | Optional calibration/anomaly diagnostics; never claim evidence of cheating solely from an offset |
| Does weather affect performance? | Unsupported: no weather observations, release coordinates, or weather fields in the protocol | Explicitly out of scope; do not invent data or require a paid/external integration |

If time permits, the best additional feature is likely a small diagnostic view or endpoint for timing anomalies and unresolved arrivals. It reinforces the core problem and helps explain why results may be incomplete. A season reliability summary is another reasonable option, but only with clearly defined denominators, identity resolution, and provisional status. Neither should displace protocol correctness or mandatory verification.

## 8. Demonstrating AI-driven development

This is a Tech Lead role explicitly focused on AI-driven development. The final repository should make the use of AI agents inspectable rather than merely claim that AI was used.

### 8.1. Likely reviewer expectations

- Translate the assignment into explicit acceptance criteria, invariants, assumptions, and a bounded plan before delegating substantial implementation.
- Give agents clear tasks, constraints, definition of done, and instructions to preserve the exact protocol.
- Delegate appropriately: for example, core reconciliation, simulator/Compose infrastructure, or independent adversarial test design. Keep the candidate responsible for the architectural decisions and integration.
- Prevent agents from expanding scope, introducing unnecessary frameworks, silently inventing requirements, or making incompatible edits to shared contracts.
- Review generated code and validate it through tests, especially around the clock-epoch algorithm and ring resolution. An agent's assertion of correctness is not evidence of correctness.
- Retain the actual unsquashed commit history. Small understandable commits help reviewers follow decisions and corrections; do not manufacture a history retrospectively to imply an agent workflow that did not occur.

### 8.2. Useful repository evidence

| Artifact | Suggested purpose |
| --- | --- |
| `AGENTS.md` or equivalent actual instruction files | Architecture boundaries, protocol invariants, coding rules, test commands, scope and agent responsibilities |
| `README.md` | Quick start, demo, tests, API examples, short rationale, assumptions and limitations |
| `docs/ai-workflow.md` (or README section) | Agents used, meaningful delegated tasks, review decisions, rejected suggestions, verification performed |
| Tests and verification scripts | Reproducible evidence that generated and human-authored code satisfies requirements |
| Unsquashed Git history | Actual incremental development and integration history |

Preserve the instructions and verification artifacts actually used, as the assignment requests. A concise record of meaningful agent interactions is more useful than dumping enormous chat transcripts. Full transcripts are not explicitly required. Do not commit secrets, credentials, or private agent configuration. Do not invent AI activity or claim tests were run when they were not.

The application itself is not required to contain an AI feature. The AI requirement concerns the development process; the runtime must work locally without API keys or paid services.

## 9. Docker, portability, and reviewer experience

### Operational checklist

- `docker compose up` builds or starts the complete solution from a clean checkout with no host SDK, database installation, API keys, or undocumented environment setup.
- Use maintained base/database images that support both `linux/amd64` and `linux/arm64`. Avoid hard-coded `platform: linux/amd64`, architecture-specific binaries, or incompatible native dependencies.
- Configure a persistent named volume or equivalent durable database storage. The assignment requires persistence across `down` and `up`, not across explicit volume deletion with `down -v`.
- Initialize the schema automatically and non-destructively. Startup and restarts should not depend on manual migration commands or arbitrary sleeps.
- Use health checks or connection retries to handle database readiness; ensure the simulator tolerates API startup delays.
- Publish the application's HTTP port to the host and document its base URL. Use Compose service names for internal connections.
- Provide a straightforward Docker-based test command. Reviewers should not need to install a language SDK just to execute tests. Avoid coupling test execution to nondeterministic demo state.
- Run a genuine clean-clone verification before submitting. Verify the default command, a known API scenario, the tests, and persistence after restart.
- Inspect image platform support and build for both targets where feasible. Distinguish multi-architecture image availability, successful builds, emulated execution, and actual native execution. Report what was verified and what was not.

### Design the README for a 30-minute reviewer

Suggested reviewer journey (illustrative):

| Time | Reviewer activity |
| --- | --- |
| 0–5 min | Read scope and quick start; start the stack |
| 5–10 min | Inspect a simulator-generated race and submit a small known fixture |
| 10–18 min | Run automated tests and inspect failure-scenario evidence |
| 18–25 min | Review architecture, key algorithms, assumptions, trade-offs, and AI workflow |
| 25–30 min | Inspect commit history, limitations, and any remaining questions |

Document the happy path first. Give concrete, copyable commands for startup, results retrieval, tests, and restart verification. Include an example race ID that is stable or discoverable. A small architecture diagram and a worked clock-correction example are more useful than a long generic architectural essay.

## 10. Proposed assumptions to make explicit

The specification instructs candidates to decide missing details themselves and document assumptions. The following register captures consequential decisions. These are proposed defaults, not facts guaranteed by the assignment.

| Ambiguity | Proposed assumption / decision |
| --- | --- |
| Timer-to-loft mapping | Timer IDs identify clocks; matching bird arrivals are assumed to be reported at their home loft. No equality constraint between timer and loft IDs. |
| Clock behavior | A check observes the clock without adjusting it; one constant offset per uninterrupted epoch. |
| Uncalibrated epochs | Do not fabricate timestamps. Omit results that cannot be established reliably under the selected uncertainty policy; recompute when new facts arrive. |
| Late or missing timer events | No global completion guarantee; output reflects available facts and can change after further events. |
| Sequence numbers | Strictly increasing per timer, not necessarily contiguous. No cross-timer order implied. |
| Replacement identity | Ring IDs are stable, globally unambiguous identifiers that are not reused for unrelated birds; consistent replacement links establish identity equivalence. |
| Replacement timing | Effective dates cannot be reconstructed; preserve historical entry ring numbers and use consistent alias relationships for matching. |
| Non-timer duplicates | Identical race definitions and replacement assertions are idempotent by natural identity. |
| Conflicting facts | Reject detectable identity conflicts; define a conservative, visible policy for inconsistent calibration or alias histories. Do not silently overwrite. |
| Release boundary | Strictly positive flight duration required. |
| Race closure | No implicit deadline or permanently lost status. |
| Ranking and rounding | Rank by unrounded speed; round only the returned value to two decimals; document midpoint and tie behavior. |
| Race lookup | Existing race with no eligible results returns `[]`; unknown race returns 404 (proposed). |
| Acceptance semantics | Successful POST means durably accepted; subsequent GET observes the accepted facts without requiring a client-side delay. |

Avoid turning these assumptions into unnecessarily restrictive validation rules. The reviewer may use arbitrary identifiers, timestamps, event sequences, and delivery permutations consistent with the published contract.

## 11. Four-hour implementation strategy

The most valuable Tech Lead signal is deliberate prioritization and control of the critical path. A suggested allocation:

| Elapsed time | Activity | Expected outcome |
| --- | --- | --- |
| 00:00–00:20 | Analyze protocol, write assumptions and agent instructions, define test fixtures and architecture | Clear scope and shared contract |
| 00:20–01:40 | Implement event ingestion, persistence, reconciliation, and results; delegate infrastructure/test work where practical | Working core with failure-oriented tests |
| 01:40–02:20 | Integrate Compose, database initialization, simulator, and HTTP tests | Complete mandatory runtime stack |
| 02:20–03:00 | Adversarial testing and correction: permutations, outages, duplicates, identity chains, persistence | Strong evidence of correctness |
| 03:00–03:20 | Optional diagnostic feature only if the mandatory path is green; otherwise harden core | Controlled scope |
| 03:20–04:00 | Final documentation, AI-workflow record, clean-clone verification, portability checks, explicit limitations | Review-ready repository |

Parallel agent work may help, but the integration and verification budget must be protected. The time allocations are suggestions; cut optional work immediately if mandatory functionality is at risk. Stop at four hours and document incomplete items as instructed.

## 12. Final self-review before submission

- [ ] All five mandatory requirements are satisfied, or any incomplete verification is explicitly disclosed.
- [ ] Exact API routes, event fields, and result JSON are compatible with the published protocol.
- [ ] The result depends on event facts and timer sequence order, not delivery order.
- [ ] Duplicates, delayed events, repeated arrivals, pre-release arrivals, and independent timer clock epochs are handled.
- [ ] Late ring replacements and replacement chains are handled under documented identity assumptions; output retains the registered ring.
- [ ] Unknown data is not fabricated, and uncertainty/ambiguities are documented.
- [ ] Simulator runs by default, submits through HTTP, and cannot interfere with reviewer data under the documented namespace assumptions.
- [ ] Tests assert independently calculated expected results and cover meaningful failure combinations.
- [ ] Persistence has been checked across Compose down/up; clean-clone startup and test instructions actually work.
- [ ] Multi-architecture support has been checked as far as possible, with the precise verification status recorded.
- [ ] Actual agent instructions, verification artifacts, and unsquashed commit history are present.
- [ ] README allows a reviewer with only Docker and 30 minutes to understand, run, test, and assess the solution.
- [ ] Scope, trade-offs, missing functionality, and known limitations are explicit; no unverified claims are presented as established facts.

## Conclusion

The strongest submission is likely a small, reliable event-processing application that gets temporal reconstruction and identity reconciliation right, behaves deterministically under retries and out-of-order delivery, and demonstrates a disciplined AI-assisted engineering process.

The most important design principle is to treat incoming events as durable facts and race results as a derivation that can change when additional facts become available. The most important leadership principle is to protect the four-hour budget by solving the specified correctness problem first, documenting unavoidable ambiguities, and leaving a reviewer with reproducible evidence rather than architectural promises.
