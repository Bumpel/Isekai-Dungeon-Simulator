namespace IsekaiSim;

// These classes mirror parts of data/worlds and the "colony" entry of a species.

/// <summary>One floor. Whatever is left out is taken from the world.</summary>
public sealed class FloorDef
{
    public string Name { get; init; } = "";
    /// <summary>The lineage this floor is named after, and what it is called where that lineage does not live.</summary>
    public string NamedAfter { get; init; } = "";
    public string OtherName { get; init; } = "";
    /// <summary>The surface with a town. Only for the first floor.</summary>
    public bool Town { get; init; }
    public double? RockShare { get; init; }
    public double? BaseMana { get; init; }
    /// <summary>How common each kind of mana is on this floor. Left out: as in the world.</summary>
    public Dictionary<string, double>? ManaKinds { get; init; }
    public int? LeyLines { get; init; }
    public double? MossGrowth { get; init; }
    public int? Burrows { get; init; }
    public Dictionary<string, int> StartCounts { get; init; } = [];
    /// <summary>Highest level of the monsters that live here from the start.</summary>
    public int MonsterLevel { get; init; } = 1;
    /// <summary>Decorations that give the floor its character, such as "mushroom" or "crystal". Only for display.</summary>
    public List<string> Decor { get; init; } = [];
    /// <summary>Landscapes of this floor: the first covers most of it, the others may lie in it as islands. See data/biomes.</summary>
    public List<string> Biomes { get; init; } = [];
    /// <summary>How many special places it has from the start. Left out: as in the world. See data/places.</summary>
    public double? Places { get; init; }
}

/// <summary>The living heart of a dungeon and what its actions cost.</summary>
public sealed class DungeonCoreDef
{
    public double StartMana { get; init; } = 200;
    /// <summary>Mana per day and floor from the ley lines.</summary>
    public double IncomePerFloor { get; init; } = 15;
    /// <summary>Mana per day from every creature living inside.</summary>
    public double LeakPerCreature { get; init; } = 0.03;
    /// <summary>Mana per day from every adventurer inside. Living visitors are worth more than one meal.</summary>
    public double LeakPerVisitor { get; init; } = 1.2;
    /// <summary>Share of a dead body's food value that returns as mana.</summary>
    public double DeathShare { get; init; } = 0.06;
    public double RestoreCost { get; init; } = 500;
    public double GuardianCost { get; init; } = 400;
    /// <summary>Multiplied by the number of floors that already exist.</summary>
    public double FloorCost { get; init; } = 900;
    /// <summary>And by this once more for every floor below the first five. More than 1: every floor takes longer than the one before.</summary>
    public double FloorGrowth { get; init; } = 1.1;
    /// <summary>Share of the daily mana that is kept for the next floor.</summary>
    public double GrowthShare { get; init; } = 0.4;
    public double SpecialCost { get; init; } = 120;
    /// <summary>Chance per day to create a monster that already has a special skill.</summary>
    public double SpecialChance { get; init; } = 0.12;
    /// <summary>Share of the daily mana for chests and traps.</summary>
    public double FurnishShare { get; init; } = 0.2;
    public double ChestCost { get; init; } = 60;
    public int ChestsPerFloor { get; init; } = 3;
    public int TrapsPerFloor { get; init; } = 6;
    /// <summary>Forms it may choose as guardian. It only uses lineages that have lived in the dungeon.</summary>
    public List<string> Guardians { get; init; } = [];
}

/// <summary>Belongs to a queen: what her colony is made of.</summary>
public sealed class ColonyDef
{
    public string Worker { get; init; } = "";
    public string Soldier { get; init; } = "";
    public int StartWorkers { get; init; } = 8;
    public int StartSoldiers { get; init; } = 2;
    public double StartFood { get; init; } = 80;
    public double EggDays { get; init; } = 0.35;
    public double EggCost { get; init; } = 9;
    public int MaxSize { get; init; } = 70;
    /// <summary>From this size on, the queen sometimes raises a princess who founds a new colony.</summary>
    public int PrincessAt { get; init; } = 40;
    public double PrincessChance { get; init; } = 0.03;
}
