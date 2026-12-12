# Timer simulator

Run `dotnet run --project src/PigeonRacing.Simulator` from the repository root.
Set `API_BASE_URL` to the HTTP(S) origin for a different API; the default is
`http://localhost:18765`. The simulator waits for `/health/ready`, then sends
one JSON event per `POST /events`. It needs neither a database connection nor
the results endpoint.

The embedded [demo scenario](demo.jsonl) uses the `PR-DEMO-` prefix for all
race, ring, timer and loft IDs. Keep this prefix separate from external
scenarios; it is a simulator convention, not an API restriction (A25).
The replay includes pre-release, repeated and unregistered entries, an
identical duplicate, an out-of-order reset, a ring replacement reported late,
and a late clock check. Do not edit an already-delivered fact in place:
use fresh IDs for a different scenario (A26).

Events are paced 250 ms apart. A complete replay repeats after 30 seconds.
Transport failures, timeouts, HTTP 408/429 and 5xx retry the same bytes,
at most five attempts per burst with delays of 250, 500, 1000 and 1000 ms.
An exhausted burst pauses 30 seconds before resuming the same event. Other
non-2xx responses are logged and exit nonzero instead of being retried.

Once S2-5 is available, inspect the demo after `replay complete`:

```shell
curl http://localhost:18765/races/PR-DEMO-RACE-01/results
```

Expected:

```json
[{"ring":"PR-DEMO-RING-A","speed_m_per_min":1500.00},{"ring":"PR-DEMO-RING-B-OLD","speed_m_per_min":1200.00}]
```

Both first eligible entries are at 08:20 UTC (the clock check adds 8 h 10 min
to timer B's clock), 20 minutes after release. The loft distances are 30,000 m
and 24,000 m. Results use the ring the bird was registered under.

Verify delivery without API or storage (Python 3 standard library only):

```shell
dotnet build src/PigeonRacing.Simulator -c Release
python src/PigeonRacing.Simulator/verify_replay.py
```

The loopback checks exercise HTTP delivery, restart replay and retry behavior.
They do not verify persisted facts or the real results endpoint.
