# Club race day

**Assumptions:** A07-A10, A14-A19, A22-A23, A25, A27-A29.

A short club race releases at `08:00:00.250Z` on 2026-06-06. North sends `SD-A`'s repeat entry before the race definition, retries it, then sends the earlier entry in a burst with other observations. South's history is delivered as check, arrival, reset after a period of silence; no real waiting is required to replay that delivery order. The late `SD-fast` to `SD-new` report links the arrival to the registered ring; the later reset is in a new epoch and does not invalidate South's finish. These are external fixture IDs, not a simulator namespace.

South's check maps raw `00:20:00.250` to `08:30:00.250Z`, so `00:05:00.250` corrects to `08:15:00.250Z`. All other clocks have offset zero. North's `07:59:59.999Z` and `08:00:00.250Z` entries fail the release boundary. `08:16:00.250Z` is a repeat entry; `SD-guest` is unregistered, and `SD-missing` has no observation.

| Rank | Ring | Corrected UTC | Elapsed min | Distance / elapsed = raw speed → returned |
| ---: | --- | --- | ---: | --- |
| 1 | SD-fast | `08:15:00.250` | 15 | 18000 / 15 = 1200 → 1200.00 |
| 2 | SD-mid | `08:10:30.850` | 10.51 | 10510.05255 / 10.51 = 1000.005 → 1000.01 |
| 3 | SD-Z | `08:10:30.850` | 10.51 | 10510.04204 / 10.51 = 1000.004 → 1000.00 |
| 4 | SD-A | `08:10:30.850` | 10.51 | 10510 / 10.51 = 1000 → 1000.00 |
| 5 | SD-a | `08:10:30.850` | 10.51 | 10510 / 10.51 = 1000 → 1000.00 |
| 6 | SD-late | `14:00:00.250` | 360 | 10510 / 360 = 29.1944… → 29.19 |

South arrives later but wins on speed. `SD-Z` outranks the two 1000 m/min birds despite displaying the same rounded number. The exact tie is ordinal (`A` before `a`), not entry or reverse-letter order. The midpoint rounds up under A17; the late finisher still ranks under A29.
