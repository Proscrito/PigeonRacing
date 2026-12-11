# Unresolved arrivals and safe exceptions

**Assumptions:** A07-A13, A15, A28.

Release is `08:00Z` on 2026-06-03; each distance is 12,000 m. The east timer's first reset epoch has no check. The second east epoch's two checks agree: `00:06` maps to `08:01Z` and `00:07` to `08:02Z`, so `00:03` and `00:15` correct to `07:58Z` and `08:10Z`.

| Ring | Selection and independent speed | Final rank |
| --- | --- | ---: |
| UA-cross | Before the spare timer's check, its `seq=91` is unresolved and cannot be ordered against west `seq=5` at `08:25Z`. The check maps spare `00:10` to `08:10Z`, hence `00:08` to `08:08Z`. Select that earlier arrival: `12000 / 8 = 1500.00`. | 1 |
| UA-before-release | Unresolved east `seq=12` is before east `seq=21` at `07:58Z`, so cannot qualify. Select `seq=24` at `08:10Z`: `12000 / 10 = 1200.00`. | 2 |
| UA-after | West `seq=4` is in the initial epoch at `08:20Z`; its unresolved later `seq=7` cannot precede it. `12000 / 20 = 600.00`. | 3 |
| UA-earlier | South's first two checks map `00:06` to `08:06Z` and `00:07` to `08:08Z`. They disagree: raw `00:03` would be `08:03Z` or `08:04Z`, so `seq=2` is unresolved. It precedes `seq=6` (raw `00:05`, five minutes before the new epoch's check at `08:20Z`, hence `08:15Z`). Withhold rather than report `12000 / 15`. | — |
| UA-initial-conflict | North's check implies `+1 min`, contradicting the initial offset of zero. Its raw `08:12` is unresolved, so no result. | — |
