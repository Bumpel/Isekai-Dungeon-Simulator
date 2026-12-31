# Ideas to pick from

*30 December 2026.*

**Decided on 30 December 2026:** everything on this list is wanted, except **15** (Dayfolk), **103** (a prophecy that is really true) and **105** (dungeons have children). **104** (the System can be conquered) must be configurable: on or off, and which rules may be changed.

**Built so far:** block A (memory of persons), block B (families in town), and the ideas 1, 2, 4 to 10, 11 to 14, 18 to 21, 24, 68 to 72, 74 to 77, 81, 82, 84, 88, 90, 91, 94.

**Also built on 31 December 2026, and not on this list:** larger floors, 20 floors, landscapes, mana that grows denser with depth, tides of mana, waystones, spirits of concepts apart from elementals, changes without a higher tier, 37 new forms and 27 classes.

**Order of building:** first block A (memory of persons), then the cheap ideas with a big effect (2, 6, 7, 14, 18, 74, 88, 94), then the stories that need block A, then the rest. Block C is only needed for 97 now.

**How to read it**

- **Effort:** S = small, M = medium, L = large. These are estimates from reading the code, not promises.
- **[rule]** after a skill: the simulation needs a new rule for it. **[data]**: it works with a normal entry in `data/skills/`, using effects and deeds that already exist.
- **Needs A, B or C:** the idea needs one of these building blocks first. Each block opens the door to many ideas, so they are good first steps.
  - **A: Memory of persons.** Creatures remember who hurt, helped or raised them. The concept plans this, but it is not built yet.
  - **B: Families in town.** Today people only arrive, they do not marry or have children.
  - **C: A second copy of the world.** The game copies the world in the background and lets the copy run ahead. Possible because the same seed gives the same world.

---

## 1. My ten favourites

**1. What people say comes true** (M)
Survivors exaggerate in the inn: a fat rat becomes "the Demon of Floor Two". The more people believe the story, the more the rat really gets what the story says: size, fear, in the end a skill. It is fun because drunk adventurers create their own boss, and nobody in town understands how. Uses guild knowledge, renown, titles and bounties.

**2. The one who looks back** (S)
Very rarely, a creature with a great mind notices that it is being watched. When you select it, it turns to the screen, and from then on its life story is written to *you*: "You again. Where were you when my sister died?" Nobody expects this from a simulation. Uses the Mind attribute, follow mode and the life story. At first it should only change text and picture, so that watching never changes the world.

**3. Souls travel between your worlds** (S to M)
When a famous creature dies, its soul can appear in another of your worlds, or in the world of a friend, as a reborn being with one old skill and a few memories. Your own dead hero comes back as a slime, and you are the only one who recognises the name. Uses the Otherworlder skill, the files for your own beings and the saved worlds.

**4. The dungeon upstairs** (M)
Clever monsters look at the town and see a dungeon: full of treasure, traps and dangerous beings. They form parties with ranks and quests ("Bring back the innkeeper's soup pot") and are sure that the smith is the boss of the floor. It is funny and dangerous at once, and both sides suddenly look the same. Uses parties, quests, loot and the way into town that the stampede already has.

**5. Raised by the wrong family** (M, needs A)
A mother who has lost her young takes in an orphan of another kind: a goblin among ogres, a rat among ants. The child learns the skills of its new family, does not attack them, and is a stranger to its own kind. Later it has to choose a side, or it brings both sides together. Uses teaching, affinity, colonies and the enemies of a species.

**6. The curse that changes its owner** (S)
One curse exists in the whole world, the *Heavy Crown*. Its holder grows stronger every year but never sleeps well, and everyone wants to fight them. Whoever kills the holder gets the crown with all the power it has collected. The chronicle keeps the list of all holders. It ends only when a holder dies of old age and has not killed for a year. Uses unique skills, duels and the chronicle.

**7. The dungeon becomes what it eats** (S)
The core keeps a little of everyone who dies inside. Many thieves make it greedy, many priests make it gentle, one great hero makes it strangely honourable. So the town shapes its own enemy without knowing it. Uses the temperament of the core and the deaths it already counts.

**8. The System corrects itself** (M)
Every few years the System counts all skills in the world. What everyone uses becomes a little weaker, what is almost forgotten becomes stronger. All hear the message: "*Fire Bolt* has been used 40,000 times. The world is tired of it." Mages lose their income, and an old hermit is suddenly a master. It also helps the balance of the game. Uses the skill counts and the voice of the System.

**9. The dead finish their work** (S to M)
An adventurer dies on a quest, rises as an undead, and still wants to finish it. It collects the last rat hides and climbs to the guild. Undead fall apart outside dense mana, so it has only a few hours to hand them in. Its old party stands in the hall and knows the face. Uses rising corpses, kept names, quests and parties.

**10. The Hollowface** (M)
A new creature that takes the face, name and gear of a dead adventurer and goes "home" to town. It pays for its room, joins parties and learns to like the people. Some forget that they are monsters. Then the real corpse is found. Comes from corpses that lie forgotten beside dense dark mana. Evolution: *Hollowface → Many-Face* (changes identity every season), *→ Perfect Copy* (does not know the truth), *→ Household* (a whole false family).

---

## 2. Races and creatures

**11. Threadling** (M)
*Different:* a small worm that has no life of its own. It lives inside another creature and slowly takes over its decisions. If the host dies, it needs a new one within hours. *Arrives:* eggs in corpses that somebody eats. *Evolution:* Threadling → Puppeteer (several hosts) → Crown Worm (sits in a king and rules through him), or → Second Soul (helps the host, and both grow stronger).

**12. Rust Moth** (S to M)
*Different:* it does not want your blood, it wants your sword. It eats the condition and the enchantments of equipment. Poor beginners are safe, rich heroes run. *Arrives:* where many broken or lost things lie. *Evolution:* depends on its meals. Rust Moth → Rune Moth (wings full of enchantments) → Moth of a famous blade, which carries the name of the weapon it ate. Its silk makes the best cloaks.

**13. Hoarder Crab** (M)
*Different:* it is as strong as the thing it lives in. It starts in a skull, moves to a helmet, then to a chest, and one day it wears a house. *Arrives:* wanders in from underground water. *Evolution:* Skull Crab → Chest Crab → House Crab → Keep Crab, a walking fortress. Small monsters rent rooms in the largest ones.

**14. Toll Troll** (S)
*Different:* it does not hunt. It sits on a staircase, and whoever wants to pass pays. Adventurers and monsters both wait in line. *Arrives:* grows slowly out of stone at stairs that many use. *Evolution:* follows the payment. Gold → Gilded Troll, food → Mountain Belly, blood → Gate Butcher, stories → Lorekeeper, who knows more than the guild.

**15. Dayfolk** (M to L)
*Different:* tiny people with clear minds who live only ten days. In one year they pass through dozens of generations, with kings, wars, schools and new bloodlines. To them one goblin is an eternal god. *Arrives:* hatches from pools in light mana. *Evolution:* the people evolves, not the person: Dayfolk → Lanternfolk → Folk of the Long Day, who have learned to live a whole month. Needs a strict limit on numbers for speed.

**16. Deepborn** (M, needs B)
*Different:* grandchildren of adventurers who never came home. They know every trap and see in the dark, but believe that the sky is a fairy tale. The guild counts them as monsters, they count the guild as invaders. *Arrives:* when lost people survive below and found families. *Evolution:* own classes instead of the normal ones: Tunnel Child → Moss Farmer, Blind Archer or Core Pilgrim → Voice of the Deep.

**17. Choirfolk** (M)
*Different:* water people whose magic is a song. One singer is weak, ten together can put a whole floor to sleep. Each has one part of the song, so every death leaves a hole in it. The last survivor still sings only its own part. *Arrives:* large pools in water mana. *Evolution:* Singer → Soloist (leaves the choir and becomes dangerous alone), or → Conductor → Tidemother.

**18. Dungeon Cat** (S)
*Different:* taming works the other way round. The cat chooses its human, ogre or lich, and leaves when it is bored. Nobody attacks it, nobody knows why. It has nine lives and counts them. *Arrives:* it was always there. *Evolution:* Cat → Old Cat → Cat With One Life Left, which suddenly fights like a legend to protect somebody.

**19. Coin Beetle** (S)
*Different:* asleep, it looks exactly like a gold coin. It travels in purses, is paid to the smith, and lies in the money box of the town. Then it hatches and eats real gold. Prices go crazy. *Arrives:* in chests the dungeon has made. *Evolution:* Copper Beetle → Gold Beetle → Mint Queen, who turns a treasure room into a nest.

**20. Waking Things** (M)
*Different:* a creature that lives in an item slot. A weapon with enough history wakes up. It has a character made from those it has killed, chooses its owner and can refuse to cut. *Arrives:* from named items after many owners. *Evolution:* Named Thing → Whispering Thing → Willing Blade (helps) or Hungry Blade (commands) → Walking Weapon, which keeps a person as its servant.

**21. Ashbird** (S to M)
*Different:* only one exists, and it cannot stay dead. When it dies it becomes ash, and the place of its next birth decides what it will be. The ash looks like normal loot, so it may hatch in the market hall. *Arrives:* once, with the first great fire. *Evolution:* reborn in fire → Sunbird, in dark → Nightbird, in a town → Hearthbird, which protects the town.

**22. Dream Tapir** (M)
*Different:* it hunts only sleepers and eats what they have lived through. The victim loses fear and nightmares, but also the deeds it needed for its next evolution. Broken veterans pay to be eaten. *Arrives:* where many rest in the same place. *Evolution:* Tapir → Nightmare Keeper (gives the bad dreams to others), or → Gentle Forgetter → Sleep Without End.

**23. Stone Whale** (L)
*Different:* a giant that swims through rock and leaves tunnels between floors. What it swallows does not die at once: its belly is a tiny dungeon with its own moss, prey and lost adventurers. *Arrives:* when the dungeon becomes very deep. *Evolution:* Stone Calf → Stone Whale → Island Whale, which stops swimming and becomes a floor.

**24. Walking Grimoire** (S to M)
*Different:* a book with legs that wants to be read. It copies one skill from everyone who comes close, and whoever catches it can learn one. Everybody hunts it, nobody wants to kill it. *Arrives:* from the notes of a mage who died in dense mana. *Evolution:* Notebook → Grimoire → Forbidden Volume (reads the reader), or → Living Library, a quiet hall that heals and teaches.

**25. The Unlisted** (M to L)
*Different:* the System does not know them. No status window, no level, no experience for killing them, and skills do nothing to them. Only muscles, steel and numbers count. So the hero is helpless, and a hundred rats save the world. *Arrives:* through cracks below the deepest floor. *Evolution:* none that anyone understands. Their window says only "?", then "??". They are also a clue to the mystery of the System (see 86).

---

## 3. Skills

### Combat

| No. | Skill | Effect | How to get it | |
|---|---|---|---|---|
| **26** | Unfinished Duel | Two who fought without a winner grow stronger against each other, until one falls | The same enemy escapes from you three times | [rule], needs A |
| **27** | Rear Guard | Whoever stays behind while the group flees becomes almost impossible to move or kill for a short time | Be the last to leave a lost fight, and survive | [rule] |
| **28** | Breakblade | Breaks the own weapon for one enormous hit. The more famous the weapon, the greater the hit | A weapon breaks in your hand three times | [rule] |
| **29** | Scar Lesson | Learns a weak form of the skill that almost killed it | Come close to death 12 times | [rule] |
| **30** | Empty Hands | Strong with no weapon and no armour. Every item you wear takes a part away | Win fights after your gear has broken | [rule] |

### Magic

| No. | Skill | Effect | How to get it | |
|---|---|---|---|---|
| **31** | Long Chant | A spell that takes half a day and cannot be interrupted. Everyone knows where you are | Mana Control at level 10 and great patience | [rule] |
| **32** | Echo of the Place | Casts again the last spell that was used at this spot, no matter whose it was | Live where many spells were cast | [rule] |
| **33** | Home Soil | The ground around your nest slowly takes your kind of mana. Fire and water families fight wars of colour over the map | Be fully attuned for a long time | [rule] |
| **34** | Dead Air | Nobody can use magic close to you, not even your healer | Survive many spells with almost no magic of your own | [rule] |
| **35** | Secret Word | A spell that is stronger the fewer beings know it. Teaching it makes you weaker, so masters are lonely | A rare gift, or found in a sealed chest | [rule] |

### Summoning and taming

| No. | Skill | Effect | How to get it | |
|---|---|---|---|---|
| **36** | Wrong Number | Calls a real creature from somewhere in the world, in the middle of its dinner. It is angry, and later it goes back and remembers you | Fail at summoning too often | [rule] |
| **37** | Call My Younger Self | Calls you as you were before your last evolution. It is afraid of what it will become | Evolve three times | [rule] |
| **38** | Mother's Call | All living children come, wherever they are and whatever they have become. A plain rat calls, and a Void Rat arrives | Have 25 children | [rule] |
| **39** | Shared Life | Master and companion each get one skill of the other. If one dies, the other loses half its strength | Fight side by side for a year | [rule] |
| **40** | Reverse Leash | A tamed creature with the better mind becomes the master, and the master does not notice | Be tamed, then become cleverer than your owner | [rule] |

### Crafting

| No. | Skill | Effect | How to get it | |
|---|---|---|---|---|
| **41** | Bottled Spell | Puts one spell into a bottle that anybody can throw. Goblins with bottled Flame Lances change every plan | Know a spell and make many items | [rule] |
| **42** | Join Two Legends | Forges two named weapons into one that keeps both histories, and both enemies | Smithing at level 10, and two named weapons | [rule] |
| **43** | Maker's Mark | No weapon you made can hurt you or your children. Smiths sell to both sides and sleep well | Make 30 items | [rule] |
| **44** | Close the Door | Puts rock back into tunnels. Good for safe nests, and for prisons | Dig very much, and fear something | [rule] |

### Social

| No. | Skill | Effect | How to get it | |
|---|---|---|---|---|
| **45** | Buy My Life | Offers food or treasure to an attacker, who often accepts and lets you go | Survive near death with full bags and a clear mind | [rule] |
| **46** | Go-Between | Two groups that would fight stop and talk, as long as you stand between them | Live among another kind | [rule], needs A |
| **47** | Not Me | The attacker suddenly prefers the person beside you | Flee in a group 15 times | [rule] |
| **48** | Eulogy | Speak beside a fallen friend: the body will not rise, and each listener learns a little of what the dead one knew | See many die, with a mind above 30 | [rule] |
| **49** | Martyr | If you die in front of your followers, all of them become braver and stronger for the rest of their lives | Lead many, with great Spirit | [rule] |

### Body

| No. | Skill | Effect | How to get it | |
|---|---|---|---|---|
| **50** | Shed Skin | Leaves an empty skin and all wounds behind. Hunters attack the skin | A thick hide and many wounds | [rule] |
| **51** | Living Pocket | Swallows things and friends without hurting them, and carries them past the enemy | Absorb many bodies without being hungry | [rule] |
| **52** | Long Sleep | When there is no food, sleeps for years. Wakes up in a world where nobody knows its name | Almost starve several times | [rule] |
| **53** | Small on Purpose | Needs little food and is hard to see, but stays weak: less *hunger*, more *stealth* and *dodge*, less *strength* | Starve often, and know Stealth | [data] |
| **54** | Poison Kitchen | Merge of Poison Resistance and Gravefeeder. Eats rotten things with joy, and its bite becomes venomous | Both skills at level 6 | [data] |

### Mind

| No. | Skill | Effect | How to get it | |
|---|---|---|---|---|
| **55** | Knows Every Stone | A master on the home floor, lost and weak everywhere else | Spend a whole life on one floor | [rule] |
| **56** | Make Room | Forgets one skill on purpose, frees the slot and learns the next one faster | All skill slots full, with a clear mind | [rule] |
| **57** | Last Memory | Touches a corpse and sees who did it. The start of revenge, and of detective work | Find dead relatives | [rule], needs A |
| **58** | Deep Listening | Merge of Night Vision and Trap Sense. Sees less far, but notices traps and is hard to find | Both skills at level 6 | [data] |

### Forbidden or cursed

| No. | Skill | Effect | How to get it | |
|---|---|---|---|---|
| **59** | Borrowed Levels | Ten levels today. The System takes back fifteen in one year, and it is always on time | Offered to those who lose a fight and beg | [rule] |
| **60** | Name Eater | Eats the name of the victim. In the chronicle there is only a black bar where the victim's deeds were | Eat three beings with a name | [rule] |
| **61** | Last of the Line | A bloodline has a fixed amount of power, shared by all living members. Fewer relatives means more for you | An awakened bloodline and a death in the family | [rule] |
| **62** | Soul Swap | Two beings change bodies and keep their minds. A slime now owns the body of a hero, and the hero has to explain it | A cursed trinket, or a failed resurrection | [rule] |

### Comic

| No. | Skill | Effect | How to get it | |
|---|---|---|---|---|
| **63** | Side Character | Nobody notices or remembers you, and no bounty can be set on you. The chronicle writes: "Somebody else was also there" | Be the only survivor of three parties without killing anything | [rule] |
| **64** | Grandmother's Look | Immune to the terror of anyone she knew as a child. The Plague Lord puts his plague away | Live to see your grandchildren evolve | [rule] |
| **65** | Wrong Appraisal | Sees completely wrong levels and is very sure about them. Attacks dragons, runs from slimes | A gift that nobody asked for | [rule] |
| **66** | Terrible Singing | Enemies hesitate, and everybody knows where you are: more *fear*, much less *stealth* | A gift, very happily used | [data] |
| **67** | Chest Fever | Runs faster and sees further, but steps into every trap: more *speed* and *sight*, less *trap sense* | Open 15 chests | [data] |

---

## 4. The world

### Events in the world and the dungeon

**68. The Night Without Hunger** (S)
Once a year the mana stands still, and for one night nobody is hungry or angry. Hunter and prey sit in the same cave. Some leave as friends, some as a couple, and one uses the night to look for the weak spots of the others.

**69. Two hearts** (M)
A monster with a mighty core stops obeying and becomes a second dungeon core while the first is still alive. The floors split into two countries, each with its own temperament, guardian and keepers. The adventurers can help one side.

**70. The Collector** (M)
The guardian does not age, liches do not die, and you bring back the dead. Somebody keeps count. When too many have cheated death, a calm grey figure walks into the dungeon and visits them one by one, and nobody else. Your own miracles bring it too.

**71. The dungeon turns over** (M)
A cunning core changes the order of two floors in one night. Beginners step out of the town into Ember Halls. All maps are wrong, and rats meet things they have only heard about.

**72. Called away** (S)
In the middle of a fight a hero disappears in light: another world has summoned *them*. Years later they return with strange clothes, an unknown skill, and a party that is old or dead.

**73. The school trip** (S to M, needs B)
When the first floor has been quiet for a long time, the town sends a class of children to look at the moss. Usually all goes well. Sometimes one child too few comes home (see 5).

### Society and economy

**74. The false hero** (S)
A coward is the only survivor and claims all the kills of the dead. The lie brings fame and rank, and then a quest that fits the rank. Most die. A few grow into the lie.

**75. Monster cuisine** (M)
The innkeeper invents dishes from what the hunters bring. A famous dish makes one species almost die out. And whoever eats monsters every day collects a little biomass: after some years the best customers have night eyes, or a small tail.

**76. The pawnshop for skills** (M)
In a side street you can leave a skill and get gold. If you do not pay in time, somebody else buys it. The poor lose their gifts, rich children wear bought talents, and one day a monster comes to buy.

**77. Bring them home** (S)
Families pay to get a body back before slimes eat it or it rises. A new kind of quest and a new kind of people: quiet specialists who do not fight and know the dead better than the living.

**78. Schools with a secret** (M)
A master changes a skill a little and gives it a name. Pupils pass the changed form on, and after three generations two schools of the same sword skill are enemies. If the last pupil dies, the technique is gone, until someone finds the notebook.

**79. Old maps** (S to M)
Parties walk by maps, and maps have a date. The core digs, ants dig, stairs move. Fresh maps are expensive, forged maps are cheap, and a cunning core leaves maps in its own chests.

**80. The betting table** (S)
The inn takes bets: who comes back, who will be the next guardian. Where there is money, somebody helps luck: a cut rope, a sold secret, a warning that never arrived.

### Monsters and people

**81. The shop on floor three** (M)
A clever goblin finds out that selling is safer than fighting. It collects what the dead leave behind and sells it to the living, sometimes to the brother of the last owner. Both sides protect the shop, until somebody recognises a ring.

**82. Alive is worth more** (M)
Thinking monsters stop killing the beaten and lock them up instead. The guild pays. While they wait, prisoner and guard teach each other words and skills.

**83. The fixed fight** (S to M, needs A)
An adventurer and an ogre notice that a good fight without a winner brings both of them fame. So they meet every month and pretend. The town pays, the tribe cheers, and one day a real hero wants to help.

**84. Rank F, slime** (M)
A monster that has saved several people asks for a guild card. The guild votes. With a yes it can take quests and live in town, and half of the parties refuse to eat at the same table.

### Religion and politics

**85. They build a religion around your clicks** (M)
Priests look for a meaning in everything you do as a god. You strike two goblins with lightning, and now goblins are unholy. You feed one slime, and it gets a temple. Two schools of priests explain you differently and begin to hate each other. They notice when you do nothing, too. Uses faith and the list of your deeds.

### The mystery of the System

**86. A different truth in every world** (M)
Each world secretly chooses who built the System and hides clues on deep floors, in old books and in the words of dying cores. Possible truths: it is a lullaby that keeps something huge asleep. It is the last core of a world that no longer exists. It is the homework of a young god. It was built by somebody who has not been born yet, *in this world*. Or it was you.

**87. Messages for somebody else** (S)
Rarely the System says something it should not: "Welcome back" to a newborn rat, "Attempt 7" when a hero dies, a name from a century that has not come yet. Some are clues for 86, and collectors in town write them down.

**88. The First Ever** (S)
The System rewards whoever does something for the first time in the history of the world: walk through all floors without killing, die three times, make peace with an enemy species. The skill it gives exists only once. After some years, people start to search for things that nobody has done.

**89. The people without levels** (M)
A small faith believes that the numbers are chains. Its members refuse levels, classes and skills. Everyone laughs at them, until the Unlisted (25) arrive and only they can fight.

### Long stories that grow by themselves

**90. The feud** (M, needs A, stronger with B)
A goblin kills a father. The son comes back for revenge, then the goblin's daughter for hers. After four generations nobody knows the reason any more, but both families have a weapon with a name and a song about the other. It can end in a duel, or with two tired grandchildren.

**91. The sealed one** (M)
Heroes meet a monster they cannot kill, so they lock it behind a seal and leave a warning. The seal lasts eighty years, the memory only fifty. Then someone finds a beautiful door.

**92. The town becomes a floor** (M to L)
When a town is too poor or too often attacked, the last people leave. The dungeon grows upwards into the empty houses. Goblins run the inn, badly but with love. Years later new settlers build a town above it, and explorers find a guild hall below.

---

## 5. For you, the player

**93. A life on one page** (S to M)
One click turns any creature into a page with portrait, family tree, great deeds, scars and last words. You can save it as a picture and send it to a friend.

**94. The town newspaper** (S)
Once a month a short page with news, gossip, obituaries and advertisements. It knows only what the town knows and is often wrong. It is the easiest way to see what you have missed.

**95. The world names its own ages** (S)
The game looks back and divides history into ages: "The Age of the Rat King, year 12 to 31". A timeline lets you jump to each of them. After a hundred years, a world feels like a history book.

**96. Through the eyes of the guild** (M)
A view in which you see only what the guild knows: old maps, wrong monster names, missing parties. You write down what you think has happened. Then you lift the curtain and see the truth.

**97. What if I had done nothing?** (M, needs C)
After a miracle you can ask for the other world, the one without it. The game lets the copy run and shows the difference: "Without you, Grix dies on day 12, and the ants own floor three."

**98. The director** (M)
A camera that feels tension: old enemies on the same floor, a party without a healer, a duel tonight. It moves there *before* it happens and shows the scene slowly. Good for watching while you do something else.

**99. One-finger god** (S)
Challenge cards with a strict rule and a goal. "Only one miracle per year, and the town must live for fifty years." "You may only give names." "Bring one rat to tier 5." The result is a short text with the seed that you can share.

**100. Patron of a house** (S)
Choose one family, and only its members can receive your blessings. Goal: ten generations. You will love the clever daughter and be stuck with her brother.

**101. The museum between the worlds** (S to M)
Rooms outside of all worlds, where your greatest things collect: named weapons, extinct species, the last page of dead towns. You can take one object out and hide it in a new world.

**102. The list with black shapes** (S)
A page of rare things that can happen, each only a dark shape and a hint: "It sat down between them." It fills itself when you see them. So you know that there is still something out there.

---

## 6. Three bold ideas

**103. A prophecy that is really true** (M to L, needs C)
When an oracle speaks, the game secretly lets a copy of the world run one year ahead and looks at what happens. Then the oracle says it, in dark words. The prophecy is real. But now people know it and act differently: the king locks his son away, and perhaps *that* is how it comes true.
*Risks:* The copy costs memory and time, and must run in the background without making the game slow. Small changes grow quickly, so many prophecies would fail as soon as they are spoken. It works best for a short time ahead, for large events, or with fate pushing gently.

**104. The System can be conquered** (L)
Below the deepest floor stands an empty chair. Whoever reaches it, hero, slime or lich, may change *one rule* for the whole world for ever: "The dead do not rise." "Children keep all skills of their parents." "Nobody learns fire." The next one can change another. After three hundred years, no two worlds follow the same rules.
*Risks:* One bad rule can kill everything. So rules must come from a tested list, and each needs long test runs. It also takes some of the secret away from the System, so it should be very rare. It fits together with 86.

**105. Dungeons have children** (L)
A core is alive, so let it have a family. A core shard that an adventurer carries away can grow into a new dungeon somewhere else, with the temperament, the known monsters and the old grudges of its parent. Dungeons inherit, change, compete for ley lines and adventurers, and die out. The largest creature in the game would be the dungeon itself.
*Risks:* It needs the Whole World step, so it cannot come soon. Several dungeons cost a lot of computing time, and most of them must run in a simpler way. There is also the danger that you lose sight of single creatures, which are the heart of the game.

---

## If you do not know where to start

- **Much effect for little work:** 2, 6, 7, 14, 18, 74, 88, 94.
- **The best foundation:** block A (memory of persons). It opens 5, 26, 46, 57, 83 and 90, and makes almost every other story better.
- **They belong together:** 1 with 94 (the newspaper spreads the rumours), 25 with 86 and 89, 9 with 77, and 97 with 103 (same technology).
