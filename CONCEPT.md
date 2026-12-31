# Isekai Dungeon Simulator: Concept

*Working title. Version 0.7, 30 December 2026. All numbers are starting values for balancing.*

## 1. The idea

A living fantasy world that runs by itself. Monsters hunt, breed, learn skills and evolve. Adventurers form parties, explore, get rich or die. Dungeons grow around them. Every creature is an individual with a name, stats, skills, parents and a history.

You decide how you take part: as a god, as the dungeon itself, or as one creature living in it.

**The feeling to aim for:** "That one goblin survived three adventurer parties, ate a fire slime, evolved into something nobody has seen before, and now the guild has put a bounty on it." Nobody scripted that. The rules produced it.

### Design rules

1. **The simulation comes first.** The world has to be interesting with nobody playing. Player modes sit on top of it.
2. **Everyone plays by the same rules.** Monsters, adventurers and the player's character use the same stats, skills and evolution system.
3. **Every legend has a reason.** You can click any powerful creature and see how it got there.
4. **Luck opens doors, behaviour walks through them.** A lucky birth gives potential. Surviving and using it is what creates power.

## 2. Decisions so far

| Topic | Decision |
|---|---|
| Player role | Three modes: God, Dungeon Core, Character |
| World options | "Single Dungeon" or "Whole World", chosen at world creation |
| View | 2D top-down with stacked layers you scroll through, like Dwarf Fortress |
| Chance vs. rules | A grounded ecosystem, plus rare lucky gifts that create the occasional legend |
| Engine | Godot 4.8 (.NET), simulation in C# |
| Intelligent monsters | Yes, once their Mind attribute is high enough |
| Monster origin | The dungeon creates monsters, sometimes with a special skill, and they also breed |
| Character mode | Real-time. The character can be anything |
| Character death | Continue as a descendant, reincarnate, or switch to god view |
| Terrain | Can be changed, but only with the right tool or skill |
| Graphics | Simple symbols for creatures at first |
| Language | English |
| Release | Possible later, so all names, art and lore must be original or freely licensed |

### Inspirations, and what we take from each

| Work | What it contributes |
|---|---|
| **Tensura** | Absorbing abilities, naming as a source of power, monsters building nations, evolution of whole communities |
| **Overlord** | The dungeon as an organised fortress with loyal guardians, strict power tiers, the view from the monsters' side |
| **Kumo Desu** | Starting weak at the bottom of a brutal food chain, constant skill level-ups, resistances earned through suffering, many evolution choices |
| **Chrysalis** | A human mind in an ant's body, a colony with a queen and castes, growing through biomass, improving single body parts, monster cores |

These guide the feeling only. Characters, names, unique skills and places from them are not used.

## 3. Game modes

All three use the same simulation. They differ in what you can see and what you can do.

| | God | Dungeon Core | Character |
|---|---|---|---|
| **You are** | An invisible higher being | The dungeon | One creature or person |
| **You see** | Everything | Your dungeon, plus what intruders reveal | What your character senses |
| **You can** | Spawn, bless, curse, trigger events, or only watch | Spend mana on floors, monsters, traps and loot | Move, fight, eat, learn, evolve, lead others |
| **You are limited by** | Nothing, or optional "divine power" | Mana | Your body, skills and knowledge |
| **It ends when** | Never | Your core is destroyed | You die, then continue as a descendant, reincarnate, or watch as a god |

You could switch modes within one world: watch as a god, spot an interesting slime, and take it over.

## 4. World options

**Single Dungeon.** One dungeon with many floors, a town above it and a small region around it. Every creature is fully simulated.

**Whole World.** A generated map with kingdoms, wilderness and several dungeons. Simulating everyone in full detail at once is too expensive, so detail follows your attention:

- **Full detail:** the area you are watching. Every step, fight and meal is simulated.
- **Reduced detail:** other active places. Individuals still exist, but hunts, fights and births are resolved as quick calculations.
- **Statistics:** distant regions. Only populations, trade, wars and *notable individuals* are tracked.

Creatures that become notable (named, evolved, holders of rare skills) are never reduced to a statistic, so no legend is lost.

**World creation settings:** seed, size, mana density, starting species, how rare gifts are, how common reincarnated people are, and years of history simulated before you start.

## 5. Mana: the engine behind everything

Mana flows in a loop, and most of the world's behaviour follows from it.

1. Mana wells up from **ley lines** underground. Where it collects, a **dungeon core** can form.
2. The core uses mana to grow floors, spawn monsters and create loot.
3. Monsters absorb mana from their surroundings and from what they eat. Mana-rich places breed stronger monsters.
4. When something dies in the dungeon, part of its mana returns to the core.
5. Adventurers carry mana stones and materials out, which feeds the town's economy.

**The interesting consequence:** living visitors also leak a little mana each day. A dungeon that kills everyone gets one large meal and then no visitors. A dungeon that is too easy is stripped bare. Successful dungeons find a balance, which explains why they contain treasure at all.

**When it goes wrong**

- **Too few adventurers:** unused mana leads to overcrowding and finally a **stampede**, when monsters pour out to the surface.
- **Too many adventurers:** the dungeon is overhunted. Profit per party falls because more people share the same prey and loot. If hunting outpaces breeding, a species can **die out in that dungeon**. Its materials then vanish from the market, prices rise, its predators starve or move, and adventurers leave for better dungeons.
- **Recovery:** when the crowd leaves, survivors breed again, neighbouring floors resettle the gap, or the core pays a high mana price to create the species anew. The guild may learn from this and introduce hunting limits.

### Kinds of mana

Most ley lines carry pure mana. Others carry a kind that changes the ground around them and everyone who lives there.

| Kind | The place | Those attuned to it |
|---|---|---|
| **Fire** | Little moss, slowly burns strangers | Hit harder, resist fire |
| **Water** | Thick moss, wounds close faster | Heal faster |
| **Earth** | Skin hardens | Armoured and a little slower |
| **Wind** | Steps become light | Faster, harder to hit |
| **Light** | The dead do not rise here, undead burn | Protected from undead |
| **Dark** | Corpses rise more often, undead are at their strongest | Hard to see, feared |

- Whoever lives in one kind long enough becomes **attuned** to it, and passes part of that on to its children. Slimes change fastest, and their colour shows it.
- Attuned creatures feel at home in their element, so whole populations grow apart from each other.
- With enough magic they discover the spell of their element. Slimes can become elemental slimes.

### The dungeon core

The core is the heart of the dungeon and sits on its deepest floor. It earns mana from ley lines, from everyone living inside and from every death. Once a day it decides what to spend it on, most urgent first:

1. **Bring back** a lineage that has died out.
2. Create a **guardian** with a special skill, who never leaves the core and needs no food.
3. **Grow a new floor** below the others. The core then sinks into it.
4. Now and then create a **special monster** with a rare skill.

Later the player can take over these decisions in Dungeon Core mode.

**Temperament.** Every core has a nature: builder, warlike, nurturing, cunning or greedy. It decides what the core likes to do besides the urgent matters: dig halls, let moss grow, raise champions, bend ley lines, make treasures, or appoint a **keeper** for every floor. The core gains levels with the mana it spends, and calls defenders when intruders come close.

**Guardian and keepers are coveted posts.** The core feeds its guardian, stops its aging, and shares its power. Bold and strong monsters challenge the holder to a duel. The winner takes the post, the loser dies or yields and ages again. An empty post goes to the first who dares.

**When the core is destroyed.** The guardian has to fall first. Then heroes, or a monster with a mighty core of its own, can break or devour the heart.

- The dungeon stops growing and creating. Guardian and keepers are free, and the mana fades week by week.
- The victor takes a shard of the core. A monster that devours it becomes a tyrant.
- The town celebrates, and then slowly loses its living.
- In time a new core can form, either from the ley lines, or because the core of a mighty monster outgrows its body. Such a core remembers being alive.

### Monsters created by the dungeon

A core can only create species it knows, meaning species that have lived or died inside it. Spending more mana gives a chance that the monster is born with a **special skill** it would not normally have. These are natural floor bosses, and because they can breed, their skill can enter the population.

## 6. Creatures

Each individual has:

- **Attributes:** Strength, Endurance, Agility, Magic, Mind, Spirit
- **Level:** gained from experience. Raises attributes and leads towards evolution
- **Needs:** food, rest, safety, mana, company, reproduction
- **Personality:** for example brave, greedy, curious, cruel, loyal. It influences decisions
- **Genes:** size, colour, growth potential and elemental affinity, passed on with small mutations
- **Memory:** who hurt it, who helped it, where food and danger are
- **Titles:** earned through deeds, such as *Adventurer Slayer*, with small effects

**The ecosystem:** moss and mushrooms feed on mana, small creatures eat those, and predators eat them. Slimes clean up corpses. If hunters wipe out the rats, the wolves starve or move to another floor. Intelligent species go further and build camps, tribes, and eventually villages and kingdoms.

### Colonies

Some species live as a colony instead of as individuals. A **queen** lays all eggs, and the colony decides what hatches: workers that dig and gather, soldiers, scouts, healers. Workers carry food home, so the whole colony eats or starves together. If the queen dies without an heir, the colony slowly ends. A rare member with a mind of its own can change everything, including the character you play.

### Biomass and body parts

Eating stronger or unfamiliar creatures yields **biomass**. A monster can spend it to improve one part of its body, for example jaws, shell, legs, eyes or glands. At certain steps the part **mutates** and offers a choice, such as venomous or crushing jaws. Mutations shape which evolutions become available.

- Each family has its own parts: beasts have jaws, hide, legs and senses, insects a shell, slimes a membrane and a nucleus.
- The body answers to how it is used. Whoever is often wounded grows a thicker hide, whoever flees a lot grows better legs.
- Eating the same prey every day yields little. Strong or unfamiliar prey yields much more.
- Children start with a small part of what their parents built up. An ant queen passes on more, so a well-fed colony hatches better ants.

### Wear, repair, crafting and enchantments

- **Everything wears out.** A worn item is weaker, a broken one useless.
- **Repair:** the smith in town makes things like new, for gold. A goblin smith can patch up the gear of its tribe with bone or iron, but never perfectly.
- **Enchantments** add an effect, and some let an item mend itself. The dungeon hides enchanted things in its chests, and the enchanter in town adds enchantments for gold.
- **Crafting:** hides, bones, gel, chitin, venom and ore come from bodies and rock. Goblins make simple gear from them. The town smith makes better things from what adventurers sell, and improves with every piece.

### Loot and traps

- **Chests** are bait. The core places them in quiet corners, and deeper floors hold better things.
- Creatures with hands and some sense use **weapons, armour and trinkets**. Skilled ones make simple ones themselves.
- **Things have a history.** A weapon that has killed often enough gets a name. When its owner dies, someone else may pick it up. What nobody takes sinks into the dungeon, and famous pieces return in a later chest.
- **Traps** guard chests, stairs and the core. Those who grew up on a floor know where not to step. Newcomers know less, and adventurers will know nothing at all.

### Monster cores

Strong monsters grow a **core** of solid mana. It can be sold, used in crafting, or absorbed by another monster to strengthen its own core. A stronger core makes its owner stronger and opens rarer evolutions, but absorbing too many too fast can crack it. Cores nobody takes sink back into the dungeon. For adventurers, cores are the most valuable loot.

### Corpses, slimes and the undead

Every death leaves a corpse, and something always happens to it. The hunter eats first. After a while the body begins to smell, and **slimes** come to dissolve what is left. A slime sometimes takes over a skill from the body.

A corpse that is not eaten can **rise as an undead**. This is rare, and needs one of these reasons:

| Reason | How often |
|---|---|
| Very dense mana at the place of death | Rarely, even there |
| The dungeon wants it, as in an undead dungeon | Regularly, but only as many as its mana can sustain |
| Someone raises it with a skill such as *Raise Dead* | Whenever the caster has the mana |

- An intact body becomes a zombie. A mostly eaten one becomes a skeleton. A fully eaten one stays dead.
- **The dead stay what they were.** A dead rat becomes a rat zombie or a rat skeleton, not a human one. It keeps its name, part of its skills, body parts and strength, and its own way of evolving: many rats become a rat king, soldiers become knights, and only a mind that knew magic can become a lich.
- Undead live on mana, so they stay near ley lines and fall apart elsewhere. Servants spare the kin of their master.
- **Slimes and undead are natural enemies.** Slimes remove the bodies undead are made of, their acid dissolves bone, and blades pass through them. Undead attack slimes on sight. In an undead dungeon this war decides who owns the place.

### Intelligence

Awareness depends on the **Mind** attribute, not on the species. Any creature can cross these thresholds through levels, skills or evolution:

| Mind | What becomes possible |
|---|---|
| Below 10 | Instinct only |
| 10 | Remembers individuals, cooperates in a group |
| 20 | Uses tools, sets traps, teaches its young |
| 35 | Speech, names, trade, treaties. Can make peace with humans |
| 60 | Long-term plans, magic research, founding a nation |

### Changing the terrain

Rock can be dug and rooms can be built, but a creature needs a **tool** (a pickaxe, for example) or a **skill** (*Burrow*, *Earth Magic*, *Acid*). Harder rock needs better tools or a higher skill level. The dungeon core can always reshape its own floors for mana.

### Species families

| Family | Examples | What makes it special |
|---|---|---|
| **Humans** | Human clans and peoples | Weak at birth, learn fast, many bloodlines |
| **Elves** | High, wood, dark, snow elves | Long lives, few children, strong magic |
| **Dwarves** | Mountain, deep dwarves | Mining, smithing, building |
| **Goblinoids and orcs** | Goblin, hobgoblin, orc, ogre | Breed quickly, strong when led |
| **Slimes** | Acid, elemental, healing slime | Split instead of mating, absorb traits |
| **Beasts** | Rats, wolves, bears, spiders, beastfolk | The base of the food chain |
| **Insects** | Ants, beetles, centipedes, wasps | Colonies with a queen and castes, act as one, dig their own tunnels |
| **Plants** | Moss, fungi, carnivorous plants, treants | Feed on mana and soil, mostly immobile |
| **Dragons** | Wyrmling, drake, wyvern, true dragon, elder dragon | A race like any other: born small, few young, many evolutions, shaped strongly by mana |
| **Demons** | Imps, fiends, succubi, archdemons | Bound by contracts, gain power from bargains and souls |
| **Undead** | Skeleton, zombie, ghost, vampire, lich | Rise from corpses where mana is dense. Do not breed |
| **Angels** | Lesser angels to seraphim | Appear through faith and divine events |
| **Spirits and elementals** | Fire, water, earth, wind, light, dark | Form out of pure mana, can form contracts |
| **Constructs** | Golems, living armour, mimics | Built or animated, need a power source |

Families differ in **how new members appear**: birth, splitting, rising from corpses, forming from mana, being summoned, or being built. The simulation treats this as a property of each species.

## 7. Skills

### How a creature gets a skill

| Source | How it works | Example |
|---|---|---|
| **Species** | Every member has it from birth | Slime: *Absorb* |
| **Learned** | Repeating or surviving something | Being poisoned often: *Poison Resistance* |
| **Taught** | From a teacher, parent, guild or book | *Swordsmanship* |
| **Inherited** | Passed on through the bloodline | The wolf pack's *Frost Breath* |
| **Gift** | Random at birth, very rare | *Appraisal* |
| **Evolution** | Comes with a new form | Hobgoblin: *Command* |
| **Granted** | From titles, gods, contracts or reincarnation | *Hero's Resolve* |

Some skills are locked to a species or body. A creature needs wings for *Flight*, for example.

### Rarity

The gift column shows how often a creature is *born* with a random gift of that rarity. Higher rarities can also be reached through levelling, merging and evolution, which is the more common path.

| Rarity | Born with it as a gift | Typical example |
|---|---|---|
| Common | Not given as a gift, but easy to learn | *Bite*, *Climbing* |
| Uncommon | about 1 in 70 | *Night Vision*, *Fire Bolt* |
| Rare | about 1 in 230 | *Regeneration*, *Appraisal* |
| Epic | about 1 in 830 | *Shadow Step*, *Mana Heart* |
| Legendary | about 1 in 2,800 | *Dragon Fear*, *Time Sense* |
| Unique | about 1 in 25,000, and only one holder at a time | *Predator*, *Sovereign* |

### Growth

- Skills rise from **level 1 to 10** through use. At level 10 they can advance, for example *Fire Bolt* to *Flame Lance*.
- **Merging:** certain skills combine. *Poison Resistance*, *Heat Resistance* and *Cold Resistance* at a high level become *Environmental Immunity*.
- **Costs keep it fair.** Active skills use mana, strong passives make a creature hungrier, and each creature has a limited number of skill slots that grows with evolution.

### Inheritance: where the ecosystem and the skill system meet

1. A learned skill is **not** inherited directly. Children get an **affinity** and learn it faster.
2. If several generations in a row use a skill heavily, it becomes a **bloodline skill** that children can be born with.
3. If a whole population shares it for long enough, it becomes a **species skill** and a **new subspecies** is recorded.

### Special bloodlines

Some families carry a power in their blood while remaining fully human, elven or orcish. The species stays the same, only the family is special.

- **The bloodline skill sleeps at first.** Carriers are born with it dormant. It awakens through a trigger, such as mortal danger, grief, or reaching a certain level. Some carriers never awaken it.
- **It has stages.** Each stage is stronger and has a harder condition and a higher price, such as failing eyesight or a shorter life.
- **Blood strength matters.** Two carrier parents give strong blood. Marrying outside the clan thins it over generations, though a throwback can appear long after everyone has forgotten.
- **It shapes society.** Clans arrange marriages, guard their secret, feud, and are hunted or courted by kingdoms. A clan can also be wiped out, leaving one survivor.
- **Bloodlines can begin during play.** A rare gift, a contract with a demon or dragon, or a skill mastered over generations can found a new one.

Example (original): *House Veyr*, humans whose **Ember Sight** lets them see the flow of mana. In its second stage they predict a spell before it is cast. In its third they can unravel it, at the cost of their normal sight.

### An example across generations

So a goblin tribe that lives in a poison swamp for generations slowly turns into swamp goblins. One lucky goblin with an epic gift can start a dynasty, but only if it survives long enough to have children.

## 8. Evolution

At its level cap, a creature can evolve. **What it becomes depends on how it lived.**

```
Goblin (cap: level 10)
├─ Hobgoblin           fought often, high Strength
│  ├─ Goblin General   leads 20 or more followers
│  └─ Ogre             fed on much stronger prey
├─ Goblin Shaman       knows a magic skill, high Magic
│  └─ Goblin Sage      learned from another species
├─ Goblin Scout        survived by hiding and fleeing
└─ Swamp Goblin        lived long in poison, Poison Resistance 5+

Slime (cap: level 10)
├─ Acid Slime          dissolved many corpses
├─ Elemental Slime     absorbed one element for a long time
├─ Healing Slime       fed mainly on mana herbs
└─ Mimic Slime         absorbed many different species (rare)
```

- Evolving takes time and mana, and the creature is helpless while it happens. A safe nest matters.
- If several paths are open, the creature chooses by personality. In Character mode, you choose.
- Most creatures die before they ever evolve. That keeps evolved monsters special.
- **Tiers go from 1 to 5**, for monsters and people alike. A tier 5 monster is a world event.
- **Each evolution starts again at level 1**, keeps skills and attributes, and raises the level cap. So every step makes a creature stronger than it could ever have become before.
- Humans and similar races do not change shape. They advance through **classes**: Warrior to Knight to Paladin.

## 9. Adventurers and civilisation

- **Adventurers** are individuals with motives: money, fame, revenge, family debt, curiosity. They age, form friendships and rivalries, get injured, retire and die.
- **Overhunting is real.** When too many hunt on one floor, prey runs out and profits fall. Prices for scarce materials rise, the desperate go deeper, others leave for another dungeon, and the guild may forbid hunting a species for a while.
- **Classes have tiers, from 1 to 5.** Whoever reaches the level cap of a class advances to one of the next tier. This starts the level again, keeps skills and attributes and raises the cap. Which classes are offered depends on how someone has lived: a warrior who survives near death can become a berserker, a mage shaped by dark mana a gravecaller. The craftsmen improve too, from apprentice smith to runesmith.
- **Danger makes famous.** Every death and every terrible monster spreads the name of the dungeon: through the region, the kingdom, the continent, the world. A famous dungeon attracts stronger people, and in the end whole parties of heroes who want to destroy its core.
- **The Guild** ranks people from F to S, posts quests, records maps and monster knowledge, and sets bounties on named monsters.
- **Parties** form by role, trust and rank, and decide for themselves when to go deeper or retreat.
- **Knowledge is real.** Adventurers only know about a new monster once a survivor has reported it. If everyone dies, the guild only knows that a party vanished.
- **The town** grows with the dungeon: smiths, healers, inns, a school, a black market. If the dungeon dies, so does the town.
- **It changes with its history.** Prosperity over many weeks decides how many homes the town can feed. A hamlet of wooden houses becomes a village, a market town and in the end a city of stone behind walls, or it empties, and the forest takes it back. The oldest houses stay, burnt ones are built again in the style of the day, great heroes get a statue or give their name to the inn, and every fallen adventurer has a stone in the graveyard.
- **Citizens** farm, bake, build, trade and stand guard. They have homes, marry, have children and grow old. Children can take over a craft or join the guild. They live outside of the dungeon's food chain.
- **Equipment has a history.** The sword of a fallen hero stays in the dungeon, and a goblin may pick it up.
- **In Whole World:** kingdoms, trade, war, demon lords and summoned heroes.

## 10. The isekai layer

- **"The System"** is a real part of the world. It announces level-ups, new skills and evolutions, and the most important events reach everyone: *"A new Demon Lord has awakened."*
- **Reincarnated souls** appear rarely. They keep a mind from another world, receive a strong gift, and behave differently: they plan, invent things and cooperate across species.
- **Your own souls:** in God mode you can design a person or monster down to skills, looks and gear, and bring it into the world as a reincarnated soul with a gift of your choice. Creations can be saved and shared. Rarely, such a soul also appears by itself.
- **Memory:** clever creatures remember who hurt, healed or saved them, and who killed their family. Grudges are passed on to children, so feuds grow by themselves, and so do friendships between species.
- Open mystery for later: who built the System, and why?

## 11. View and interface

- **Layers:** scroll up and down through levels, from town and surface down to the deepest floor. The level below is visible, darkened, through holes and shafts.
- **Time controls:** pause, 1x, 5x, 20x, and "run until something important happens".
- **Status window:** the classic isekai panel for any creature, with stats, skills, titles, family tree and life story.
- **Chronicle:** a searchable history of the world, filtered by importance.
- **Follow mode:** pin favourites and get notified about them.
- **Map overlays:** mana, danger, territory, species, traffic.

### Graphics

Everything is drawn with original pixel art, built from layers. Skin, fur, slime and goblin colours are inherited, hair and clothes vary from person to person, and attunement to mana tints a creature. Letters are still available with one key.

## 12. Technical plan

- **Simulation and display are separate.** The simulation runs without graphics, so hundreds of years can be tested automatically to check that species do not simply die out.
- **Language:** C# for the simulation, because thousands of creatures thinking at once needs the speed. Small interface scripts can be GDScript.
- **Content as data files.** Species, skills, evolutions and items are defined in data, so new ones can be added without changing code. This also makes modding possible.
- **Modding:** the base game and mods use the same files. A `mods` folder can add entries or change single fields, and mistakes are reported in the game instead of crashing it. Skills, evolutions, bloodlines and items will follow the same rule. See `MODDING.md`.
- **Same seed, same world,** as long as nobody interferes. That makes errors reproducible.
- **Modes as controllers.** A creature receives its decisions from the AI or from the player. The simulation does not care which, so three modes do not mean three games.
- **First performance target:** 1,000 fully simulated creatures at 20x speed. To be measured early, not assumed.

## 13. Roadmap

Each step ends with something you can run and judge.

| Step | Content | What it must prove |
|---|---|---|
| **1. Living cave** (built) | One layer, moss, rats, slimes, goblins. Hunger, hunting, breeding, death. Time controls and status window | The ecosystem stays stable, and watching it is fun |
| **2. Skills and evolution** (built) | Learning, inheritance, gifts, rarities, bloodlines, first evolution trees, corpse-eating slimes, first undead | Individuals become memorable |
| **3. Deep dungeon** (built) | Several floors, stairs, digging, mana loop, dungeon core with guardian, monster cores, first ant colony | Floors develop their own character |
| **3b. Deep dungeon, second part** (built) | Biomass and body parts, loot, traps, saving and loading | Every floor is worth a visit |
| **4. Adventurers** (built) | Town, guild, quests, parties, knowledge, economy, crafting, wear and repair, kinds of mana, graphics | Both sides adapt to each other |
| **5. God mode complete** (built) | Spawning, blessings, disasters, world settings | First fully playable version |
| **6. Dungeon Core mode** | Building, mana budget, defeat | It works as a strategy game |
| **7. Character mode** | Direct control, limited vision, evolution choices | It works as an RPG |
| **8. Whole World** | World map, levels of detail, kingdoms, demon lords | Scale without losing the individuals |

God mode comes first because its tools are also needed for testing. Whole World comes last because it depends on everything else.

## 14. Biggest risks

- **Scope.** This is several games in one. Finishing each step before starting the next is the protection.
- **Boring stability or sudden collapse.** Ecosystems tend towards one or the other. Automated long runs from step 1 onwards should catch it.
- **Too much happening unseen.** If you miss the best stories, they might as well not exist. The chronicle and notifications are core features.
- **Combinations that break everything.** Expected, and partly wanted. Costs, slots and natural enemies keep them rare.

## 15. Open questions

None of these block the first steps. The suggestion applies unless decided otherwise.

| # | Question | Suggestion |
|---|---|---|
| 1 | How dark should it be? | Deadly and serious, with little visible blood |
| 2 | Can you switch between modes freely in one world? | Yes, as a world setting |
| 3 | Does naming a monster give it power? | Yes, and it costs the one who gives the name |
| 4 | Final title of the game | Decide before any release |
