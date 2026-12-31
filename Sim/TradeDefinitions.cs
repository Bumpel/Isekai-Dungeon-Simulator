namespace IsekaiSim;

public sealed class TradeRank
{
    public string Name { get; init; } = "";
    /// <summary>What the same rank is called among monsters.</summary>
    public string WildName { get; init; } = "";
    public string Description { get; init; } = "";
    public int Level { get; init; } = 1;
    public Dictionary<Stat, double> Effects { get; init; } = [];
}

/// <summary>A second calling beside the class: smith, alchemist, rune maker, cook. Mirrors data/trades.</summary>
public sealed class TradeDef
{
    public required string Id { get; init; }
    public string Name { get; init; } = "";
    public string Color { get; init; } = "#d8cfc0";
    public string Description { get; init; } = "";
    /// <summary>Which job in town lives from it.</summary>
    public string Job { get; init; } = "";
    /// <summary>The skill that leads monsters to it, if there is one.</summary>
    public string Skill { get; init; } = "";
    public List<string> LikesRoles { get; init; } = [];
    public List<string> LikesClasses { get; init; } = [];
    public List<TradeRank> Ranks { get; init; } = [];
}

/// <summary>When somebody reaches into the bag for it.</summary>
public enum ProvisionUse { Hurt, Poisoned, Drained, Hungry, Fight, Deep, Lost, Blunt }

/// <summary>Something that is used once: a potion, a meal, a word on paper, a whetstone. Mirrors data/provisions.</summary>
public sealed class ProvisionDef
{
    public required string Id { get; init; }
    public string Name { get; init; } = "";
    public string Description { get; init; } = "";
    public string Color { get; init; } = "#ffffff";
    /// <summary>"potion", "meal", "rune" or "tool". Decides the picture and the words.</summary>
    public string Kind { get; init; } = "potion";
    public string Trade { get; init; } = "";
    public int Level { get; init; } = 1;
    public ProvisionUse Use { get; init; }
    public double Value { get; init; } = 5;
    public Dictionary<string, int> Recipe { get; init; } = [];
    /// <summary>Shares of the whole: health, magic power, food, a shield as strong as so much health, and the condition of the weapon.</summary>
    public double Heal { get; init; }
    public double Mana { get; init; }
    public double Food { get; init; }
    public double Ward { get; init; }
    public double Mends { get; init; }
    public bool Cures { get; init; }
    public bool BringsHome { get; init; }
    /// <summary>What it changes, and for how many days.</summary>
    public Dictionary<Stat, double> Effects { get; init; } = [];
    public double Days { get; init; }
}

/// <summary>How far somebody has come in a trade.</summary>
public sealed class Trade
{
    public required TradeDef Def { get; init; }
    public double Xp { get; internal set; }
    public int Level => Math.Min(20, 1 + (int)Math.Sqrt(Xp / 10));
    /// <summary>0 for the first rank, 4 for the last.</summary>
    public int Rank { get { int r = 0; for (int i = 0; i < Def.Ranks.Count; i++) if (Def.Ranks[i].Level <= Level) r = i; return r; } }
    internal int RankSeen;
    public int Made { get; internal set; }
    public int Masterpieces { get; internal set; }
    /// <summary>How many were still alive afterwards because of something it had made.</summary>
    public int Saved { get; internal set; }
    public string Teacher { get; internal set; } = "";
    public int TeacherId { get; internal set; }
    public long Since { get; init; }
}

public sealed class Provision
{
    public required ProvisionDef Def { get; init; }
    public double Quality { get; init; } = 1;
    public string Maker { get; init; } = "";
    public int MakerId { get; init; }
}

/// <summary>Something that was taken and still works.</summary>
public sealed class Tonic
{
    public required ProvisionDef Def { get; init; }
    public double Quality { get; init; } = 1;
    public long Until { get; internal set; }
}
