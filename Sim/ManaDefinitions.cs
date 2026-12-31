namespace IsekaiSim;

// These classes mirror data/mana, data/materials and data/enchantments.

/// <summary>A kind of mana. It fills the surroundings of its ley lines and changes whoever lives there.</summary>
public sealed class ManaDef
{
    public required string Id { get; init; }
    public string Name { get; init; } = "";
    public string Description { get; init; } = "";
    public string Color { get; init; } = "#ffffff";
    /// <summary>How common its ley lines are, unless the world says otherwise.</summary>
    public double Weight { get; init; } = 1;
    /// <summary>Multiplies how fast moss grows.</summary>
    public double MossGrowth { get; init; } = 1;
    /// <summary>What everyone feels who stands in it.</summary>
    public Dictionary<Stat, double> Effects { get; init; } = [];
    /// <summary>What the undead feel instead.</summary>
    public Dictionary<Stat, double> UndeadEffects { get; init; } = [];
    /// <summary>What stays with those who have become attuned to it.</summary>
    public Dictionary<Stat, double> Attuned { get; init; } = [];
    /// <summary>Share of the health lost per day by those who are not attuned.</summary>
    public double HarmPerDay { get; init; }
    public double UndeadHarmPerDay { get; init; }
    /// <summary>Multiplies the chance that a corpse rises here.</summary>
    public double Rising { get; init; } = 1;
    /// <summary>Spell that attuned creatures with enough magic discover.</summary>
    public string Skill { get; init; } = "";
    internal SkillDef? SkillDef;
    internal int Index;
    /// <summary>Position in Content.ManaKinds.</summary>
    [System.Text.Json.Serialization.JsonIgnore] public int Number => Index;
}

/// <summary>Raw material taken from bodies or rock.</summary>
public sealed class MaterialDef
{
    public required string Id { get; init; }
    public string Name { get; init; } = "";
    public string Description { get; init; } = "";
    /// <summary>Usual price in gold.</summary>
    public double Value { get; init; } = 1;
}

public sealed class EnchantmentDef
{
    public required string Id { get; init; }
    /// <summary>Added to the name of the item, such as "of Mending".</summary>
    public string Name { get; init; } = "";
    public string Description { get; init; } = "";
    public Rarity Rarity { get; init; } = Rarity.Uncommon;
    public double Weight { get; init; } = 1;
    /// <summary>Kinds of items it fits. Empty means all.</summary>
    public List<ItemSlot> Slots { get; init; } = [];
    public Dictionary<Stat, double> Effects { get; init; } = [];
    /// <summary>Share of its condition an item regains per day by itself.</summary>
    public double RepairPerDay { get; init; }
}
