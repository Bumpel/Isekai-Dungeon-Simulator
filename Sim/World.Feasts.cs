namespace IsekaiSim;

/// <summary>
/// A day of the year that is not like the others. It belongs to the building that holds it, see "feasts" in data/buildings: without a
/// temple there is no Night of Lamps. In the texts {town}, {year}, {people}, {fallen}, {lamps}, {guest}, {dish}, {inn} and others are filled in, see FeastWords.
/// </summary>
public sealed class FeastDef
{
    public string Name { get; init; } = "";
    public string Description { get; init; } = "";
    /// <summary>For sentences: "on Counting Day", "in the Night of Lamps". Without it: "at the" and the name.</summary>
    public string When { get; init; } = "";
    /// <summary>Day of the year, beginning with 1.</summary>
    public int Day { get; init; } = 1;
    /// <summary>From which hour until which hour people come together, and where. Places are those of data/jobs.</summary>
    public int From { get; init; } = 17;
    public int Until { get; init; } = 22;
    public string Place { get; init; } = "square";
    /// <summary>What the crowd is doing, for example "has a second breakfast".</summary>
    public string Reason { get; init; } = "";
    /// <summary>No party leaves on this day, from the morning until the end.</summary>
    public bool Rests { get; init; }
    /// <summary>Everybody who comes carries a light. Only looks.</summary>
    public bool Lamps { get; init; }
    /// <summary>Food for all: members of the guild who are in town get back their strength.</summary>
    public bool Feeds { get; init; }
    /// <summary>0 to 1: how far strange prices return to what is usual.</summary>
    public double SettlesPrices { get; init; }
    /// <summary>For the chronicle, one for each year. The first one is told in the first year.</summary>
    public List<string> Begins { get; init; } = [];
    /// <summary>
    /// What is told instead if the world is like that: a condition and a text. Conditions: none_fallen, many_fallen, came_up, impostor,
    /// monster_member, party_below, dish, hungry, ruins, wave, dead_walk, goblin_guest, stampede.
    /// </summary>
    public Dictionary<string, string> Twists { get; init; } = [];
    /// <summary>For the life logs of those who were there.</summary>
    public List<string> Lives { get; init; } = [];
    /// <summary>For the paper: before it, and after it.</summary>
    public List<string> Soon { get; init; } = [];
    public List<string> After { get; init; } = [];
}

/// <summary>The feast of today.</summary>
public sealed class Feast
{
    public required string Id { get; init; }
    public string Name { get; init; } = "";
    /// <summary>The day in the life of the world, and when the crowd is there.</summary>
    public long Day { get; init; }
    public long From { get; init; }
    public long Until { get; init; }
    public bool Rests { get; init; }
    public bool Lamps { get; init; }
    public bool Begun { get; internal set; }
    /// <summary>Who came up the stairs while the others were standing there.</summary>
    internal string CameUp = "";
    internal string Twist = "";
}

/// <summary>Four days a year on which the town does something together. More can be added in data/buildings.</summary>
public sealed partial class World
{
    /// <summary>The feast of today, or null on ordinary days.</summary>
    public Feast? Feast { get; private set; }
    /// <summary>How often each has been held.</summary>
    public Dictionary<string, int> FeastsHeld { get; } = [];
    /// <summary>The last feast with the text that was told about it. For the paper.</summary>
    private string _lastFeast = "", _lastFeastText = "";
    private long _lastFeastTick = -1;
    private int _fallenAtFeast;
    /// <summary>In which year a twist was told last.</summary>
    private readonly Dictionary<string, int> _twists = [];

    private int DayOfYear => (int)(TickCount / Def.TicksPerDay % Def.DaysPerYear) + 1;
    private int YearNow => (int)(TickCount / Def.TicksPerDay / Def.DaysPerYear) + 1;

    /// <summary>All feasts of the year for which there is a building, in their order.</summary>
    public IEnumerable<(string Id, FeastDef Def)> FeastsOfYear => Town is not { } t ? [] : Content.Buildings.Where(d => d.Feasts.Count > 0 && t.Buildings.Exists(b => b.Kind == d.Id && b.State != BuildingState.Site)).SelectMany(d => d.Feasts.Select(f => (f.Key, f.Value))).Concat(CreedFeasts()).Where(f => f.Value.Day >= 1 && f.Value.Day <= Def.DaysPerYear).OrderBy(f => f.Value.Day).ThenBy(f => f.Key, StringComparer.Ordinal);

    /// <summary>The next one, and in how many days.</summary>
    public (FeastDef Def, int Days)? NextFeast
    {
        get
        {
            (FeastDef, int)? next = null;
            foreach (var (_, f) in FeastsOfYear) { int days = (f.Day - DayOfYear + Def.DaysPerYear) % Def.DaysPerYear; if (next == null || days < next.Value.Item2) next = (f, days); }
            return next;
        }
    }

    private FeastDef? FeastDefOf(string id) { foreach (var b in Content.Buildings) if (b.Feasts.TryGetValue(id, out var f)) return f; foreach (var (own, f) in CreedFeasts()) if (own == id) return f; return null; }

    /// <summary>True while a crowd with lights stands there. For the display.</summary>
    public bool CarriesLamp(Creature c) => Feast is { Begun: true, Lamps: true } f && TickCount >= f.From && TickCount < f.Until && c.Person != null && c.Person.Place == Town?.Gathering?.Place;

    // ---- Every hour ----

    private void FeastHour(Town t)
    {
        long day = TickCount / Def.TicksPerDay;
        if (Feast is { } last && (last.Day != day || TickCount >= last.Until)) { EndFeast(t, last); Feast = null; }
        if (Feast == null)
        {
            if (ClockHour != MorningHour || day == 0) return;
            foreach (var (id, f) in FeastsOfYear)
            {
                if (f.Day != DayOfYear) continue;
                long At(int hour) => day * Def.TicksPerDay + (Math.Clamp(hour, MorningHour, MorningHour + 23) - MorningHour) * (long)Def.TicksPerDay / 24;
                Feast = new Feast { Id = id, Name = f.Name, Day = day, From = At(f.From), Until = At(Math.Max(f.From + 1, f.Until)), Rests = f.Rests, Lamps = f.Lamps };
                break;
            }
            if (Feast == null) return;
        }
        if (Feast.Rests && !StampedeNow) StayInTown(t, Feast);
        if (Feast.Begun || FeastDefOf(Feast.Id) is not { } def) return;
        if (TickCount >= Feast.From) BeginFeast(t, Feast, def);
        // It is a long way across the town, so people set out before it begins.
        else if (TickCount >= Feast.From - 3L * Def.TicksPerDay / 24 && !StampedeNow && (t.Gathering == null || t.Gathering.Until <= TickCount)) Gather(t, Feast, def);
    }

    private void Gather(Town t, Feast feast, FeastDef f)
    {
        t.Gathering = new Gathering { Place = f.Place, Reason = f.Reason != "" ? f.Reason : $"celebrates the {f.Name}", From = TickCount, Until = feast.Until };
        // Those who have settled down somewhere come along too, instead of finishing what they were doing.
        foreach (var c in t.Folk) if (c.Person!.StayUntil > TickCount + 20) c.Person.StayUntil = TickCount + c.Id % 20;
    }

    /// <summary>Whoever is up stays up, and spends the day with the others. Parties that have not reached the stairs unpack again.</summary>
    private void StayInTown(Town t, Feast f)
    {
        foreach (var party in t.Parties.Where(p => p.State == PartyState.Travelling && p.Members.TrueForAll(InTown)).ToList())
        {
            foreach (var m in party.Members) { m.Person!.Party = null; if (m.Goal == Goal.Travel) SetGoal(m, Goal.Rest); }
            party.Members.Clear();
            EndParty(party);
        }
        foreach (var c in Creatures)
            if (c.Alive && c.Person is { Job: "", Party: null } p && InTown(c) && p.BusyUntil < f.Until && c.Hp >= c.MaxHp * 0.4) // the wounded see to their wounds first
            {
                (p.BusyUntil, p.Spot, p.StayUntil, p.Place) = (f.Until, -1, 0, "");
                SetGoal(c, Goal.Rest);
            }
    }

    /// <summary>Members of the guild on a day of rest. They walk about like everybody else.</summary>
    private void RestingGuild(Town t)
    {
        if (Feast is not { Rests: true } f || StampedeNow) return;
        foreach (var c in Creatures)
        {
            if (!c.Alive || c.Person is not { Job: "", Party: null } p || p.BusyUntil != f.Until || !InTown(c)) continue;
            long at = TickCount + c.Id;
            if (at % 20 == 0 && (p.Spot < 0 || Rock[p.Spot] || p.StayUntil >= 0 && TickCount >= p.StayUntil))
            {
                p.Place = f.Begun && t.Gathering is { } g && TickCount < g.Until && c.Id % 5 != 0 ? g.Place : ((c.Id + (int)Hour / 3) % 5) switch { 0 => "inn", 1 => "square", 2 => "stroll", 3 => "water", _ => "yard" };
                (p.Anchor, p.Spot) = SpotFor(t, c, p.Place);
                p.StayUntil = Travelling;
            }
            if (at % 3 == 0) FolkMove(t, c);
        }
    }

    private Dictionary<string, string> FeastWords(Town t)
    {
        int people = t.Folk.Count(c => c.Alive) + Creatures.Count(c => c.Alive && c.Person != null && InTown(c));
        return new()
        {
            ["town"] = t.Name, ["year"] = $"{YearNow}", ["people"] = $"{people}", ["fallen"] = $"{t.Fallen}", ["lamps"] = $"{Math.Max(0, t.Fallen - _fallenAtFeast)}",
            ["dish"] = t.Dish?.Name ?? "", ["inn"] = t.Buildings.Find(b => b.Kind == "inn") is { } inn ? NameOf(inn) : "the inn", ["names"] = $"{people - Creatures.Count(c => c.Alive && c.Mask != null && c.Person != null && InTown(c))}",
            ["stones"] = TextTools.Counted(t.Graves.Count, "stone"), ["chickens"] = TextTools.Counted(t.Animals.Count(a => a.Kind == "chicken"), "chicken"), ["dogs"] = TextTools.Counted(t.Animals.Count(a => a.Kind == "dog"), "dog"), ["cats"] = TextTools.Counted(t.Animals.Count(a => a.Kind == "cat"), "cat"),
            ["below"] = $"{Creatures.Count(c => c.Alive && c.Person is { Job: "" } && !InTown(c))}", ["guest"] = Creatures.Find(c => c.Alive && c.Person != null && c.Mask == null && c.Species.Lineage is not ("people" or "hollow") && InTown(c))?.Name ?? "",
            ["came_up"] = Feast?.CameUp ?? "",
        };
    }

    private static string FillIn(string text, Dictionary<string, string> words)
    {
        foreach (var (key, value) in words) text = text.Replace($"{{{key}}}", value);
        return text;
    }

    private bool HasTwist(Town t, string what) => what switch
    {
        "none_fallen" => TickCount > (long)Def.DaysPerYear * Def.TicksPerDay && t.Fallen == _fallenAtFeast,
        "many_fallen" => t.Fallen - _fallenAtFeast >= 25,
        "came_up" => Feast?.CameUp is { Length: > 0 },
        "impostor" => Creatures.Exists(c => c.Alive && c.Mask != null && c.Person != null && InTown(c)),
        "monster_member" => Creatures.Exists(c => c.Alive && c.Person != null && c.Mask == null && c.Species.Lineage is not ("people" or "hollow") && InTown(c)),
        "party_below" => Creatures.Count(c => c.Alive && c.Person is { Job: "" } && !InTown(c)) > 1,
        "dish" => t.Dish != null,
        "hungry" => t.Prosperity < 0.5,
        "ruins" => t.Buildings.Exists(b => b.Burnt),
        "wave" => WaveStrength > 0,
        "dead_walk" => Creatures.Exists(c => c.Alive && c.Species.Undead && c.InLife?.Lineage == "people" && c.Name.StartsWith("Risen ", StringComparison.Ordinal)),
        "goblin_guest" => Shops.Exists(s => s.Keeper.Alive && s.Keeper.Species.Lineage == "goblin"),
        "stampede" => StampedeNow,
        _ => false,
    };

    /// <summary>The first twist that fits, if it has not been told for some years. Most years have none.</summary>
    private string TwistOf(Town t, FeastDef f, Rng dice)
    {
        foreach (var (what, _) in f.Twists)
        {
            if (what is "came_up" || !HasTwist(t, what) || _twists.TryGetValue($"{Feast!.Id} {what}", out int year) && YearNow - year < 5 || what != "stampede" && !dice.Chance(what is "dish" or "party_below" ? 0.2 : 0.5)) continue;
            _twists[$"{Feast!.Id} {what}"] = YearNow;
            return what;
        }
        return "";
    }

    private void BeginFeast(Town t, Feast feast, FeastDef f)
    {
        feast.Begun = true;
        var dice = DiceFor(Mark(feast.Id), 20);
        int before = FeastsHeld.GetValueOrDefault(feast.Id);
        if (StampedeNow || DemonLord is { Alive: true } lord && InTown(lord))
        {
            if (f.Twists.TryGetValue("stampede", out string? off)) Tell(News($"feast {feast.Id} off", 1), off);
            feast.Twist = "stampede";
            return;
        }
        FeastsHeld[feast.Id] = before + 1;
        // A town from an older save has never counted its lamps. The stones of the last year tell how many it needs.
        if (f.Lamps && before == 0 && YearNow > 1) _fallenAtFeast = Math.Max(_fallenAtFeast, t.Fallen - t.Graves.Count(g => g.Fallen && DaysSince(g.Tick) < Def.DaysPerYear));
        feast.Twist = before == 0 ? "" : TwistOf(t, f, dice);
        if (feast.Twist != "") Tell(News("feast twist", 3), f.Twists[feast.Twist]);
        else if (f.Begins.Count > 0) Tell(before == 0 ? Importance.Normal : Importance.Minor, f.Begins[before % f.Begins.Count]);
        if (t.Gathering?.Until != feast.Until || t.Gathering.Place != f.Place) Gather(t, feast, f);
        if (f.SettlesPrices > 0) foreach (string id in t.Glut.Keys.ToList()) t.Glut[id] *= 1 - Math.Clamp(f.SettlesPrices, 0, 1);
        if (f.Feeds) foreach (var c in Creatures) if (c.Alive && c.Person is { Job: "" } && InTown(c)) (c.Energy, c.Hp) = (c.MaxEnergy, Math.Max(c.Hp, Math.Min(c.MaxHp, c.Hp + c.MaxHp * 0.25)));
        if (f.Lamps) feast.CameUp = "";

        void Tell(Importance importance, string text)
        {
            text = FillIn(text, FeastWords(t));
            Record(importance, text);
            (_lastFeast, _lastFeastText, _lastFeastTick) = (feast.Id, text, TickCount);
        }
    }

    private void EndFeast(Town t, Feast feast)
    {
        if (!feast.Begun || FeastDefOf(feast.Id) is not { } f || feast.Twist == "stampede") return;
        if (feast.CameUp != "" && f.Twists.TryGetValue("came_up", out string? up) && (!_twists.TryGetValue($"{feast.Id} came_up", out int year) || YearNow - year >= 5) && DiceFor(Mark(feast.Id), 22).Chance(0.4))
        {
            _twists[$"{feast.Id} came_up"] = YearNow;
            string text = FillIn(up, FeastWords(t));
            Record(News("feast twist", 3), text);
            (_lastFeastText, feast.Twist) = (text, "came_up");
        }
        // On such a day it is harder to stay angry, and easier to find somebody.
        foreach (var c in Townspeople(t))
        {
            var (n, dice) = (NotesOf(c), DiceFor(c.Id, 21));
            if (n.QuarrelSince > 0 && c.Id < n.Friend && dice.Chance(0.3)) MakeUp(c, n, f.When != "" ? f.When : $"at the {f.Name}");
            else if (f.Lives.Count > 0 && YearsOld(c) >= 4 && DaysSince(n.LastEntry) > 9 && dice.Chance(0.055)) Live(c, f.Lives.Select(l => FillIn(l, FeastWords(t))).ToArray());
        }
        if (f.Lamps) _fallenAtFeast = t.Fallen;
    }

    /// <summary>Somebody comes home while the others are standing at the stairs.</summary>
    private void ComesUpAtFeast(Creature hero)
    {
        if (Feast is { Begun: true } f && TickCount < f.Until && f.CameUp == "") f.CameUp = hero.Name;
    }
}
