# Isekai Dungeon Simulator

A fantasy world that runs by itself. Monsters hunt, have young, learn, evolve and remember who hurt or helped them. Above them people build a town and send adventurers down the stairs. You watch, and stories happen. In God mode you can take part.

This is **Alpha 0.3**: playable from start to end, but the balance is still rough.

![The town of Amberhollow in its fifth winter](docs/town.png)

## Download and play

Get the ZIP from the [releases](https://github.com/Bumpel/Isekai-Dungeon-Simulator/releases), unpack the whole folder and double-click `Isekai Dungeon Simulator.exe`. It needs 64-bit Windows 10 or 11. Nothing has to be installed. Windows may warn you, because the program is not signed.

## What is in it

- **Stories.** The world notices its own: whoever does or suffers enough gets a page in the chronicle, from the first day to the last. The dead keep theirs. Every name in every text leads somewhere, and the view can look for stories by itself while you drink your coffee.
- **A dungeon that grows** down to 20 floors and more, with a living core that has a temperament and wishes of its own. 20 landscapes lie in it, from the Moss Garden to the Endless Shelves.
- **Special places** such as the Sunken Library, the Mirror Hall, the Wrong Door or the Truce Stone, and **moods** that come over whole floors: a Glow Bloom, a Long Dark, a Restless Night.
- **49 lineages with more than 350 forms**, from puddle frogs to archdemons. They learn, inherit and merge more than 800 skills, grow and change their bodies, and evolve because of what they have done and where they have lived.
- **Ten kinds of dungeon**, from the Kind Garden to the Long Sleep. Every new world has its own mix of creatures, and one law that is different there from the first day to the last.
- **Mana** that gets denser with depth. The strong need it and move down, until a wave of mana rises like a tide and brings them up again.
- **Spirits** that are parts of concepts such as time, fire or luck. They make contracts with creatures, and take a price.
- **A town** that begins as a hamlet and becomes a walled city, or falls into ruin. It has families, trades, feasts, a newspaper, a guild with quests, and 80 classes of adventurers.
- **Rivals, expeditions and one promise.** Two who have fought and both lived measure themselves against each other for years. When a party leaves for something great, the whole town watches, and you can read their way line by line. And once a year you may give your word to one creature, without being a god.
- **Memory:** grudges, revenge, feuds that outlive those who began them, friendships between species, and swords that remember their owners.
- **Quiet sound:** wind, water and crickets, depending on where you look, and notes that the game puts together itself. Both can be turned down or off in the menu.
- **God mode without limits**, with a workshop for your own beings, and **mods** as plain text files.

![Biomes in the Drowned Grotto](docs/drowned_grotto.png)

`IDEAS.md` lists special stories and which of them are built, `CONCEPT.md` is the plan behind the game, and `MODDING.md` explains how to add content.

## Build it yourself

You need the .NET 10 SDK and the .NET version of Godot 4.8. The normal Steam version of Godot cannot run C# projects. Set the variable `GODOT` to your Godot program, or change the path in `Play.cmd`, and double-click `Play.cmd`.

`bash tools/make_release.sh <folder>` packs a version that needs nothing installed.

## Controls

The map fills the screen. Click a creature to see its card; everything else opens from the bar at the top right, one window at a time. Escape closes whatever is open.

| Input | Action |
|---|---|
| Left click | Select a creature. Click beside it to let go |
| Right drag, wheel | Move, zoom |
| Space, 1, 2, 3, 4 | Pause, 1x, 5x, 20x, 100x |
| E | Run until something important happens |
| F, M, Home | Follow, show mana, show the whole floor |
| Page Up, Page Down | Go one floor up or down |
| J, Ctrl+F | Find anybody and anything: creatures alive or dead, places, pages of the book. Without a question it shows who is worth a visit |
| K | Keep an eye on the selected creature. You hear of everything that happens to it, and the time stops if it dies |
| V | Let the view find stories by itself. A click on the map ends it |
| P | Who lives here, and how their numbers develop |
| L | Chronicle: stories, great events, everything, and the rare things you have seen |
| T | Town: parties, quests, market, guild and newspaper |
| C | Show the dungeon core |
| N | Book of the world: evolution trees, classes, skills, items and more |
| H | God mode: create, bless, curse, shape the land, unleash disasters, and bring your own beings from another world |
| G | Pictures or letters |
| F5, F9 | Save the world, open the list of saves |
| F1 | How to play |
| F11 | Full screen. The size of the interface can be changed in the menu |

Marks beside a creature: `!` fleeing, `x` hunting or fighting, `+` looking for a mate, `z` resting, `#` digging, `~` poisoned. `>` and `<` are stairs down and up, a green dot is food being carried, brown ground is an ant nest, and small diamonds are monster cores. A golden box is a chest, a coloured cross a trap, and `/`, `[` and `=` are weapons, armour and trinkets on the ground. `@` means caught in a snare.

The game saves by itself every ten minutes and when you close it. Every world has its own autosave, and the five newest are kept. A pale cocoon means it is evolving. A gold ring means it has made a name for itself. `%` is a corpse, and dark holes are burrows.

## Structure

| Folder | Content |
|---|---|
| `Sim/` | The simulation, without any Godot code |
| `scripts/` | Display and controls |
| `tools/` | The script that draws all pictures. Needs Python with Pillow and numpy |
| `data/fonts/` | Fira Sans and Source Serif 4, both under the SIL Open Font License |
| `data/`, `mods/` | Species, skills, evolutions, bloodlines, names and worlds as JSON |
| `SimRunner/` | Tests and long balance runs without graphics |

```powershell
dotnet run --project SimRunner -c Release -- test core
dotnet run --project SimRunner -c Release -- test stories
dotnet run --project SimRunner -c Release -- test town
dotnet run --project SimRunner -c Release -- test god
dotnet run --project SimRunner -c Release -- test depth
dotnet run --project SimRunner -c Release -- test places
dotnet run --project SimRunner -c Release -- run --seeds 1-8 --years 10
dotnet run --project SimRunner -c Release -- run --world crypt --seeds 1-8 --years 5
```

## Licence

The game is under the MIT License, see `LICENSE`. The fonts Fira Sans and Source Serif 4 are under the SIL Open Font License, see `data/fonts`. The packed version also contains [Godot](https://godotengine.org/license) and the .NET runtime with their own licences.
