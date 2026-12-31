namespace IsekaiSim;

/// <summary>One being, seen for a moment.</summary>
public sealed record Seen(int Id, string Name, string Kind, int Tier, int Level, bool Person, bool Notable, long Born, double Worth);

/// <summary>What a world looks like at one moment: enough to lay two of them side by side, small enough to keep.</summary>
public sealed class Glance
{
    public long Tick { get; init; }
    public Dictionary<int, Seen> Living { get; } = [];
    /// <summary>The dead with a page of their own: when, and what the page says.</summary>
    public Dictionary<int, (string Name, string Kind, long Died, string End)> Dead { get; } = [];
    public Dictionary<string, int> Kinds { get; } = [];
    public string Town { get; init; } = "";
    public string TownLevel { get; init; } = "";
    public int People { get; init; }
    public int Fallen { get; init; }
    public int Floors { get; init; }
    public bool Core { get; init; }
    public string Crown { get; init; } = "";
    public string Lord { get; init; } = "";
    public List<(string Title, int Hero, long Since, double Weight)> Stories { get; } = [];
    public Func<long, string> Date { get; init; } = _ => "";

    public static Glance Of(World w)
    {
        var g = new Glance
        {
            Tick = w.TickCount, Town = w.Town?.Name ?? "", TownLevel = w.Town?.LevelName ?? "", People = w.Town?.Folk.Count ?? 0, Fallen = w.Town?.Fallen ?? 0, Floors = w.Floors.Count - (w.HasTown ? 1 : 0),
            Core = w.Core != null, Crown = w.CrownHolder?.Name ?? "", Lord = w.DemonLord is { Alive: true } lord ? lord.Name : "", Date = w.DateText,
        };
        foreach (var c in w.Creatures.Concat(w.Town?.Folk ?? []))
        {
            if (!c.Alive || g.Living.ContainsKey(c.Id)) continue;
            string kind = c.Person?.Class is { } k && c.Person.Job == "" ? $"{(c.Mask ?? c.Species).Name.ToLowerInvariant()} {k.Name.ToLowerInvariant()}" : c.Person is { Job: not "" } p ? p.Job.Replace('_', ' ') : c.Kind.ToLowerInvariant();
            g.Living[c.Id] = new Seen(c.Id, c.Name, kind, c.Rung, c.TotalLevel, c.Person != null, c.Notable || c.Person != null, c.BirthTick,
                c.TotalLevel + c.Rung * 8 + (c.Title != "" ? 12 : 0) + (c.IsKeeper || c.IsGuardian ? 15 : 0) + (w.Watched.Contains(c.Id) ? 80 : 0) + (w.SagaOf(c.Id) != null ? 25 : 0));
            if (c.Person == null) g.Kinds[c.Species.Lineage] = g.Kinds.GetValueOrDefault(c.Species.Lineage) + 1;
        }
        foreach (var (id, e) in w.Dead) g.Dead[id] = (e.Name, e.Kind, e.Died, e.End);
        foreach (var s in w.Sagas) g.Stories.Add((s.Title, s.HeroId, s.Since, s.Weight));
        return g;
    }

    private static string A(string word) => ("aeiou".Contains(char.ToLowerInvariant(word[0])) ? "an " : "a ") + word;

    /// <summary>The differences that are worth a sentence, the largest first. "Here" is the world of the reader, "there" the one that was left alone since a moment.</summary>
    public static List<string> Compare(Glance here, Glance there, long since)
    {
        var said = new List<(double Weight, string Text)>();
        string Day(long tick) => here.Date(tick) is var d && d.Split(", ") is [var year, var day] ? $"{day.ToLowerInvariant()} of {year.ToLowerInvariant()}" : d;

        // Those who already lived when the two worlds parted. Whoever was born later is somebody else over there, even with the same number.
        foreach (var s in here.Living.Values.Where(s => s.Born < since && s.Notable))
        {
            if (there.Living.TryGetValue(s.Id, out var other) && other.Born == s.Born && other.Person == s.Person) // numbers are given again after the parting
            {
                if (other.Kind == s.Kind && Math.Abs(other.Level - s.Level) < 15) continue;
                if (other.Kind != s.Kind) said.Add((s.Worth * 0.7 + 10 * Math.Abs(other.Tier - s.Tier), other.Tier < s.Tier ? $"{s.Name} would still be {A(other.Kind)}, and not {A(s.Kind)}" : $"{s.Name} would be {A(other.Kind)} by now, and not {A(s.Kind)}"));
                else if (s.Level > other.Level + 14) said.Add((s.Worth * 0.4, $"{s.Name} would have learned much less, and would sleep better perhaps"));
            }
            else if (there.Dead.TryGetValue(s.Id, out var end) && end.Died > since && end.Name == s.Name)
            {
                string how = end.End.TrimEnd('.');
                how = how.Contains("killed by ") ? $", killed by {how[(how.IndexOf("killed by ", StringComparison.Ordinal) + 10)..].Split(" at level")[0]}" : how.Contains("died of ") ? $", of {how[(how.IndexOf("died of ", StringComparison.Ordinal) + 8)..]}" : "";
                said.Add((s.Worth + 14, $"{s.Name}, {A(s.Kind)}, would be dead since {Day(end.Died)}{(how.Length < 60 ? how : "")}"));
            }
            else if (!s.Person && s.Name != "" && !there.Living.ContainsKey(s.Id)) said.Add((s.Worth * 0.5, $"{s.Name} would not be here any more, and nobody could say since when"));
        }
        foreach (var o in there.Living.Values.Where(o => o.Born < since && o.Notable && !(here.Living.TryGetValue(o.Id, out var same) && same.Born == o.Born)))
        {
            if (!here.Dead.TryGetValue(o.Id, out var end) || end.Died < since || end.Name != o.Name) continue; // whoever was struck at the very moment of the parting counts, too
            said.Add((o.Worth + 14, end.Kind != "" && end.Kind != o.Kind && !end.Kind.Contains(" of rank ") ? $"{o.Name}, who died here on {Day(end.Died)}, would be alive, and {A(o.Kind)}" : $"{o.Name}, who died here on {Day(end.Died)}, would be alive"));
        }
        // Whole kinds.
        foreach (string kind in here.Kinds.Keys.Union(there.Kinds.Keys).Order(StringComparer.Ordinal))
        {
            int a = here.Kinds.GetValueOrDefault(kind), b = there.Kinds.GetValueOrDefault(kind);
            string many = TextTools.Plural(kind.Replace('_', ' '));
            if (a >= 5 && b == 0) said.Add((38 + a * 0.05, $"There would be no {many} any more"));
            else if (b >= 5 && a == 0) said.Add((38 + b * 0.05, $"There would still be {many}, {b} of them"));
            else if (a >= 12 && b * 3 < a) said.Add((16 + a * 0.02, $"There would be {b} {many}, and not {a}"));
            else if (b >= 12 && a * 3 < b) said.Add((16 + b * 0.02, $"There would be {b} {many}, and not {a}"));
        }
        // The large things.
        if (here.Core != there.Core) said.Add((60, here.Core ? "The dungeon would have no heart now" : "The heart of the dungeon would still be beating"));
        if (here.Floors != there.Floors) said.Add((14 + 6 * Math.Abs(here.Floors - there.Floors), $"The dungeon would have {there.Floors} floors, and not {here.Floors}"));
        if (here.TownLevel != there.TownLevel && here.Town != "") said.Add((34, there.TownLevel == "" ? $"{here.Town} would not exist any more" : $"{here.Town} would be {A(there.TownLevel.ToLowerInvariant())}, and not {A(here.TownLevel.ToLowerInvariant())}"));
        else if (here.Town != "" && Math.Abs(here.People - there.People) > Math.Max(6, here.People / 5)) said.Add((20, $"{there.People} people would live in {here.Town}, and not {here.People}"));
        if (Math.Abs(here.Fallen - there.Fallen) >= 5) said.Add((22, $"{(there.Fallen > here.Fallen ? $"{there.Fallen - here.Fallen} more" : $"{here.Fallen - there.Fallen} fewer")} members of the guild would have fallen"));
        if (here.Crown != there.Crown) said.Add((26, there.Crown == "" ? $"Nobody would wear the Heavy Crown, which {here.Crown} is wearing" : $"{there.Crown} would wear the Heavy Crown"));
        if (here.Lord != there.Lord) said.Add((50, there.Lord == "" ? $"The world would never have heard of the Demon Lord {here.Lord}" : $"A Demon Lord would be sitting below, by the name of {there.Lord}"));
        // Stories.
        var known = here.Stories.Select(s => s.Title).ToHashSet();
        foreach (var s in there.Stories.Where(s => s.Since > since && !known.Contains(s.Title)).OrderByDescending(s => s.Weight).Take(2)) said.Add((18 + s.Weight * 0.15, $"In the chronicle there would be a story called \"{s.Title}\", which nobody here will ever read"));
        var theirs = there.Stories.Select(s => s.Hero).ToHashSet();
        foreach (var s in here.Stories.Where(s => s.Since > since && !theirs.Contains(s.Hero)).OrderByDescending(s => s.Weight).Take(1)) said.Add((18 + s.Weight * 0.15, $"The story \"{s.Title}\" would never have been told"));
        return said.OrderByDescending(s => s.Weight).ThenBy(s => s.Text, StringComparer.Ordinal).Take(14).Select(s => s.Text).ToList();
    }
}
