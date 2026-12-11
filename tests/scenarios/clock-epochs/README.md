# Two clock epochs and a late reset

**Assumptions:** A07-A11, A14-A15, A19, A24, A28.

All corrected times below are UTC on 2026-06-02. At submission 2, the timer appears to be in its zero-offset epoch: CE-A arrives at `08:10`, speed `12000 / 10 = 1200`. Submission 3 delivers the earlier reset (`seq=2`), removing that result until calibration. The first reset epoch's check establishes `08:11 - 08:16 = -5 min`. CE-A's raw `08:03`, `08:05`, and `08:10` correct to `07:58`, `08:00`, and `08:05`; only the last qualifies. CE-B is after the check and its raw `08:25` corrects to `08:20`.

The second reset (`seq=10`) starts a separate epoch; the first check cannot calibrate CE-C. At submission 11 only CE-A and CE-B rank. The check received after the second race's arrival maps epoch raw `00:30` to `09:10`, so raw `00:05` and `00:20` correct to `08:45` and `09:00` respectively. The two races use the same calibration but select only their own arrival.

| Race | Rank | Ring | Corrected | Elapsed min | Speed (m/min) |
| --- | ---: | --- | --- | ---: | ---: |
| `clock-epochs` | 1 | CE-A | `08:05` | 5 | 12000 / 5 = 2400.00 |
| `clock-epochs` | 2 | CE-B | `08:20` | 20 | 12000 / 20 = 600.00 |
| `clock-epochs` | 3 | CE-C | `08:45` | 45 | 12000 / 45 = 266.666… → 266.67 |
| `clock-epochs-later` | 1 | CE-C | `09:00` | 5 | 6000 / 5 = 1200.00 |
