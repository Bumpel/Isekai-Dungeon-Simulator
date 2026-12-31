# Modding guide

All content lives in plain JSON files. The base game uses the same format as mods, so everything in `data/` is an example you can copy.

## Make a mod in three steps

1. Create a folder in `mods/`, for example `mods/my_mod/`.
2. Add `mod.json`:

   ```json
   { "id": "my_mod", "name": "My Mod", "version": "1.0", "enabled": true, "order": 100 }
   ```

3. Add content files in the same subfolders as `data/`: `species/`, `skills/`, `evolutions/`, `bloodlines/`, `parts/`, `items/`, `traps/`, `mana/`, `materials/`, `enchantments/`, `classes/`, `jobs/`, `buildings/`, `sprites/`, `names/` or `worlds/`. File names are up to you.

Restart the game to load changes. `mods/example_cave_spider` is a working example. Set `"enabled": true` in its `mod.json` to try it.

## Add or change

- **New `id`:** adds a new entry. Fields you leave out get default values.
- **Existing `id`:** changes only the fields you write. Everything else stays as it was.

```json
{ "id": "rat", "speed": 5, "attributes": { "strength": 6 } }
```

This makes rats faster and stronger and leaves the rest alone. A file can hold one entry or a list of entries. Comments with `//` are allowed.

Mods with a lower `order` load first. If two mods change the same field, the later one wins.

To build on something that exists, use `copy_from`. The new entry starts as a copy, and you write only the differences:

```json
{ "id": "frost_rat", "copy_from": "rat", "name": "Frost Rat", "lineage": "rat", "tier": 1, "offspring": "rat" }
```

The original must be loaded first, so it has to be in the base game, an earlier mod, or a file that comes earlier in the alphabet.

## Add beings that are not born

Give a species `forms`, and it comes into the world by itself:

```json
"forms": { "how": "mana", "mana": "fire", "min_mana": 0.8, "per_day": 0.2, "most": 12, "from_floor": 3 }
```

- `how`: `stairs` (grows where many pass), `mana` (condenses where mana is dense), `rift` (more often after many deaths), `grace` (more often when there are many undead and demons), `built` (made by the dungeon core, which pays `cost`), or `drift` (wanders in from outside).
- `mana`: the kind of mana the place needs, `any` for any kind, or empty for no demand.
- `most`: none form while this many of the lineage live. `count_min` and `count_max`: how many come at once.

More fields for unusual species:

- `takes_toll`: sits at the stairs and wants something from everyone who passes. Evolutions can ask for `tolls`, for example `{ "gold": 220 }`. Kinds are `gold`, `food`, `blood` and `stories`.
- `untouchable`: nobody attacks it, and it attacks nobody. `lives`: how often it comes back.
- `rooted`: never moves. `reach`: how many tiles its blows reach.
- `bloodless`: poison does nothing. `mimic`: looks like a treasure chest while it rests.
- `reproduction.mode` `spores`: needs no partner, the young sprout nearby.
- `hunted_by`: who hunts it, for example `{ "goblin": 0.6 }`. With this, a new species joins the food chain without changing other files. Families such as `beast` work here and in `prey`.

## Add a skill

```json
{
  "id": "moon_howl", "name": "Moon Howl", "description": "Freezes the blood of hunters.",
  "rarity": "rare",
  "effects": { "fear": 0.1 },
  "learn": { "deed": "deaths_witnessed", "amount": 10, "min_mind": 5 },
  "only_for": ["rat"]
}
```

- `effects` are per skill level. `0.05` means 5 percent for shares such as `strength`, `damage` or `hunger`.
- `learn` names a **deed** and how often it must happen. Without it, the skill only comes from birth, blood, evolution or merging.
- `gift: true` lets it appear at random at birth. `merged_from` combines skills, and `advances_to` names what it becomes at level 10.
- `active` makes it a spell. Kinds are `bolt`, `heal`, `raise_dead`, `summon` and `tame`.
  - `summon` calls a helper. `summons` lists species from the weakest to the strongest, and the level of the skill decides which one comes. `days` is how long it stays.
  - `tame` offers a wild creature a bond. `tames` lists species, lineages or families. Colony ants, undead, guardians and people cannot be tamed.
  - One companion is possible at level 1, one more for every 4 levels.
  - `ward` protects whoever is being attacked, and swallows damage for a while. `blast` is a bolt that also hits everyone within `radius` tiles.
- `learn.wields` asks for a kind of weapon in the hand, and `origin` (for the undead) for what somebody was in life.
- `first_to` gives the skill to the first who ever does something in a world. `Sim/World.Legends.cs` lists the deeds.
- `learn.also` asks for more deeds at the same time: `"also": { "near_death": 2 }`.
- `rule` lets the skill do something that no number can express: `"rule": "shed_skin"`. It can be combined with effects, and any number of skills can share a rule. A higher level means that it can be used again sooner. Such a skill takes no slot, but nobody learns more than two of them. Rules belong to one life: they are not inherited or taught, except by a class that lists the skill. There are:
  - in a fight: `rear_guard`, `scar_lesson`, `breakblade`, `unfinished_duel`, `buy_my_life`, `not_me`, `shed_skin`, `soul_swap`, `borrowed_levels`, `close_the_door`, `makers_mark`
  - calling: `mothers_call`, `wrong_number`, `younger_self`, `living_pocket`
  - beside the dead: `eulogy`, `last_memory`, `name_eater`, `martyr`
  - magic: `echo_of_the_place`, `dead_air`, `secret_word` (only together with a bolt in `active`)
  - everything else: `long_sleep`, `every_stone`, `last_of_the_line`, `grandmothers_look`, `wrong_appraisal`, `shared_life`, `reverse_leash`, `join_two_legends`, `make_room`, `side_character`
  - `World.RuleText` in `Sim/SkillRules.cs` says in plain words what each of them does.

`Sim/SkillDefinitions.cs` lists every effect and every deed. `data/skills/` has examples of each type.

## Add an evolution or a bloodline

```json
{ "id": "rat_to_frost_rat", "from": "rat", "to": "frost_rat", "level": 5, "deeds": { "fled": 20 }, "skills": { "stealth": 2 }, "grants": ["moon_howl"] }
```

A bloodline lists its stages. Each stage names a skill and the deed that awakens it. See `data/bloodlines/`.

### Change without rising

An evolution whose target has the same tier (or a lower one) is a change sideways: the level and the experience stay, and nobody turns back into a form it has had before. Use it for creatures that adapt to a place:

```json
{ "id": "my_side_way", "from": "dire_wolf", "to": "grey_runner", "level": 4, "biome": "storm", "biome_days": 14 }
```

`biome` and `biome_days` also work for normal evolutions. More examples: `data/evolutions/sideways.json`.

## Add a landscape

Landscapes lie in `data/biomes`. A floor names the ones it may have in `"biomes"`: the first covers most of it, the others lie in it as islands.

```json
{ "id": "glass", "name": "Glass Fields", "description": "It crunches.", "color": "#88aaaa", "from_floor": 6, "moss_growth": 0.7,
  "effects": { "speed": -0.05 }, "home": ["beetle", "spirit"], "decor": ["shard"] }
```

- `effects` count for everyone who does not belong there. `home` lists lineages, families or species that do: they settle there first and have young more often.
- `rock` makes it narrower (above 0) or wider (below 0). `shape` is `caves`, `halls` (rooms with doors), `honeycomb`, `tunnels`, `pillars`, `canyon` or `shelves`.
- Pictures are optional: `biome_<id>_floor_0` to `_2`, `_wall_`, `_rock_`, `biome_<id>_moss_1` to `_3` (thin to thick; with `_b` and `_c` behind it for more variants of the same step), and `biome_<id>_pool` for the share of ground given in `pools`.

## Add a special place

Places lie in `data/places`. Every floor starts with a few of them, adventurers find them, creatures look for them, and a rich dungeon core builds more.

```json
{ "id": "bell_room", "name": "Bell Room", "description": "It rings when somebody lies.", "names": ["the Bell Room", "the Honest Room"], "found": "Nobody said a word in there",
  "shape": "round", "width": 11, "height": 9, "from_floor": 2, "biomes": ["ruins"], "rule": "library", "effects": { "mind": 0.1 }, "floor": "flagstone", "decor": ["pillar"], "cost": 600 }
```

- `shape`: `hall`, `pillars`, `round`, `cross`, `temple`, `vault` (one door), `maze`, or `open` for a wide spot without walls. `biomes` makes it more common there, `most` limits it, and `weight` says how common it is.
- `rule` says what happens inside: `spring` (heals), `truce` (nobody hunts), `library` (the clever learn skills), `arena` (games), `mirror`, `well`, `altar` (with `calls`), `graves`, `cocoon`, `forge`, `names`, `ring`, `hoard` (treasure), `throne` (for the keeper of the floor) or `door`. Without a rule only the `effects` count.
- `mana`, `mana_kind` and `moss_growth` change the ground, `chests`, `traps` and `guards` fill it. `cost` is what a core pays, 0 means that it cannot build one.
- Pictures: `place_<id>` (48 x 48, and `place_<id>_1` if it moves), and `placefloor_<floor>_0` to `_2` for the ground.

In a world, `places_per_floor` sets how many there are, and `place_tastes` makes kinds more or less common, for example `{ "bone_chapel": 5, "lamp_garden": 0 }`.

## Add a mood

A mood from `data/moods` comes over a whole floor for some days. `begins` and `ends` are the sentences for the chronicle, with `{0}` for the name of the floor. `effects` count for everyone there, except those in `liked_by`, for whom `liked_effects` count. `rule` can be `quake`, `truce`, `bloom`, `riches`, `restless`, `flight` or `change`. The small sign in the list of floors is `mood_<id>`.

## Add a law

Every new world gets one entry from `data/laws`: one thing that is different from the first day to the last. `effects` count for everybody. The numbers `lifespan`, `breeding`, `undead`, `grudges`, `guests`, `chests`, `moss`, `moods`, `souls` and `hearts` multiply what is usual, so 2 means twice as much.

## Add a belief

`data/lore` holds what people in this world believe: `id`, `name` and `text`. An entry with the id of a lineage also stands on the page of that lineage in the book.

## Creeds: how the temple explains the player

`data/creeds` holds the schools of the temple. `readings` lists what a school says about each kind of deed (`blow`, `gift`, `hurt_us`, `help_us`, `touch`, `making`, `return`, `land`, `disaster`, `bounty`, `word`, `omen`). `verdicts` says what follows for the kind that was touched: 1 it is spared, -1 the temple pays for hunting it. `teachings` puts that into a rule. In the texts `{who}` becomes "goblins", `{Who}` "Goblins", `{one}` "a goblin", `{town}` and `{head}` the town and the founder. `against` names the school that disagrees; both must name each other. `likes` decides what wins people over: `same`, `change`, `kind`, `hard`, `sign` or `silence`. A school with `"quiet": true` is only founded when nothing has happened for years.

## Truths: who built the System

Every world chooses one entry from `data/truths` by its number, and never says which. `library`, `deep`, `core` and `system` are clues for the four places where it shows through. A line of `system` begins with the occasion: `birth: `, `death: `, `level: ` or `any: `, and `birth rat: ` if only rats are meant. `chair` is what stands on the empty chair, `confirm` the small sign at the end, `guess` the answer the reader can choose. Give at least twelve clues. More lines for the entry `stray` are things the System says that mean nothing.

## Decrees: what can be changed from the empty chair

`data/decrees` lists the rules that somebody on the empty chair can change for ever. They use the numbers of a law, and also `no_element` (skills of this element can no longer be learned), `heirlooms`, `waves` and `balance`. A later one of the same `group` takes the place of the one before. `reasons` says who would want it (`grieving`, `undead`, `person`, `monster`, `burnt`, `parent`, `hated`, `learned`, `wounded`, `hungry`, `born_elsewhere`, `old`, `any`) and why. Anything that can upset a world gets `"risky": true`: then it is only possible if the player has allowed it. Try a new one over many years beside the same worlds without it:

```powershell
dotnet run --project SimRunner -c Release -- chair --only none,quiet_graves --seeds 1-3 --years 12
```

## Cards for a god

`data/cards` holds challenges. `rule` is what the player reads. `allows` lists the only possible deeds, `most_a_year` how many of them in a year, and `"house": true` keeps every blessing in one family. `goal` is `town_years`, `kinds_after`, `named_tier`, `lineage_tier` (with `lineage`) or `generations`, `amount` how much of it, and `years` how long. `won` and `lost` are the last sentence.

## Add a concept for spirits

Every spirit is a part of one concept from `data/concepts`, for example time or luck. `effects` count once per tier, `skills` are known from tier 1, 2, 3 on, and `mana` and `biomes` say where its parts are found most often. The picture `concept_<id>` is the small sign above its head. A species becomes a spirit with `"conceptual": true` and a `"concept_name"` such as `"Spirit of {0}"`. Elementals use `"planar": true` instead. `"only_one": true` allows one per concept or plane.

Spirits offer contracts to creatures whose life suits them. `seeks` lists the deeds they look for (elements also accept everyone who is attuned to them), and `price` says what it costs: a `text` for the chronicle and `effects`, usually below 0. The partner gets 60% of the effects of the spirit and the first skill of the concept for as long as both live.

## Add body parts, items and traps

- **`parts/`:** body parts for species `families`. `effects` count per level, `grows_with` names the deed that favours the part, and `mutations` offers choices at certain levels.
- **`items/`:** `slot` is `weapon`, `armor` or `trinket`. `value` decides what a creature prefers. With `crafted_with`, whoever knows that skill can make it. Only species with `"uses_items": true` use items.
- **`traps/`:** `effect` is `damage`, `poison`, `fire` or `snare`. `from_floor` says how deep it starts to appear.

```json
{ "id": "moon_blade", "name": "Moon Blade", "slot": "weapon", "rarity": "epic", "value": 130, "effects": { "damage": 0.5, "magic": 0.2 } }
```

Evolutions can ask for body parts with `"parts": { "jaws": 6 }` or for one mutation with `"mutation": "venom_jaws"`.

## Add mana, materials, enchantments and classes

- **`mana/`:** a kind of mana. `effects` count for everyone who stands in it, `undead_effects` for the dead, `attuned` for those it has shaped. A world or floor sets `mana_kinds` to say how common each kind is.
- **`materials/`:** a raw material with its usual price. Species name it under `drops`, items under `recipe`.
- **`enchantments/`:** `effects`, fitting `slots`, and `repair_per_day` for things that mend themselves.
- **`classes/`:** classes of adventurers, with the kinds of weapons and armour they use, their skills, what they start with, and the classes they can be promoted to.

Items have a `durability` (uses until they break), a `kind` such as `sword` or `cloth`, and `craft_level`.

A dungeon gets a town when its first floor has `"town": true`.

## Change the town

- **`buildings/`:** what a town builds. `from_level` is the size it needs: 0 hamlet, 1 village, 2 market town, 3 town, 4 city. `sizes` lists width and depth for each of these sizes, `job` names who works inside, `sign` the picture beside the door (`sign_inn`), and `names` what it may be called.
- **`jobs/`:** what citizens do. `wanted` plus one for every `per_homes` homes is how many the town needs. `works` is where "work" is: `fields`, `stall`, `site`, `gate`, `building` (the one that names this job) or any other place. `outfit` names the picture, by default `job_` and the id.
- `day` is the day by the hour. Places are `home`, `work`, `inn`, `guild`, `square`, `well`, `temple`, `graveyard`, `yard`, `gate`, `board`, `water`, `grove`, `stroll`, `patrol`, `play` and the id of every building.

```json
{ "id": "brewer", "name": "Brewer", "works": "building", "wanted": 1, "from_level": 2, "day": { "7": "work", "12": "inn", "13": "work", "18": "square", "21": "home" } }
```

Family names come from the name list `family`.

**Feasts** belong to the building that holds them, because a town without a temple has no Night of Lamps. The four of the game are in `data/buildings/feasts.json`. A mod adds one by naming the building and the new feast; everything else stays as it is:

```json
{ "id": "bakery", "feasts": { "bun_day": {
    "name": "Bun Day", "when": "on Bun Day", "day": 24, "from": 10, "until": 14, "place": "square", "feeds": true, "reason": "is eating buns",
    "begins": ["Bun Day in {town}. {people} people, and one bun too few"], "twists": { "hungry": "Bun Day in {town}. The bun was very good" },
    "lives": ["Found a coin in a bun, and half a tooth beside it"] } } }
```

- `day` counts from 1 to 40, `from` and `until` are hours, `place` is one of the places above.
- `rests`: no party leaves on this day. `feeds`: members of the guild in town get their strength back. `settles_prices` (0 to 1): how far strange prices return to normal. `lamps`: everybody who comes carries a light.
- `begins` holds one text for each year, for the chronicle. `twists` are told instead when the world is like that, each at most every five years: `none_fallen`, `many_fallen`, `came_up`, `impostor`, `monster_member`, `party_below`, `dish`, `hungry`, `ruins`, `wave`, `dead_walk`, `goblin_guest` and `stampede`.
- `lives` goes into the life logs of some who were there, `soon` and `after` into the paper.
- In all texts `{town}`, `{people}`, `{year}`, `{fallen}`, `{lamps}`, `{stones}`, `{dish}`, `{inn}`, `{guest}`, `{came_up}`, `{below}`, `{names}`, `{chickens}`, `{dogs}` and `{cats}` are filled in.

## Add graphics

Put PNG files and any number of `.json` files into `mods/<mod>/sprites/`. An existing id replaces that sprite, a new id adds one. A PNG that no JSON mentions becomes a sprite named after the file, so `cave_bat.png` alone is enough for the species `cave_bat`. Without a picture, the game draws the letter of the species.

A sprite is a list of layers. A layer with `tint` should be greyscale; it is multiplied with a colour from that palette.

```json
{
  "palettes": {
    "bat_fur": { "kind": "gradient", "attune": 0.5, "rows": [["#d8c8b0", "#5f5049"], ["#eab088", "#6a3830"]] },
    "scarf": { "kind": "choice", "colors": ["#d05848", "#5c88d0", "#64a868"] }
  },
  "sprites": {
    "cave_bat": {
      "layers": [
        { "file": "bat.png" },
        { "file": "bat_fur.png", "tint": "bat_fur" },
        { "files": ["scarf_a.png", "scarf_b.png"], "tint": "scarf", "pick": "style" }
      ],
      "hand": [12, 11]
    }
  }
}
```

- **gradient** is for inherited colours. The shade moves along a row, the hue blends between the rows.
- **choice** picks one entry per creature. Repeat an entry to make it more common.
- **element** is the colour of the creature's mana. `attune` says how strongly mana colours a palette.
- **files** with **pick** choose one of several pictures. Layers with the same word choose together.

Existing palettes: skin, hair, cloth, trim, fur, shade, slime, acid, mana, goblin, chitin, bones, rot, element, soul, ember. Changing one changes every sprite that uses it. The pictures of the base game are made by `tools/make_sprites.py`.

## Mods and saved worlds

A saved world remembers which mods it was made with and cannot be loaded without them. Adding a new mod to an old world works, but its species do not appear in it by themselves.

## When something is wrong

A typo or broken file never stops the game. That file is skipped, and the problem appears in red at the top of the Chronicle, with the file name and the reason.

## Fields

`Sim/Definitions.cs` lists every field with its default. The most useful for species:

| Field | Meaning |
|---|---|
| `symbol`, `color` | How it appears on the map |
| `start_count` | How many exist when a world begins |
| `attributes` | `strength`, `endurance`, `agility`, `magic`, `mind`, `spirit` |
| `speed`, `sight` | Tiles per second at 1x, and tiles it can see |
| `max_energy`, `hunger_per_day`, `body_energy` | Stomach size, daily need, and food value when eaten |
| `diet` | `moss`, `corpses` (0 to 1), `mana` (food per day), and `prey` with species ids |
| `reproduction` | `mode` is `birth`, `split` or `none`, plus litter size, cooldown and crowding limits |
| `uses_burrows`, `rests_in_burrows` | Can hide in burrows, and also rests there |
| `camouflage`, `social` | 0 to 1 |
| `lineage`, `tier`, `offspring` | Its family of forms, how evolved it is, and what its children are |
| `skills` | Skills every member is born with |
| `scavenger`, `enemies` | Seeks out corpses, and whom it attacks on sight |
| `undead`, `can_rise`, `bound_to_mana` | Is undead, can come back as one, and how dense mana must be for it to stay |

| `caste`, `colony`, `carry_capacity` | For colonies: `queen`, `worker` or `soldier`, what the queen hatches, and how much a worker carries |

Digging needs a skill with the effect `dig`, or a pickaxe, which comes from the skill `toolmaking`. Evolutions can ask for a monster core with `min_core` (1 to 6).

## Build a dungeon

A world can list `floors` from top to bottom, and `deeper_floors` that the dungeon core may add later. Each floor can have its own `name`, `base_mana`, `rock_share`, `ley_lines`, `moss_growth`, `burrows` and `start_counts`. The entry `core` gives the dungeon a living core and sets what its actions cost. See `data/worlds/dungeon.json`.

A species can also name the floors it begins on by itself, with `"starts_on": { "Moss Caves": 6 }`, and the landscapes it is at home in, with `"lives_in": ["frost"]`. That way a new species needs no changes in other files.

A species that no floor mentions appears on random floors, as often as its own `start_count` says. So a species from a mod works in every world without extra steps.

In a world, `undead` sets how corpses rise: `natural_chance`, `natural_min_mana`, `dungeon_will` and `dungeon_limit`. See `data/worlds/crypt.json`.

## Check the balance

A new species can upset the whole food chain. This simulates eight worlds for ten years and shows who survives:

```powershell
dotnet run --project SimRunner -c Release -- run --seeds 1-8 --years 10
```

A form nobody ever becomes, or a skill nobody ever learns, does not show up there. For that there is a second program. It watches worlds of all kinds for fifteen years, asks everybody twice a day how far they are, and shows which condition stops them:

```powershell
dotnet run --project tools/measure -c Release -- --seeds 1-3 --years 15                      # forms that hardly ever appear
dotnet run --project tools/measure -c Release -- --seeds 1-3 --years 15 --only frost_rat     # only this one
dotnet run --project tools/measure -c Release -- --seeds 1-3 --years 15 --skills moon_howl   # and this skill
```

```
dire_wolf/shadow_wolf [wolves_to_alpha] 142 were on the way, 1 made it
   level 8: 19, half 5, tenth 8, best 20 | followers 70: 1, half 13.1, tenth 30.4, best 73.8
   stopped only by: followers 18 (best 53.5 of 70)
```

Of 142 wolves 19 reached level 8, but only one of them ever had enough followers. "half", "tenth" and "best" are what half of them, the best tenth and the best of all got to. A good condition lies near "tenth" for a common creature, and near "half" for a rare one: of ten bears, no tenth of a tenth will be left. At the end stands how many of each tier are alive, so you can see whether a change floods the world with giants. `Sim` stays as it is; the program only looks.

Two things that are easy to overlook:

- A skill that `advances_to` another one must first reach level 10, and that takes 45 times its `train_amount` (or the learning amount, if there is none).
- Skill slots are often full before a form can learn what belongs to it. What a form should certainly have goes into the `grants` of its evolution.
