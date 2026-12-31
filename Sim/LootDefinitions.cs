namespace IsekaiSim;

// These classes mirror data/parts, data/items and data/traps.

/// <summary>A part of the body that a monster can improve with biomass.</summary>
public sealed class PartDef
{
    public required string Id { get; init; }
    public string Name { get; init; } = "";
    /// <summary>Species families that have this part.</summary>
    public List<string> Families { get; init; } = [];
    /// <summary>Species, lineages or undead patterns it is limited to. Empty means everyone in these families.</summary>
    public List<string> OnlyFor { get; init; } = [];
    /// <summary>Changes per level, like the effects of a skill.</summary>
    public Dictionary<Stat, double> Effects { get; init; } = [];
    /// <summary>Whoever does this often tends to improve this part.</summary>
    public Deed GrowsWith { get; init; }
    public int MaxLevel { get; init; } = 10;
    public List<MutationDef> Mutations { get; init; } = [];
}

/// <summary>A choice a body part offers at a certain level.</summary>
public sealed class MutationDef
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public int At { get; init; } = 5;
    public Dictionary<Stat, double> Effects { get; init; } = [];
    public double Weight { get; init; } = 1;
    /// <summary>Above 0: chosen by the brave. Below 0: chosen by the timid.</summary>
    public double Bravery { get; init; }
}

public enum ItemSlot { Weapon, Armor, Trinket }

public sealed class ItemDef
{
    public required string Id { get; init; }
    public string Name { get; init; } = "";
    public string Description { get; init; } = "";
    public ItemSlot Slot { get; init; }
    public Rarity Rarity { get; init; }
    public Dictionary<Stat, double> Effects { get; init; } = [];
    /// <summary>How desirable it is. Decides what a creature prefers.</summary>
    public double Value { get; init; } = 10;
    /// <summary>Skill needed to make it by hand. Empty: only the dungeon creates it.</summary>
    public string CraftedWith { get; init; } = "";
    /// <summary>Whether the dungeon puts it into chests.</summary>
    public bool InChests { get; init; } = true;
    /// <summary>Kind of weapon or armour, such as "sword", "bow", "cloth" or "heavy". Decides who likes it and how it looks.</summary>
    public string Kind { get; init; } = "";
    /// <summary>Above 1 it can shoot this far.</summary>
    public int Range { get; init; }
    /// <summary>Uses until it breaks.</summary>
    public double Durability { get; init; } = 250;
    /// <summary>Materials needed to make it.</summary>
    public Dictionary<string, int> Recipe { get; init; } = [];
    /// <summary>Level of the crafting skill that is needed.</summary>
    public int CraftLevel { get; init; } = 1;
    /// <summary>Whether a town smith can make it from its recipe.</summary>
    public bool SmithMakes { get; init; } = true;
    /// <summary>For things put together from a shape and a material, see World.Components.cs.</summary>
    public string Pattern { get; init; } = "";
    public string Body { get; init; } = "";
}

public enum TrapEffect { Damage, Poison, Fire, Snare }

public sealed class TrapDef
{
    public required string Id { get; init; }
    public string Name { get; init; } = "";
    public string Color { get; init; } = "#ffffff";
    public TrapEffect Effect { get; init; }
    public double Power { get; init; } = 8;
    public double Cost { get; init; } = 40;
    /// <summary>Days until it works again.</summary>
    public double RearmDays { get; init; } = 0.5;
    /// <summary>First floor on which the dungeon uses it, 1 is the top one.</summary>
    public int FromFloor { get; init; } = 1;
    public double Weight { get; init; } = 1;
}
