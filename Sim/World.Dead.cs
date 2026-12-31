namespace IsekaiSim;

/// <summary>What stays of somebody with a name: enough to read a life after it has ended.</summary>
public sealed class Epitaph
{
    public required int Id { get; init; }
    public string Name { get; init; } = "";
    public string FullName { get; init; } = "";
    /// <summary>For example "goblin shaman" or "human knight of rank C".</summary>
    public string Kind { get; init; } = "";
    /// <summary>Pages of the book and the picture: the species, and the class of a person.</summary>
    public string SpeciesId { get; init; } = "";
    public string ClassId { get; init; } = "";
    public int Level { get; init; }
    public long Born { get; init; }
    public long Died { get; init; }
    public string Where { get; init; } = "";
    /// <summary>"was killed by Rosrick", "died of old age".</summary>
    public string End { get; init; } = "";
    public int KillerId { get; init; } = -1;
    public string Killer { get; init; } = "";
    public int Kills { get; init; }
    public int Children { get; init; }
    public string Parents { get; init; } = "";
    public int MotherId { get; init; } = -1;
    public int FatherId { get; init; } = -1;
    public List<(long Tick, string Text)> Life { get; init; } = [];
    /// <summary>What became of the things that mattered.</summary>
    public List<string> Things { get; init; } = [];
    /// <summary>How much there is to tell. When the book is full, the smallest stories make room.</summary>
    public double Weight { get; init; }
}

public sealed partial class World
{
    private const int MostDead = 2500;
    public Dictionary<int, Epitaph> Dead { get; } = [];

    /// <summary>Called when somebody dies, while everything about them is still there.</summary>
    private void Remember(Creature c, string end, Creature? killer)
    {
        if (!c.Notable && c.Person == null || c.Rejoined || c.Unmade) return;
        var life = c.LifeLog.Where(l => !Small(l.Text)).ToList();
        double weight = c.TotalLevel + c.Kills * 0.1 + life.Count + c.VictimsOfGuild * 4 + (c.Title != "" ? 6 : 0) + (c.IsGuardian || c.IsKeeper ? 15 : 0) + (Watched.Contains(c.Id) ? 1000 : 0) + (c.Person != null ? 5 + 6 * c.Person.Rank : 0) + 5 * c.Species.Tier;
        if (weight < 9) return;
        if (Dead.Count >= MostDead)
        {
            // Every tenth place becomes free at once, so that this is rare.
            foreach (var e in Dead.Values.OrderBy(e => e.Weight + (e.Died - TickCount) / (double)(Def.TicksPerDay * Def.DaysPerYear)).Take(MostDead / 10).ToList()) Dead.Remove(e.Id);
        }
        Dead[c.Id] = new Epitaph
        {
            Id = c.Id, Name = c.Name, FullName = c.FullName, Kind = c.Person != null ? Describe(c) : c.Kind.ToLowerInvariant(), SpeciesId = (c.Mask ?? c.Species).Id, ClassId = c.Person?.Class?.Id ?? "", Level = c.TotalLevel,
            Born = c.BirthTick, Died = TickCount, Where = HasTown && FloorOf(c.Y) == 0 ? Town!.Name : FloorText(FloorOf(c.Y)), End = end, KillerId = killer?.Id ?? -1, Killer = killer?.FullName ?? "", Kills = c.Kills, Children = c.Children,
            MotherId = c.MotherId, FatherId = c.FatherId, Parents = c.MotherId < 0 ? "" : c.FatherId >= 0 ? $"{c.MotherName} and {c.FatherName}" : c.MotherName, Life = LifeToTell(life),
            Things = c.Items.Where(i => i.Name != "" || i.Def.Rarity >= Rarity.Epic).Select(i => $"{i.FullName} lay beside the body").ToList(), Weight = weight,
        };
    }

    private static readonly string[] Everyday = [" picked up ", "The guild offers ", "Its core is now ", "Their core is now ", " bought ", "Began to evolve", " leads ", " goes alone ", " mutated: ", "Drank ", " is the first ", " in the pawnshop", "Has been to "];

    /// <summary>The days somebody would tell at a fire: the first ones, the last one, and the greatest in between. Names are short.</summary>
    public static List<(long Tick, string Text)> TellLife(Creature c, int most)
    {
        var seen = new Dictionary<string, int>();
        var all = new List<(double Weight, int Order, long Tick, string Text)>();
        for (int i = 0; i < c.LifeLog.Count; i++)
        {
            var (tick, text) = c.LifeLog[i];
            if (Small(text)) continue;
            string line = Shorten(text, c), pattern = PatternOf(line);
            int before = seen[pattern] = seen.GetValueOrDefault(pattern) + 1;
            double weight = i < 2 ? 50 : i == c.LifeLog.Count - 1 && !Everyday.Any(text.Contains) ? 40 : 2;
            foreach (string dear in Dear) if (text.Contains(dear)) weight += 5;
            if (text.Contains("evolved into") || text.Contains("changed into")) weight += 7;
            if (text.Contains("(epic skill)") || text.Contains("(legendary skill)") || text.Contains("(unique skill)")) weight += 2;
            if (text.Contains("has killed") || text.Contains("Killed ") || text.Contains("Married") || text.Contains("Lost ") || text.Contains("Will not forget") || text.Contains("Saved") || text.Contains("saved")) weight += 2.5;
            weight += Math.Min(3, line.Length / 60.0); // whoever has more to say usually has something to say
            foreach (string dull in Everyday) if (text.Contains(dull)) weight -= 4;
            all.Add((weight - 1.5 * (before - 1), i, tick, line));
        }
        return all.OrderByDescending(e => e.Weight).ThenByDescending(e => e.Order).Take(most).OrderBy(e => e.Order).Select(e => (e.Tick, e.Text)).ToList();
    }

    /// <summary>Entries that nobody would tell at a grave.</summary>
    internal static bool Small(string text) => text.StartsWith("Reached level ") || text.Contains(" reached level ") || text.StartsWith("Killed ") && text.Contains(", level ") || text.StartsWith("Repaired ") || text.StartsWith("Turned back") || text.Contains(" a chest") || text.Contains("grandchild");

    /// <summary>The first years stay, and of what happened again and again only the first two times.</summary>
    private static List<(long, string)> LifeToTell(List<(long Tick, string Text)> life)
    {
        if (life.Count <= 24) return life.Select(l => (l.Tick, l.Text)).ToList();
        var seen = new Dictionary<string, int>();
        var kept = life.Where((l, i) => i < 3 || (seen[PatternOf(l.Text)] = seen.GetValueOrDefault(PatternOf(l.Text)) + 1) <= 2).Select(l => (l.Tick, l.Text)).ToList();
        return kept.Count <= 24 ? kept : [.. kept.Take(3), .. kept.TakeLast(21)];
    }
}
