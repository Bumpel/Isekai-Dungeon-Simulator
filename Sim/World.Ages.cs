namespace IsekaiSim;

/// <summary>A few years that people will later give one name.</summary>
public sealed class Age
{
    public string Name { get; init; } = "";
    public long From { get; init; }
    public long To { get; init; }
    public int Saga { get; init; } = -1;
}

public sealed partial class World
{
    public List<Age> Ages { get; } = [];
    private const int YearsInAge = 5;

    /// <summary>Every five years somebody looks back and finds a name for them: that of the greatest story, or of what was missing.</summary>
    private void AgeDay()
    {
        long from = Ages.Count > 0 ? Ages[^1].To : 0;
        if (TickCount - from < (long)YearsInAge * Def.DaysPerYear * Def.TicksPerDay) return;
        var taken = Ages.Select(a => a.Saga).ToHashSet();
        var best = Sagas.Where(s => s.Last >= from && !taken.Contains(s.Id)).MaxBy(s => s.Entries.Where(e => e.Tick >= from).Sum(e => e.Weight));
        string name = Decrees.Exists(d => d.Tick > from) ? $"The Years of the Chair{(Ages.Exists(a => a.Name.StartsWith("The Years of the Chair")) ? $" {Roman(Ages.Count + 1)}" : "")}"
            : best != null && best.Weight >= 30 ? $"The Years of {best.Hero.Split(" the ")[0]}"
            : DemonLord != null ? "The Dark Years" : CoreLostTick >= from ? "The Years Without a Heart" : MoodCount.Count > 0 && Law.Moods > 1 ? "The Moody Years" : Town != null && Town.Fallen > 60 ? "The Years of the Gravedigger" : $"The Quiet Years{(Ages.Exists(a => a.Name == "The Quiet Years") ? $" {Roman(Ages.Count + 1)}" : "")}";
        Ages.Add(new Age { Name = name, From = from, To = TickCount, Saga = best?.Id ?? -1 });
        Record(Importance.Historic, $"Five years are over. Whoever was there calls them {name}");
    }
}
