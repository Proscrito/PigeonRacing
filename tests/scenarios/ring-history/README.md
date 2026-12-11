# Late ring history

**Assumptions:** A01-A04, A06, A15, A18-A19, A23.

Both timers are in their initial zero-offset epochs. Both races release at `08:00Z` on their respective dates. Notifications can be late; the inputs do not assert replacements during either race.

- At submission 6, `RH-C` is not linked to registered `RH-A` yet, even after the duplicate `RH-B → RH-C` notification. `RH-LOST` is not the case-distinct `Rh-Lost`; no link ever arrives. `RH-Y` at `08:20Z` stands alone at rank 1, `10000 / 20 = 500.00`.
- Submission 7 links the two registered rings `RH-X` and `RH-Y`, so neither can be chosen for that identity. The result is `[]`.
- Submission 8 completes `RH-A → RH-B → RH-C` in reverse notification order. `RH-C` at `08:15Z` now counts under `RH-A`, rank 1, `12000 / 15 = 800.00`. The next race registers `RH-C` itself and returns it at rank 1: `08:20Z`, `15000 / 20 = 750.00`. The later registration does not change the first race's output ring.
- `Rh-Lost` first has a matching arrival in the next race: `08:25Z`, `15000 / 25 = 600.00`, rank 2. That arrival cannot fill its missing result in the first race.
