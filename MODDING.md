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
- `rock` makes it narrower (above 0) or wider (below 0). `"shape": "halls"` builds rooms with doors.
- Pictures are optional: `biome_<id>_floor_0` to `_2`, `_wall_`, `_rock_`, `biome_<id>_moss_1` to `_3`, and `biome_<id>_pool` for the share of ground given in `pools`.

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

A species that no floor mentions appears on random floors, as often as its own `start_count` says. So a species from a mod works in every world without extra steps.

In a world, `undead` sets how corpses rise: `natural_chance`, `natural_min_mana`, `dungeon_will` and `dungeon_limit`. See `data/worlds/crypt.json`.

## Check the balance

A new species can upset the whole food chain. This simulates eight worlds for ten years and shows who survives:

```powershell
dotnet run --project SimRunner -c Release -- run --seeds 1-8 --years 10
```
