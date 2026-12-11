**Test Assignment**

# Tech Lead (AI-driven development)

Homing pigeon club · up to 4 hours · AI agents

## The Task

There is a homing pigeon club in a village. The birds are transported to a release site and released simultaneously. Each bird flies home to its own pigeon loft. The distance from the release site to each loft is known. Flight time is measured from the moment of release to the bird's first entry into the loft after release. The bird with the highest speed wins: distance divided by flight time.

Club members argue about whose pigeon is the fastest, whose loft is cheating on timing, which bird is the most reliable and which keeps getting lost, and whether the weather has an impact.

Each loft is equipped with an electronic timer. It records every time a bird enters the loft and sends events. The club has no data. There are no real timers available to connect to the application.

Build an application that the club will use throughout the season. It calculates race results according to the protocol below. The rest is up to you: which other disputes to resolve, how the timer simulator behaves, what the application looks like, and what not to implement.

## Mandatory Requirements

1. `docker compose up` starts everything: the application, the database as a separate service, and a timer simulator that sends events to the application while it is running.
2. The application accepts events and returns race results according to the protocol below. The simulator sends events using the same protocol.
3. Data is stored in the database and persists after `docker compose down` followed by another `up`.
4. Everything runs on both amd64 and arm64 (Apple Silicon).
5. Everything runs locally using free images, without cloud accounts, API keys, or paid services.

## Protocol

During evaluation, we send our own scenario to your application and compare the results with known expected results.

**Events.** `POST /events`, one JSON event per request. A 2xx response means that the event has been accepted.

| `type` | Sender | Fields |
| --- | --- | --- |
| `race` | Club, before the start | `race_id`, `release_at`, `entries` (a list of `{ring, loft_id}`), `distances_m` (an object mapping `loft_id` to meters) |
| `arrival` | Timer | `timer_id`, `seq`, `race_id`, `ring`, `clock` |
| `power_on` | Timer, after a power outage | `timer_id`, `seq`, `clock` |
| `clock_check` | Timer, when the race official checks the clock | `timer_id`, `seq`, `clock`, `true_time` |
| `ring_replaced` | Bird owner | `old_ring`, `new_ring` |

**Facts.**

- Timestamps in events are expressed in ISO 8601 UTC, for example, `2026-06-01T07:12:30Z`. `clock` contains the time according to the timer's clock.
- After an error or a timeout, the sender retries the request, so the same event may arrive multiple times.
- Events arrive in arbitrary order. A timer may remain silent for several hours and then send everything at once.
- `seq` increases within each individual timer. The pair `timer_id` and `seq` is unique for each timer event.
- The timer records every entry of a bird into the loft: entries before and after release, repeated entries, and entries by birds that have not been registered for the race.
- The timer's clock runs at the correct rate. Before the first power outage, it shows the correct time.
- After a power outage, the clock resets and the timer sends `power_on`. Later, the race official checks the clock, and the timer sends `clock_check` with its own time and the correct time.
- A bird may lose its ring. In that case, a new ring is fitted, and the owner sends `ring_replaced`. The owner may send the event later or forget to send it altogether. Rings are not replaced during a race.
- `entries` contains the ring number under which the bird was registered for the race.

**Results.** `GET /races/{race_id}/results` returns the birds from `entries` that have completed the race, ordered from fastest to slowest: `[{"ring": "UA-26-0001", "speed_m_per_min": 1234.56}]`. `ring` contains the ring number from `entries`. `speed_m_per_min` contains the speed in meters per minute, rounded to two decimal places.

## Conditions

- Up to 4 hours of work. It is better to resolve one dispute well than to resolve several only partially. When the time is up, stop, even if something is unfinished, and document what is missing.
- Work with AI agents.
- The language, framework, database, and interface are your choice. Use what you would use at work and explain why.
- We do not answer questions. If any information is missing, decide for yourself and document your assumptions in the repository.
- The result remains yours and will not be used in our projects.

## What We Evaluate

Your decisions and the reasoning behind them, the correctness of the results in our scenario involving failures, your work with AI agents, and how easy it is to run and understand the result. We do not evaluate the interface design or the number of features.

## What to Submit

A link to a Git repository (GitHub, GitLab, or an archive containing the `.git` directory), along with your CV. Leave the commit history as it is, without squashing. Before submitting, clone the repository into a clean directory and verify that it runs.

The repository must be self-explanatory. The reviewer has 30 minutes and a clean machine with Docker. Within that time, they must be able to understand what the application does, run it and its tests, see why you made the decisions you did, and understand how you worked with AI agents. Leave the instructions for agents, tests, and verification scripts you used in the repository.

## What's Next

We respond to everyone within 3 business days. If we decide to proceed, we move on to the next stage, where we can discuss the result.
