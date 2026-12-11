# Worked calibration

**Assumptions:** A08-A11, A19, A22-A24, A27.

This is the [analysis §3.2 worked example](../../../doc/tech-lead-test-assignment-review-analysis.md#32-timer-clock-reconciliation--the-most-important-algorithm). After three submissions the known race has an unresolved arrival, so its result is `[]`. The check says raw `00:20` corresponds to `08:30Z` on race day. The arrival's raw `00:05` is 15 minutes earlier, so its corrected timestamp is `2026-06-01T08:15:00Z`. From `08:00Z` that is 15 minutes: `12000 / 15 = 800.00` m/min, rank 1. `RC-clock` need not match `RC-loft`.

The final result also applies if the timer events are submitted in sequence order `12, 11, 10` (the checkpoint applies only to file order). The season-day fixture includes this reverse delivery pattern in its canonical input.
