namespace IsekaiSim;

// These classes mirror the JSON files in data/ and mods/.
// JSON uses snake_case: LifespanDays is written "lifespan_days".

public sealed class SpeciesDef
{
    public required string Id { get; init; }
    public string Name { get; init; } = "";
    public string Description { get; init; } = "";
    public string Family { get; init; } = "beast";
    /// <summary>Forms of one lineage are kin: they breed with each other and do not hunt each other. Default: the own id.</summary>
    public string Lineage { get; set; } = "";
    /// <summary>0 for a basic form, 1 and up for evolved forms. Higher tiers have more skill slots.</summary>
    public int Tier { get; init; }
    /// <summary>Species of its children. Default: the own id.</summary>
    public string Offspring { get; init; } = "";
    /// <summary>Skill ids that every member has from birth.</summary>
    public List<string> Skills { get; init; } = [];
    /// <summary>How it comes into the world, if it is not only born.</summary>
    public FormingDef? Forms { get; init; }
    /// <summary>Has roots: never moves, and strikes only within its reach.</summary>
    public bool Rooted { get; init; }
    /// <summary>How far its blows reach, in tiles.</summary>
    public int Reach { get; init; } = 1;
    /// <summary>No blood: poison does nothing.</summary>
    public bool Bloodless { get; init; }
    /// <summary>Nobody attacks it, and it attacks nobody.</summary>
    public bool Untouchable { get; init; }
    /// <summary>Sits at the stairs and wants something from everyone who passes.</summary>
    public bool TakesToll { get; init; }
    /// <summary>A book on legs: collects skills, and teaches one to whoever catches it.</summary>
    public bool Book { get; init; }
    /// <summary>Burns down to ash when it dies, and rises from it where the ash lies.</summary>
    public bool Reborn { get; init; }
    /// <summary>Lives in towns and is chased with brooms, not with swords.</summary>
    public bool Vermin { get; init; }
    /// <summary>Visits those who have cheated death.</summary>
    public bool Collects { get; init; }
    /// <summary>Lives in things, and is as strong as they are.</summary>
    public bool Hoards { get; init; }
    /// <summary>Lives in other creatures.</summary>
    public bool Worm { get; init; }
    /// <summary>Lives on moss or mana. These are the ones who feed all others.</summary>
    internal bool Grazes => Diet.Moss + Diet.Mana / 20 >= 0.8;
    /// <summary>Moss grows where it walks.</summary>
    public bool Greens { get; init; }
    /// <summary>Its bite goes into armour and weapons, and it lives on them.</summary>
    public bool EatsGear { get; init; }
    /// <summary>More than 1: it comes back after death, one life poorer.</summary>
    public int Lives { get; init; } = 1;
    /// <summary>Looks like a treasure chest while it rests.</summary>
    public bool Mimic { get; init; }
    /// <summary>The other side of "prey": who hunts it, and how gladly. Lets new species join the food chain without changing others.</summary>
    public Dictionary<string, double> HuntedBy { get; init; } = [];
    /// <summary>Eats corpses even when it is not hungry.</summary>
    public bool Scavenger { get; init; }
    public bool Undead { get; init; }
    /// <summary>Set for undead patterns such as "zombie": every species that can rise gets its own version of it.</summary>
    public UndeadPattern? Pattern { get; init; }
    /// <summary>For undead: the living species it was made from. Filled by the loader.</summary>
    public string Origin { get; init; } = "";
    /// <summary>For undead: the pattern it was made from. Filled by the loader.</summary>
    public string MadeFrom { get; init; } = "";
    /// <summary>Has hands and enough sense to use weapons and armour.</summary>
    public bool UsesItems { get; init; }
    /// <summary>Attacks its prey even when it is not hungry.</summary>
    public bool HatesLiving { get; init; }
    /// <summary>Species or lineages it attacks on sight, hungry or not. List them on both sides for natural enemies.</summary>
    public List<string> Enemies { get; init; } = [];
    /// <summary>Stays where mana is at least this dense and does not hunt beyond it. 0 for free creatures.</summary>
    public double BoundToMana { get; init; }
    /// <summary>Share of a victim's food value gained by killing.</summary>
    public double LifeDrain { get; init; }
    /// <summary>Whether its corpse can come back as an undead.</summary>
    public bool CanRise { get; init; } = true;
    /// <summary>The character drawn on the map.</summary>
    public string Symbol { get; init; } = "?";
    public string Color { get; init; } = "#ffffff";
    /// <summary>Id of a name list. Creatures without one are numbered until they become notable.</summary>
    public string NameList { get; init; } = "beast";
    public bool NamedAtBirth { get; init; }
    /// <summary>Title for whoever kills many of this species, such as "Ratbane".</summary>
    public string SlayerTitle { get; init; } = "Slayer";

    public int StartCount { get; init; }
    /// <summary>Floors where it lives from the start, by their name in data/worlds, and how many. The same as an entry in "start_counts" there, but kept with the species.</summary>
    public Dictionary<string, int> StartsOn { get; init; } = [];
    /// <summary>Landscapes from data/biomes in which it is at home. The same as an entry in "home" there.</summary>
    public List<string> LivesIn { get; init; } = [];
    public AttributesDef Attributes { get; init; } = new();
    public double Speed { get; init; } = 2.0;
    public int Sight { get; init; } = 8;
    public double MaxEnergy { get; init; } = 50;
    public double HungerPerDay { get; init; } = 20;
    /// <summary>Food value of an adult body.</summary>
    public double BodyEnergy { get; init; } = 25;
    /// <summary>0 to 1: how well dense moss hides this creature.</summary>
    public double Camouflage { get; init; }
    /// <summary>Small enough to hide in burrows, where larger hunters cannot reach it.</summary>
    public bool UsesBurrows { get; init; }
    /// <summary>Also rests in burrows when nothing is wrong, which takes space from others.</summary>
    public bool RestsInBurrows { get; init; }
    /// <summary>0 to 1: how strongly it stays close to its own kind.</summary>
    public double Social { get; init; }
    public int LevelCap { get; init; } = 10;
    /// <summary>For peoples: how many of the newcomers in town belong to it.</summary>
    public double ArrivalWeight { get; init; }
    /// <summary>Role in a colony: "queen", "worker" or "soldier". Empty for everyone else.</summary>
    public string Caste { get; init; } = "";
    /// <summary>Only for queens: what the colony consists of.</summary>
    public ColonyDef? Colony { get; init; }
    /// <summary>How much food a worker can carry home.</summary>
    public double CarryCapacity { get; init; } = 10;
    /// <summary>How strongly mana shapes this species. 1 is normal.</summary>
    public double ManaAffinity { get; init; } = 1;
    /// <summary>Name for attuned members, for example "{0} Slime".</summary>
    public string ElementName { get; init; } = "";
    /// <summary>A spirit: every one of them is a part of a concept from data/concepts.</summary>
    public bool Conceptual { get; init; }
    /// <summary>Its name once its concept is known, for example "Spirit of {0}".</summary>
    public string ConceptName { get; init; } = "";
    /// <summary>Comes from a plane of fire, water, earth or wind and always belongs to that element.</summary>
    public bool Planar { get; init; }
    /// <summary>Only one can exist at a time: for spirits one per concept, for elementals one per plane.</summary>
    public bool OnlyOne { get; init; }
    /// <summary>Materials in its body and how many of them.</summary>
    public Dictionary<string, double> Drops { get; init; } = [];
    public double MaturityDays { get; init; } = 5;
    public double LifespanDays { get; init; } = 50;
    public DietDef Diet { get; init; } = new();
    public ReproductionDef Reproduction { get; init; } = new();

    /// <summary>Position in Content.Species. Set by the loader.</summary>
    internal int Index;
    internal int LineageIndex;
    /// <summary>Families whose body parts it has: its own, and for undead also that of the living species.</summary>
    internal string[] BodyFamilies = [];
    internal bool[] Hunts = [];
    internal double[] PreyValue = [];
    internal bool[] Foe = [];
    /// <summary>All of the above for a look around: 0 for kin, otherwise 2 foe, 4 hunts me, 8 hunted by me.</summary>
    internal byte[] Regards = [];
    internal List<SkillDef> SkillDefs = [];
    /// <summary>Forms this species can evolve into. Filled by the loader.</summary>
    [System.Text.Json.Serialization.JsonIgnore] public List<EvolutionDef> Evolutions { get; } = [];
    internal SpeciesDef Child = null!;
    /// <summary>Body parts of its family. Filled by the loader.</summary>
    [System.Text.Json.Serialization.JsonIgnore] public List<PartDef> Parts { get; } = [];
}

/// <summary>How a dead body differs from the living one. All values multiply those of the living species.</summary>
public sealed class UndeadPattern
{
    /// <summary>"{0}" stands for the living species.</summary>
    public string Name { get; init; } = "{0} Zombie";
    public double Strength { get; init; } = 1;
    public double Endurance { get; init; } = 1;
    public double Agility { get; init; } = 1;
    public double Magic { get; init; } = 1;
    public double Mind { get; init; } = 0.5;
    public double Spirit { get; init; } = 1;
    public double Speed { get; init; } = 0.8;
    /// <summary>Whether it still knows how to use a weapon, if the living species did.</summary>
    public bool KeepsItems { get; init; }
}

public sealed class AttributesDef
{
    public double Strength { get; init; } = 5;
    public double Endurance { get; init; } = 5;
    public double Agility { get; init; } = 5;
    public double Magic { get; init; } = 1;
    public double Mind { get; init; } = 1;
    public double Spirit { get; init; } = 1;
}

public sealed class DietDef
{
    /// <summary>0 to 1: how much of the food value is used. 0 means it does not eat this.</summary>
    public double Moss { get; init; }
    public double Corpses { get; init; }
    /// <summary>Food absorbed per day directly from the surrounding mana, where mana is 1. Shared with its own kind nearby.</summary>
    public double Mana { get; init; }
    /// <summary>Hunted species, lineages or whole families, and how much of the food value is used.</summary>
    public Dictionary<string, double> Prey { get; init; } = [];
}

public sealed class ReproductionDef
{
    /// <summary>"birth" needs two parents, "split" and "spores" need one, "colony" belongs to queens, "none" does not breed.</summary>
    public string Mode { get; init; } = "birth";
    public int LitterMin { get; init; } = 1;
    public int LitterMax { get; init; } = 1;
    public double GestationDays { get; init; } = 2;
    public double CooldownDays { get; init; } = 5;
    /// <summary>Energy share (0 to 1) needed before breeding.</summary>
    public double MinEnergy { get; init; } = 0.7;
    /// <summary>No breeding when this many of its kind are within CrowdRadius.</summary>
    public int CrowdLimit { get; init; } = 10;
    public int CrowdRadius { get; init; } = 8;
}

public sealed class NameListDef
{
    public required string Id { get; init; }
    public List<string> Start { get; init; } = ["Na"];
    public List<string> End { get; init; } = ["mo"];
}

public sealed class WorldDef
{
    public required string Id { get; init; }
    public string Name { get; init; } = "";
    /// <summary>For the window in which a new world is chosen.</summary>
    public string Description { get; init; } = "";
    public int Width { get; init; } = 96;
    public int Height { get; init; } = 64;
    /// <summary>How many special places a floor has from the start, and kinds that are more or less common here than elsewhere. See data/places.</summary>
    public double PlacesPerFloor { get; init; } = 2.2;
    public Dictionary<string, double> PlaceTastes { get; init; } = [];
    /// <summary>The same kind of world with another size, for worlds that are older than a change.</summary>
    internal WorldDef Resized(int width, int height)
    {
        var copy = (WorldDef)MemberwiseClone();
        typeof(WorldDef).GetProperty(nameof(Width))!.SetValue(copy, width);
        typeof(WorldDef).GetProperty(nameof(Height))!.SetValue(copy, height);
        return copy;
    }
    public int TicksPerDay { get; init; } = 600;
    public int DaysPerYear { get; init; } = 40;
    public double RockShare { get; init; } = 0.45;
    /// <summary>Landscapes for worlds without separate floors, and additional ones for all floors.</summary>
    public List<string> Biomes { get; init; } = [];
    public int LeyLines { get; init; } = 7;
    public double BaseMana { get; init; } = 0.35;
    /// <summary>How common each kind of mana is here. Empty: the usual mix. "pure" stands for mana without a kind.</summary>
    public Dictionary<string, double> ManaKinds { get; init; } = [];
    public double PureMana { get; init; } = 2;
    /// <summary>Kinds that the first ley lines of every floor always have.</summary>
    public List<string> CertainMana { get; init; } = [];
    /// <summary>Days in one kind of mana until a creature becomes attuned to it.</summary>
    public double AttuneDays { get; init; } = 14;
    public int Burrows { get; init; } = 40;
    /// <summary>How many creatures fit into one burrow.</summary>
    public int BurrowSpace { get; init; } = 3;
    /// <summary>How quickly bare ground is overgrown again (0 to 1).</summary>
    public double MossSpread { get; init; } = 0.12;
    /// <summary>Moss growth per day at full mana.</summary>
    public double MossGrowth { get; init; } = 1.5;
    /// <summary>Food value of one fully overgrown tile.</summary>
    public double MossEnergy { get; init; } = 10;
    public double CorpseDays { get; init; } = 3;
    /// <summary>Time until scavengers that are not hungry notice a corpse.</summary>
    public double SmellDays { get; init; } = 0.2;
    /// <summary>Days until things on the ground sink into the dungeon.</summary>
    public double ItemDays { get; init; } = 15;
    /// <summary>Kills after which a weapon gets a name.</summary>
    public int KillsForName { get; init; } = 50;
    /// <summary>Chance that a newborn has a random gift.</summary>
    public double GiftChance { get; init; } = 0.02;
    /// <summary>Generations that must master a skill before children are born with it.</summary>
    public int GenerationsToInherit { get; init; } = 4;
    public UndeadDef Undead { get; init; } = new();
    /// <summary>Floors from top to bottom. Empty means a single floor described by the world itself.</summary>
    public List<FloorDef> Floors { get; init; } = [];
    /// <summary>Floors the dungeon core can add later, in this order.</summary>
    public List<FloorDef> DeeperFloors { get; init; } = [];
    public int StairsPerFloor { get; init; } = 3;
    /// <summary>Share of the level bonus that stays when the level starts again after an evolution.</summary>
    public double EvolutionKeeps { get; init; } = 0.6;
    /// <summary>The level cap rises by at least this much with every evolution.</summary>
    public int LevelCapStep { get; init; } = 10;
    public int StartAdventurers { get; init; } = 10;
    /// <summary>Chance per day that two newcomers wander in while fewer than eight of their kind are left.</summary>
    public Dictionary<string, double> Wanderers { get; init; } = [];
    /// <summary>No more digging once this share of a floor is open.</summary>
    public double MaxOpenShare { get; init; } = 0.72;
    public int MaxColonies { get; init; } = 4;
    /// <summary>Leave out for a cave without a dungeon core.</summary>
    public DungeonCoreDef? Core { get; init; }
    /// <summary>Overrides start_count for single species in this world.</summary>
    public Dictionary<string, int> StartCounts { get; init; } = [];
}
