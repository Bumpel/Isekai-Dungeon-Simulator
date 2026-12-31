namespace IsekaiSim;

/// <summary>One thing that is different in a world, from its first day to its last. See data/laws. 1 always means: as usual.</summary>
public sealed class LawDef
{
    public required string Id { get; init; }
    public string Name { get; init; } = "";
    public string Text { get; init; } = "";
    public double Weight { get; init; } = 1;
    /// <summary>Changes for everybody.</summary>
    public Dictionary<Stat, double> Effects { get; init; } = [];
    public double Lifespan { get; init; } = 1;
    /// <summary>Time between two births.</summary>
    public double Breeding { get; init; } = 1;
    /// <summary>How often the dead get up by themselves.</summary>
    public double Undead { get; init; } = 1;
    /// <summary>How deep hate goes.</summary>
    public double Grudges { get; init; } = 1;
    /// <summary>How often beings from elsewhere come through.</summary>
    public double Guests { get; init; } = 1;
    public double Chests { get; init; } = 1;
    public double Moss { get; init; } = 1;
    /// <summary>How often moods come over the floors.</summary>
    public double Moods { get; init; } = 1;
    /// <summary>How many souls from other worlds arrive.</summary>
    public double Souls { get; init; } = 1;
    /// <summary>How easily a second heart begins to beat.</summary>
    public double Hearts { get; init; } = 1;
}

public sealed partial class World
{
    private static readonly LawDef Usual = new() { Id = "none" };
    private string _law = "";
    [NotSaved] private LawDef? _lawDef;
    /// <summary>The law of this world. One without changes if it has none.</summary>
    public LawDef Law => _lawDef ??= WithDecrees(Content.Laws.Find(l => l.Id == _law) ?? Usual);

    /// <summary>Chosen by the number of the world, with dice of its own.</summary>
    private void ChooseLaw()
    {
        if (Rules.Law == "none" || Content.Laws.Count == 0) return;
        if (Rules.Law is { Length: > 0 } wish) { _law = wish; return; }
        var dice = new Rng(Seed * 31 + 77);
        double total = 0;
        foreach (var l in Content.Laws) { total += l.Weight; if (dice.Chance(l.Weight / total)) _law = l.Id; }
    }

    /// <summary>Three sentences about what makes this world this world.</summary>
    public string Character()
    {
        var kinds = Settled.Where(l => Content.Lineages.Exists(x => x.Id == l) && !Content.Lineages.First(x => x.Id == l).Members[0].Untouchable).Select(l => TextTools.Plural(l.Replace('_', ' '))).Order(StringComparer.Ordinal).ToList();
        string who = kinds.Count == 0 ? "Everything lives here that can live in a dungeon." : $"A world of {string.Join(", ", kinds.Take(kinds.Count - 1))} and {kinds[^1]}.";
        string never = Settled.Count > 0 && new[] { "rat", "goblin", "slime", "rabbit" }.FirstOrDefault(l => !Settled.Contains(l)) is { } missing ? $" Nobody here has ever seen a {missing}." : "";
        string core = Core != null ? $" The dungeon is {TemperText(Core.Temper).Split(':')[0]}." : "";
        return $"{who}{never}{core}{(Law.Name != "" ? $" {Law.Name}: {Law.Text}" : "")}{DecreesInShort()}";
    }
}
