# Golden reference scenarios

These are independent oracles derived from the [assignment protocol](../../doc/tech-lead-ai-driven-development-test-assignment.md#protocol) and [approved assumptions (D01)](../../doc/assumptions.md), not from Core, the API, or the simulator. Each scenario README shows its timestamp, speed and ordering derivation.

| Scenario (also its primary `race_id`) | Assumptions exercised by the data |
| --- | --- |
| [reverse-calibration](reverse-calibration/README.md) | A08-A11, A19, A22-A24, A27 |
| [clock-epochs](clock-epochs/README.md) | A07-A11, A14-A15, A19, A24, A28 |
| [uncertain-arrivals](uncertain-arrivals/README.md) | A07-A13, A15, A28 |
| [ring-history](ring-history/README.md) | A01-A04, A06, A15, A18-A19, A23 |
| [season-day](season-day/README.md) | A07-A10, A14-A19, A22-A23, A25, A27-A29 |

`events.json` is an array for storage only. For HTTP, POST each array element separately to `/events` in file order, then GET `/races/{directory-name}/results` and compare against `expected.json`. For Core, supply the same facts (with retries representing one accepted fact), keyed by the same race ID. Compare the ordered array, exact keys, ordinal ring strings and numeric decimal values; JSON trailing zeroes are not significant.

Where present, `checkpoints.json` lists additional reads. `after_events` is the number of array elements submitted, counting retries; query the given `race_id` and compare with the named `expected_file` in that directory. Use a fresh fact set for each scenario. Later permutation tests should compare the final snapshot only, not checkpoints from a different delivery order.

The inputs cover valid replacement chains (A05), retries and late references (A18-A19), the wire contract (A21-A23), known empty results (A24), and an independent external dataset for coexistence/replay checks (A25-A26). They do not prove conflict or invalid-input responses (A05, A20-A21), unknown-race status (A24), simulator behavior (A25-A26), or durability/read-after-write (A30); those require the later ingestion, HTTP and Compose stories. No simulator prefix is defined here.
