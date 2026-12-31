namespace IsekaiSim;

// These classes mirror data/skills, data/evolutions and data/bloodlines.

public enum Rarity { Common, Uncommon, Rare, Epic, Legendary, Unique }

/// <summary>What a passive skill can change. All values are per skill level.</summary>
public enum Stat
{
    // Shares: 0.05 means +5 percent.
    Strength, Endurance, Agility, Magic, Mind, Spirit, Speed, MaxHp, MaxMana, Regeneration, Hunger, Damage, Xp, CorpseFood, ManaFood,
    // Flat values.
    Sight, Armor, Dodge, Stealth, PoisonResistance, FireResistance,
    /// <summary>Poison given to whoever bites this creature.</summary>
    Acid,
    /// <summary>Poison given with every own hit.</summary>
    Venom,
    /// <summary>Share of damage from undead that does nothing.</summary>
    UndeadWard,
    /// <summary>Makes hunters hesitate.</summary>
    Fear,
    /// <summary>Extra damage for kin nearby.</summary>
    Leadership,
    /// <summary>Chance to take over a skill from an eaten corpse.</summary>
    Absorb,
    /// <summary>Digging work per tick. Lets a creature remove rock without a tool.</summary>
    Dig,
    /// <summary>Share of traps that are noticed in time.</summary>
    TrapSense,
    /// <summary>Added to the quality of what it makes, and the chance that the piece comes out enchanted.</summary>
    Craft,
    /// <summary>Share on top of the damage of its spells and of its healing.</summary>
    SpellPower,
}

/// <summary>Things a creature does or suffers. They are counted, and decide which skills and forms it can reach.</summary>
public enum Deed
{
    Kills, StrongKills, Hits, Hurt, NearDeath, Dodged, Fled, Escaped, Hidden, Poisoned, Burned, Starved,
    CorpsesEaten, MossEaten, ManaDrunk, ManaDays, DeathsWitnessed, Children, Levels, SkillsUsed, SkillsAbsorbed, Followers, Raised, Healed, TilesDug, FoodCarried, CoresAbsorbed,
    TrapsSprung, ChestsOpened, ItemsCrafted,
    /// <summary>Other parts of its concept that a spirit has taken in.</summary>
    Reunited,
    // For skills that change the rules, see SkillRules.cs.
    WeaponsBroken, LastToLeave, HelpersLost, Evolutions, DaysTogether, GrandchildrenEvolved, SoleSurvivor, NamesEaten, DaysAtHome, SpellsSurvived, RivalEscaped, DaysCleverer,
}

public enum ActiveKind { Bolt, Heal, RaiseDead, Summon, Tame, Ward, Blast }
public enum Element { None, Fire, Poison, Water, Earth, Wind, Light, Dark }

public sealed class SkillDef
{
    public required string Id { get; init; }
    public string Name { get; init; } = "";
    public string Description { get; init; } = "";
    public Rarity Rarity { get; init; }
    /// <summary>For the undead: species or lineages it must have belonged to in life. Empty means anyone.</summary>
    public List<string> Origin { get; init; } = [];
    /// <summary>Every skill that has turned into this one, over all steps. Filled by the loader.</summary>
    internal HashSet<string> Outgrown { get; } = [];
    /// <summary>Passive changes per level.</summary>
    public Dictionary<Stat, double> Effects { get; init; } = [];
    public ActiveDef? Active { get; init; }
    /// <summary>How it can be learned. Without this it only comes from birth, blood, evolution or merging.</summary>
    public LearnDef? Learn { get; init; }
    /// <summary>Deeds that raise the level. Default: the learning deed, or gaining levels.</summary>
    public Deed? TrainedBy { get; init; }
    /// <summary>Deeds needed from level 1 to 2. Each further level needs more.</summary>
    public double TrainAmount { get; init; }
    /// <summary>Species or lineages that can have it. Empty means everyone.</summary>
    public List<string> OnlyFor { get; init; } = [];
    /// <summary>Skills and levels that combine into this one and are replaced by it.</summary>
    public Dictionary<string, int> MergedFrom { get; init; } = [];
    /// <summary>Becomes this skill at level 10.</summary>
    public string AdvancesTo { get; init; } = "";
    /// <summary>Can appear as a random gift at birth.</summary>
    public bool Gift { get; init; }
    /// <summary>Goes to the first who ever does this in a world, and to nobody else. See FirstEver in World.Legends.cs.</summary>
    public string FirstTo { get; init; } = "";
    /// <summary>What it does besides changing numbers, see SkillRules.cs.</summary>
    public SkillRule Rule { get; init; }
    internal ulong RuleBit => Rule == SkillRule.None ? 0 : 1UL << (int)Rule;

    internal SkillDef? Next;
    internal bool[] Allowed = [];
    internal Deed Training => TrainedBy ?? (Active != null ? Deed.SkillsUsed : Learn?.Deed ?? Deed.Levels);
    internal double TrainingStep => TrainAmount > 0 ? TrainAmount : TrainedBy == null && Active == null && Learn != null ? Learn.Amount : Training == Deed.Levels ? 1 : 10;
}

public sealed class ActiveDef
{
    public ActiveKind Kind { get; init; }
    public double Mana { get; init; } = 5;
    public int Range { get; init; } = 5;
    public int CooldownTicks { get; init; } = 30;
    public double Power { get; init; } = 5;
    public Element Element { get; init; }
    /// <summary>For "blast": how far around the target others are hit.</summary>
    public int Radius { get; init; } = 1;
    /// <summary>For "summon": species from the weakest to the strongest. The level of the skill decides which one comes.</summary>
    public List<string> Summons { get; init; } = [];
    /// <summary>How many days a summoned being stays.</summary>
    public double Days { get; init; } = 1;
    /// <summary>For "tame": species, lineages or families that can be tamed.</summary>
    public List<string> Tames { get; init; } = [];
}

public sealed class LearnDef
{
    public Deed Deed { get; init; }
    public double Amount { get; init; } = 10;
    /// <summary>Other deeds that are needed as well.</summary>
    public Dictionary<Deed, double> Also { get; init; } = [];
    public double MinMind { get; init; }
    /// <summary>Kind of weapon that must be in the hand at that moment.</summary>
    public string Wields { get; init; } = "";
    /// <summary>Skills and levels that must be known first.</summary>
    public Dictionary<string, int> Requires { get; init; } = [];
}

public sealed class EvolutionDef
{
    public required string Id { get; init; }
    /// <summary>A species, or an undead pattern such as "zombie" for all its versions. Several can be listed under "from_any".</summary>
    public string From { get; init; } = "";
    public List<string> FromAny { get; init; } = [];
    /// <summary>For undead: species or lineages it must have belonged to in life. Empty means anyone.</summary>
    public List<string> Origin { get; init; } = [];
    public string To { get; init; } = "";
    /// <summary>0 means the level cap of the old form.</summary>
    public int Level { get; init; }
    public Dictionary<Deed, double> Deeds { get; init; } = [];
    public Dictionary<string, int> Skills { get; init; } = [];
    public double MinStrength { get; init; }
    public double MinMagic { get; init; }
    public double MinMind { get; init; }
    /// <summary>Rank of the monster core that is needed, 1 to 6.</summary>
    public int MinCore { get; init; }
    /// <summary>What it must have been paid at the stairs: gold, food, blood or stories.</summary>
    public Dictionary<string, double> Tolls { get; init; } = [];
    /// <summary>Body parts and the level they need.</summary>
    public Dictionary<string, int> Parts { get; init; } = [];
    /// <summary>Mutation it must have. Empty means none.</summary>
    public string Mutation { get; init; } = "";
    /// <summary>Kind of mana it must be attuned to, or "any".</summary>
    public string Attuned { get; init; } = "";
    /// <summary>Landscape in which it must have lived for "biome_days".</summary>
    public string Biome { get; init; } = "";
    public double BiomeDays { get; init; } = 14;
    internal int BiomeNumber = -1;
    /// <summary>A change to another form of the same tier, or a lower one. The level stays as it is.</summary>
    [System.Text.Json.Serialization.JsonIgnore] public bool Sideways { get; internal set; }
    public double Weight { get; init; } = 1;
    /// <summary>Above 0: chosen by the brave. Below 0: chosen by the timid.</summary>
    public double Bravery { get; init; }
    public double Days { get; init; } = 1;
    /// <summary>Skills that come with the new form.</summary>
    public List<string> Grants { get; init; } = [];

    internal List<SpeciesDef> Sources = [];
    [System.Text.Json.Serialization.JsonIgnore] public SpeciesDef? Target { get; internal set; }
}

public sealed class BloodlineDef
{
    public required string Id { get; init; }
    public string Name { get; init; } = "";
    public string Description { get; init; } = "";
    /// <summary>Species or lineages it can appear in.</summary>
    public List<string> OnlyFor { get; init; } = [];
    public int StartCarriers { get; init; }
    public List<BloodStageDef> Stages { get; init; } = [];
}

public sealed class BloodStageDef
{
    public string Skill { get; init; } = "";
    /// <summary>What awakens this stage. Thin blood needs more of it.</summary>
    public Deed Deed { get; init; }
    public double Amount { get; init; } = 1;
    public double MinBlood { get; init; } = 0.25;
    internal SkillDef? Def;
}

public sealed class UndeadDef
{
    /// <summary>Chance per corpse and day that it rises by itself where mana is dense.</summary>
    public double NaturalChance { get; init; } = 0.012;
    public double NaturalMinMana { get; init; } = 1.0;
    /// <summary>Chance per corpse and day that the dungeon raises it on purpose. 0 for a normal dungeon.</summary>
    public double DungeonWill { get; init; }
    /// <summary>How many undead the dungeon can keep going at once. It raises no more than this.</summary>
    public int DungeonLimit { get; init; } = 15;
    /// <summary>With this many undead no more rise, for whatever reason. 0 means no limit.</summary>
    public int MostUndead { get; init; }
    /// <summary>Smallest size of undead raised by the dungeon, which lends them its mana.</summary>
    public double DungeonStrength { get; init; } = 0.8;
    /// <summary>Form of a mostly intact body.</summary>
    public string Fresh { get; init; } = "zombie";
    /// <summary>Form of a body that has mostly been eaten.</summary>
    public string Bones { get; init; } = "skeleton";
}
