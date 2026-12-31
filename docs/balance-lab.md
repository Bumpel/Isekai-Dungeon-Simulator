# The balance laboratory

A task for somebody with a computer that has nothing else to do: simulate many worlds for a long time, and say which numbers are wrong.

**Start:** branch `night-work` (`main` is the older release). .NET 10 SDK, nothing else: the simulation in `Sim/` and the runner in `SimRunner/` need no Godot. Read `README.md`, `MODDING.md` and `docs/playtest-data.md` first.

`SimRunner run --world dungeon --seeds 1-8 --years 10 --jobs 4 --kinds Many --newcomers yes` simulates worlds without a window. `SimRunner test <part>` runs tests: core stories god town depth places journeys balance rules inn faith.

1. At least 24 seeds of the world `dungeon` for 12 years (a year has 40 days, a day 600 ticks) with the rules of a normal new game (`WorldRules.Usual`), and 8 seeds for 25 years. If the runner does not print enough, add `SimRunner/LabReport.cs` with a command `lab` that writes one line per world and year.
2. Measure: creatures by lineage and tier, what died out and why, highest levels; adventurers, ranks, gold, fallen; the town (level, homes, citizens, `StoreysBuilt`, `Town.Chest`, `Town.Gold`, prosperity), mayors and laws, class buildings, rival houses (`HouseFeuds`), revivals (`CalledBack`, `NotAnswered`, `NotPaid`, `CarriedToTown`), trades and provisions, second hearts (`RivalsRisen`); every evolution, class, unique skill, place and law that never appeared anywhere; how long each year takes.
3. Goals: no town is empty or still a hamlet after 12 years; most are a city after 8 to 12 years, a few a great city after 20; no lineage holds more than about 35 percent of all monsters for years; 60 percent of the first lineages are still there after 12 years; `Town.Gold` does not grow without limit; several revivals per decade, and the graveyard still fills; no law is made in every world; no year takes more than twice as long as the second.
4. Write `docs/balance-report.md`: short tables, findings by importance, and for each the file and the number to change. Where the data are clear, change the number (only `data/` and constants in `Sim/`), one commit per topic, before and after with the same seeds. No new content, no renaming, no pictures, no `scripts/`. Run all test parts afterwards and never weaken one.

**Hand in:** push to a new branch `balance-lab`, never to `main` or `night-work`. No pull request, no release, no personal data. The first report within 90 minutes, longer runs afterwards.
