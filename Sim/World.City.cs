namespace IsekaiSim;

/// <summary>Something the town can decide. Mirrors data/town_laws.</summary>
public sealed class TownLawDef
{
    public required string Id { get; init; }
    public string Name { get; init; } = "";
    public string Description { get; init; } = "";
    /// <summary>How it is told: {town}, {mayor}.</summary>
    public string Enacted { get; init; } = "";
    public string Repealed { get; init; } = "";
    /// <summary>What changes: homes, crews, prosperity, arrivals, quest_pay, tax, births, return_price, stamina of the guards, see World.LawFactor.</summary>
    public Dictionary<string, double> Effects { get; init; } = [];
    public double Cost { get; init; }
    public int FromLevel { get; init; }
    /// <summary>Only while something is the case: "poor", "rich", "danger", "crowded", "fire", "ruins", "fallen", "monsters_in_guild", "winter".</summary>
    public string When { get; init; } = "";
    /// <summary>How the people like it, -1 to 1.</summary>
    public double Popular { get; init; }
    public List<string> Against { get; init; } = [];
    public double Weight { get; init; } = 1;
}

/// <summary>What somebody promises before an election. Mirrors data/programmes.</summary>
public sealed class ProgrammeDef
{
    public required string Id { get; init; }
    public string Name { get; init; } = "";
    public string Slogan { get; init; } = "";
    /// <summary>Laws they will want, and how much.</summary>
    public Dictionary<string, double> Wants { get; init; } = [];
    public Dictionary<string, double> Effects { get; init; } = [];
    /// <summary>When people like to hear it, see TownLawDef.When.</summary>
    public string When { get; init; } = "";
    /// <summary>For candidates who do not say anything, because they are cats.</summary>
    public bool Silent { get; init; }
}

/// <summary>A chair in the town hall. Mirrors data/offices.</summary>
public sealed class OfficeDef
{
    public required string Id { get; init; }
    public string Name { get; init; } = "";
    public string Description { get; init; } = "";
    public int FromLevel { get; init; }
    public Dictionary<string, double> Effects { get; init; } = [];
    /// <summary>Jobs that are asked first.</summary>
    public List<string> Asks { get; init; } = [];
}

/// <summary>Something that happens in a town hall. Mirrors data/happenings.</summary>
public sealed class HappeningDef
{
    public required string Id { get; init; }
    public string Text { get; init; } = "";
    public double Approval { get; init; }
    /// <summary>A share of the treasury, or coins if it is above 1.</summary>
    public double Gold { get; init; }
    public string When { get; init; } = "";
    public double Weight { get; init; } = 1;
    /// <summary>The one who holds this office is gone afterwards.</summary>
    public string Loses { get; init; } = "";
    public bool Cat { get; init; }
}

public sealed class Mayor
{
    /// <summary>0 for those who are not people.</summary>
    public int Id { get; init; }
    public string Name { get; init; } = "";
    public string Programme { get; init; } = "";
    public long Since { get; init; }
    public long Until { get; internal set; }
    public string Votes { get; init; } = "";
    /// <summary>0 to 1.</summary>
    public double Approval { get; internal set; } = 0.55;
    public int Terms { get; internal set; } = 1;
    public List<(long Tick, string Text)> Acts { get; } = [];
    public string End { get; internal set; } = "";
}

public sealed class TownLaw
{
    public required string Id { get; init; }
    public long Since { get; init; }
    public string By { get; init; } = "";
}

public sealed class Candidate
{
    public int Id { get; init; }
    public string Name { get; init; } = "";
    public string Programme { get; init; } = "";
    public int Votes { get; internal set; }
}

/// <summary>
/// The town governs itself. Every two years it elects somebody who has promised something, and who then finds out how much is in the chest.
/// </summary>
public sealed partial class World
{
    private const int TermYears = 2;

    private bool TownCase(Town t, string when) => when switch
    {
        "" => true,
        "poor" => t.Chest < 150 || t.Prosperity < 0.6,
        "rich" => t.Chest > 900 && t.Prosperity > 0.9,
        "danger" => t.Closed.Count > 0 || t.Danger.Values.Sum() > 4,
        "crowded" => t.Homes >= t.HomesWanted || t.Homes > t.Buildings.Count(b => b is { Kind: "house", State: BuildingState.Standing }) * 1.4,
        "fire" => t.Buildings.Exists(b => b.Burnt),
        "ruins" => t.Buildings.Count(b => b.Kind == "house" && b.State is BuildingState.Empty or BuildingState.Ruin) >= 3,
        "fallen" => t.Graves.Count > 12,
        "monsters_in_guild" => GuildCards > 0,
        "winter" => Season == 3,
        _ => false,
    };

    /// <summary>What the laws, the offices and the mayor make of something. 1 is no change.</summary>
    public double LawFactor(string what)
    {
        if (Town is not { } t || t.Mayor == null && t.Laws.Count == 0) return 1;
        double f = 1;
        foreach (var l in t.Laws) if (Content.TownLaws.Find(d => d.Id == l.Id) is { } d && d.Effects.TryGetValue(what, out double e)) f *= 1 + e;
        foreach (var (id, who) in t.Council) if (Content.Offices.Find(d => d.Id == id) is { } d && d.Effects.TryGetValue(what, out double e)) f *= 1 + e * Able(who);
        if (t.Mayor is { } m && Content.Programmes.Find(p => p.Id == m.Programme) is { } g && g.Effects.TryGetValue(what, out double x)) f *= 1 + x;
        return Math.Clamp(f, 0.3, 3);
    }

    /// <summary>How good somebody is at sitting on a chair, 0.4 to 1.4.</summary>
    private double Able(int id) => FindCreature(id) is { } c ? Math.Clamp(0.4 + c.Mind / 25.0, 0.4, 1.4) : 0;

    private static long Days(double days, WorldDef def) => (long)(days * def.TicksPerDay);
    private string Told(string text, Town t, string who = "") => text.Replace("{town}", t.Name).Replace("{mayor}", t.Mayor?.Name ?? "the mayor").Replace("{who}", who);

    private void CityDay(Town t)
    {
        if (t.Plan == null || Content.Programmes.Count == 0) return;
        // The chest of the town: a little from every home, and a share of what is sold.
        t.Chest += (0.05 * t.Homes + 0.6 * t.Prosperity * (1 + 0.5 * t.Level)) * LawFactor("tax");
        t.Prosperity = Math.Clamp(t.Prosperity + 0.012 * (LawFactor("prosperity") - 1), 0.1, 3);
        CityLife(t);
        CityBuildings(t);
        if (t.Level < 1) return;
        if (t.Mayor is { } m)
        {
            var who = m.Id == 0 ? null : FindCreature(m.Id);
            if (m.Id != 0 && who is not { Alive: true, Person.Leaves: false }) { EndTerm(t, who == null ? "is not here any more" : "has died in office", dead: true); return; }
            m.Approval = Math.Clamp(m.Approval + 0.0025 * (t.Prosperity - 0.9) - 0.0006, 0, 1);
            if (m.Approval < 0.12 && Rng.Chance(0.1)) { Record(News("mayor out", 4), Pun([$"{m.Name} has laid the chain of the mayor of {t.Name} on the table and has gone home on foot", $"The people of {t.Name} have carried the mayor's chair out of the town hall. {m.Name} was still sitting on it"]), who); EndTerm(t, "had to go"); return; }
            Councillors(t);
            if (Rng.Chance(0.022)) MakeLaw(t, m, who);
            if (Rng.Chance(0.012)) Happens(t, m);
        }
        if (TickCount >= t.NextElection) Elect(t);
    }

    // ---- Elections ----

    public int Elections { get; private set; }
    public int CatsElected { get; private set; }

    private void Elect(Town t)
    {
        var grown = t.Folk.Where(c => c.Alive && c.Adult && c.Person is { Leaves: false } && InTown(c)).ToList();
        if (grown.Count < 6) { t.NextElection = TickCount + Days(20, Def); return; }
        Elections++;
        var (old, talk) = (t.Mayor, Content.Programmes.Where(p => !p.Silent).ToList());
        var list = new List<Candidate>();
        void Stand(Creature c, string programme) => list.Add(new Candidate { Id = c.Id, Name = c.Name, Programme = programme });
        if (old is { Id: not 0, Terms: < 4 } && FindCreature(old.Id) is { Alive: true } again && old.Approval > 0.3) Stand(again, old.Programme);
        double Draws(Creature c) => 0.3 + c.Personality.Sociability + c.Mind / 40.0 + (KnownAs(c) != "" ? 0.8 : 0) + (NotesOf(c).First ? 0.4 : 0) + 0.8 * Rng.NextDouble();
        foreach (var c in grown.OrderByDescending(Draws).Where(c => !list.Exists(o => o.Id == c.Id)).Take(3 - list.Count))
            Stand(c, talk.OrderByDescending(p => (p.When != "" && TownCase(t, p.When) ? 0.6 : 0) + (list.Exists(o => o.Programme == p.Id) ? -2 : 0) + Rng.NextDouble()).First().Id);
        // Whoever does not promise anything cannot break it.
        if (Content.Programmes.Find(p => p.Silent) is { } quiet && t.Animals.Where(a => a.Kind == "cat" && a.Name != "").ToList() is { Count: > 0 } cats && Rng.Chance(0.12)) list.Add(new Candidate { Id = 0, Name = Rng.Pick(cats).Name, Programme = quiet.Id });

        foreach (var v in grown)
        {
            var best = list.OrderByDescending(o =>
            {
                double like = Rng.NextDouble();
                if (o.Id == 0) return like * 0.75 + (old is { Approval: < 0.35 } ? 0.35 : 0.05);
                if (o.Id == v.Id) return 9;
                if (FindCreature(o.Id) is not { } c) return -1;
                like += 0.3 * c.Personality.Sociability + (c.Person!.Family == v.Person!.Family ? 0.6 : 0) + (Relation(v, c) != "" ? 0.3 : 0) + (v.Memories.Find(m => m.Id == c.Id)?.Feeling ?? 0);
                if (Content.Programmes.Find(p => p.Id == o.Programme) is { } p && p.When != "" && TownCase(t, p.When)) like += 0.25;
                if (old != null && o.Id == old.Id) like += 0.9 * (old.Approval - 0.5);
                return like;
            }).First();
            best.Votes++;
        }
        list.Sort((a, b) => b.Votes != a.Votes ? b.Votes - a.Votes : a.Id - b.Id);
        var won = list[0];
        t.NextElection = TickCount + Days(TermYears * Def.DaysPerYear, Def);
        t.LastVote.Clear();
        t.LastVote.AddRange(list);
        string votes = string.Join(" to ", list.Select(c => c.Votes));
        var face = won.Id == 0 ? null : FindCreature(won.Id);
        if (old != null && won.Id == old.Id && won.Name == old.Name)
        {
            old.Terms++;
            old.Until = t.NextElection;
            old.Approval = Math.Max(old.Approval, 0.5);
            Record(News("elected again", 3), $"{won.Name} stays mayor of {t.Name}, {votes}. It is the {(old.Terms == 2 ? "second" : old.Terms == 3 ? "third" : "last possible")} term", face);
            return;
        }
        if (old != null) EndTerm(t, "was voted out", quiet: true);
        t.Mayor = new Mayor { Id = won.Id, Name = won.Name, Programme = won.Programme, Since = TickCount, Until = t.NextElection, Votes = votes, Approval = 0.45 + 0.4 * won.Votes / grown.Count };
        t.Council.Clear();
        var plan = Content.Programmes.Find(p => p.Id == won.Programme)!;
        if (face != null) { face.Person!.Job = "mayor"; t.Hopeful.Remove(face); face.Log(TickCount, $"Is the mayor of {t.Name}. Has promised: \"{plan.Slogan}\""); }
        else CatsElected++;
        Record(won.Id == 0 || Elections == 1 ? Importance.Historic : News("elected", 4), won.Id == 0
            ? $"{t.Name} has voted, {votes}. The new mayor is {won.Name}, who is a cat. There was no speech. People say it was the best one they have ever heard"
            : Elections == 1 ? $"{t.Name} has elected its first mayor, {votes}: {won.Name}. \"{plan.Slogan}\""
            : $"{t.Name} has voted, {votes}. {won.Name} is the new mayor{(old != null ? $", after {First(old.Name)}" : "")}. \"{plan.Slogan}\"", face);
        t.Mayor.Acts.Add((TickCount, $"Elected, {votes}"));
        long at = TickCount + (long)(11 * Def.TicksPerDay / 24.0);
        if (NextFeast is not { Days: < 2 }) t.Gathering = new Gathering { Place = "square", Reason = $"listens to {First(won.Name)}", From = at, Until = at + Def.TicksPerDay / 10 };
        TownChanged();
    }

    private void EndTerm(Town t, string how, bool dead = false, bool quiet = false)
    {
        if (t.Mayor is not { } m) return;
        (m.End, m.Until) = (how, TickCount);
        t.Mayors.Add(m);
        t.Mayor = null;
        t.Council.Clear();
        if (m.Id != 0 && FindCreature(m.Id) is { Person: { Job: "mayor" } p } c) p.Job = (TickCount - c.BirthTick) / (double)c.LifespanTicks > OldAge ? "elder" : "villager";
        if (dead) Record(News("mayor dead", 3), $"{t.Name} has no mayor any more. {m.Name} {how}, {(m.Acts.Count > 3 ? "and has left a tidy desk" : "and the ink on the desk was still wet")}");
        if (!quiet) t.NextElection = Math.Min(t.NextElection, TickCount + Days(14, Def));
    }

    private void Councillors(Town t)
    {
        foreach (var o in Content.Offices)
        {
            if (o.FromLevel > t.Level) continue;
            if (t.Council.TryGetValue(o.Id, out int now))
            {
                if (FindCreature(now) is { Alive: true, Person: { Leaves: false } }) continue;
                t.Council.Remove(o.Id);
            }
            if (!Rng.Chance(0.12)) continue;
            var fit = t.Folk.Concat(Creatures.Where(c => c.Person is { Job: not "" })).Where(c => c.Alive && c.Adult && c.Person is { Leaves: false } && c.Id != t.Mayor!.Id && !t.Council.ContainsValue(c.Id))
                .OrderByDescending(c => (o.Asks.Contains(c.Person!.Job) ? 0.7 : 0) + c.Mind / 30.0 + (t.Mayor!.Id != 0 && FindCreature(t.Mayor.Id) is { } m && m.Person!.Family == c.Person.Family ? 0.5 : 0) + 0.5 * Rng.NextDouble()).FirstOrDefault();
            if (fit == null) continue;
            t.Council[o.Id] = fit.Id;
            fit.Log(TickCount, $"Is the {o.Name.ToLowerInvariant()} of {t.Name} now");
        }
    }

    // ---- Laws ----

    public int LawsMade { get; private set; }

    private void MakeLaw(Town t, Mayor m, Creature? who)
    {
        var plan = Content.Programmes.Find(p => p.Id == m.Programme);
        // What does not fit the times any more is taken back first.
        if (t.Laws.Find(l => Content.TownLaws.Find(d => d.Id == l.Id) is { } d && (d.When != "" && !TownCase(t, d.When) && TickCount - l.Since > Days(60, Def) || d.Popular < -0.3 && m.Approval < 0.3) && Rng.Chance(0.5)) is { } old)
        {
            Repeal(t, old, m);
            return;
        }
        if (plan == null || t.Laws.Count >= 2 + t.Level) return;
        var open = Content.TownLaws.Where(d => d.FromLevel <= t.Level && d.Cost <= t.Chest * 0.7 && TownCase(t, d.When) && !t.Laws.Exists(l => l.Id == d.Id || d.Against.Contains(l.Id)))
            .Select(d => (Law: d, Weight: d.Weight * (1 + 4 * plan.Wants.GetValueOrDefault(d.Id)) * (d.When != "" ? 1.6 : 1) * (plan.Silent ? Math.Max(0, d.Popular) : 1))).Where(x => x.Weight > 0).ToList();
        if (open.Count == 0) return;
        double at = Rng.NextDouble() * open.Sum(x => x.Weight);
        var law = open[^1].Law;
        foreach (var (d, w) in open) if ((at -= w) < 0) { law = d; break; }
        t.Chest -= law.Cost;
        t.Laws.Add(new TownLaw { Id = law.Id, Since = TickCount, By = m.Name });
        m.Approval = Math.Clamp(m.Approval + 0.14 * law.Popular, 0, 1);
        LawsMade++;
        string text = Told(law.Enacted, t);
        m.Acts.Add((TickCount, law.Name));
        who?.Log(TickCount, $"Has signed a law: {law.Name}");
        Record(News("law", 4, Importance.Major, Importance.Normal), text, who);
    }

    private void Repeal(Town t, TownLaw l, Mayor m)
    {
        t.Laws.Remove(l);
        if (Content.TownLaws.Find(d => d.Id == l.Id) is not { } d) return;
        m.Acts.Add((TickCount, $"Has ended: {d.Name}"));
        Record(Importance.Normal, d.Repealed != "" ? Told(d.Repealed, t) : $"The law \"{d.Name}\" is not one any more in {t.Name}");
    }

    private void Happens(Town t, Mayor m)
    {
        var open = Content.Happenings.Where(h => h.Cat == (m.Id == 0) && TownCase(t, h.When) && (h.Loses == "" || t.Council.ContainsKey(h.Loses)) && _toldOnce.GetValueOrDefault(h.Id) < TickCount - Days(2.5 * Def.DaysPerYear, Def) + (_toldOnce.ContainsKey(h.Id) ? 0 : long.MaxValue / 2)).ToList();
        if (open.Count == 0) return;
        double at = Rng.NextDouble() * open.Sum(h => h.Weight);
        var what = open[^1];
        foreach (var h in open) if ((at -= h.Weight) < 0) { what = h; break; }
        _toldOnce[what.Id] = TickCount;
        string who = what.Loses != "" && FindCreature(t.Council[what.Loses]) is { } lost ? lost.Name : t.Folk.Count > 0 ? Rng.Pick(t.Folk).Name : "somebody";
        Record(Importance.Normal, Told(what.Text, t, who), m.Id == 0 ? null : FindCreature(m.Id));
        t.Chest = Math.Max(0, Math.Abs(what.Gold) > 1 ? t.Chest + what.Gold : t.Chest * (1 + what.Gold));
        m.Approval = Math.Clamp(m.Approval + what.Approval, 0, 1);
        if (what.Loses != "" && FindCreature(t.Council[what.Loses]) is { } gone)
        {
            t.Council.Remove(what.Loses);
            if (gone.Person is { Resident: true } p) { p.Leaves = true; p.Home = null; gone.Log(TickCount, $"Has left {t.Name} at night, with a very heavy bag"); }
        }
    }
    private readonly Dictionary<string, long> _toldOnce = [];

    // ---- A town with more than one floor ----

    public int StoreysBuilt { get; private set; }

    private static int MostFloors(Building b) => b.Heritage ? 0 : Math.Min(3, b.Style);
    private int FamiliesIn(Town t, Building b) => Residents(t, b).Select(c => c.Person!.Family).Distinct().Count();

    /// <summary>When there is no room beside it, the town grows upwards. True if work has begun.</summary>
    private bool GrowUpwards(Town t, bool full)
    {
        if (t.Level < 2 || !Rng.Chance(full ? 0.16 + 0.04 * t.Level : 0.03 * t.Level)) return false;
        double cx = t.Plan!.Square.MiddleX, cy = t.Plan.Square.MiddleY;
        var b = t.Buildings.Where(b => b is { Kind: "house", State: BuildingState.Standing, Work: BuildingWork.None } && b.MoreFloors < MostFloors(b)).OrderBy(b => b.MoreFloors * 9 + Dist(b.DoorX, b.DoorY, (int)cx, (int)cy)).FirstOrDefault();
        if (b == null) return false;
        (b.Work, b.Progress) = (BuildingWork.Storey, 0);
        return true;
    }

    private void StoreyStands(Town t, Building b)
    {
        b.MoreFloors++;
        StoreysBuilt++;
        b.Story.Add((TickCount, b.Storeys switch { 2 => "Has got an upper floor", 3 => "Has got a third floor", _ => "Has got a fourth floor. The stairs are a topic now" }));
        if (StoreysBuilt is 1 or 10 or 40) Record(StoreysBuilt == 1 ? Importance.Normal : Importance.Major, StoreysBuilt == 1 ? $"In {t.Name} they are building upwards for the first time. The {b.Family} family will hear footsteps now" : StoreysBuilt == 10 ? $"{t.Name} has streets where it is dark at noon. It is growing upwards, and nobody can remember who began it" : $"From the wall of {t.Name} one sees only roofs, and above the roofs more roofs");
        MoveInAbove(t, b);
    }

    /// <summary>Another family under the same roof. The house keeps the name of the first.</summary>
    private void MoveInAbove(Town t, Building b)
    {
        string first = b.Family;
        MoveIn(t, b);
        if (first != "") b.Family = first;
    }

    // ---- The houses of a city ----

    /// <summary>Houses that a town builds when it is large enough, and that need no plot of their own in the plan.</summary>
    private void CityBuildings(Town t)
    {
        if (t.Buildings.Exists(b => b.State == BuildingState.Site && DefOf(b) is { City: true }) || t.Chest < 200 || !Rng.Chance(0.05)) return;
        foreach (var def in Content.Buildings)
        {
            if (!def.City || def.FromLevel > t.Level || t.Buildings.Exists(b => b.Kind == def.Id)) continue;
            if (def.RivalOf != "" && !t.Buildings.Exists(b => b.Kind == def.RivalOf && b.State == BuildingState.Standing)) continue;
            t.Chest -= 120;
            FoundHall(t, def, null);
            return;
        }
    }

    /// <summary>What they are good for, every day.</summary>
    private void CityLife(Town t)
    {
        foreach (var b in t.Buildings)
        {
            if (b.State != BuildingState.Standing || DefOf(b) is not { City: true } def) continue;
            switch (def.Gives)
            {
                case "rest": foreach (var c in Creatures) if (c.Person is { } p && p.RestUntil > TickCount && InTown(c)) p.RestUntil -= Def.TicksPerDay / 3; break;
                case "health": foreach (var c in Creatures) if (c.Person != null && InTown(c) && (c.Hp < c.MaxHp || c.Poison > 0)) { c.Hp = Math.Min(c.MaxHp, c.Hp + c.MaxHp * 0.4); c.Poison = 0; } break;
                case "lore": foreach (var c in Creatures) if (c.Person is { Job: "", Party: null } && InTown(c)) GainXp(c, 0.6 + c.Mind * 0.03); break;
                case "lessons":
                    foreach (var c in Creatures) if (c.Person is { Job: "", Party: null } && InTown(c)) GainXp(c, 1.2 + 0.02 * c.TotalLevel);
                    break;
                case "interest": t.Chest += Math.Min(6, t.Chest * 0.002); foreach (var c in Creatures) if (c.Person is { Job: "", Gold: > 50 } p) p.Gold += Math.Min(2, p.Gold * 0.0015); break;
                case "trade": t.Prosperity = Math.Min(3, t.Prosperity + 0.0025); break;
                case "joy": t.Prosperity = Math.Min(3, t.Prosperity + 0.0015); if (t.Mayor is { } m) m.Approval = Math.Min(1, m.Approval + 0.0006); break;
            }
        }
    }
}
