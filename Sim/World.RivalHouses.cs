namespace IsekaiSim;

/// <summary>What two houses can do to each other. Mirrors data/rivalries. In texts {a} is a member of the one that acts, {b} one of the other, {A} and {B} are the houses.</summary>
public sealed class RivalryDef
{
    public required string Id { get; init; }
    /// <summary>The kinds of building. The second is the younger one.</summary>
    public string Old { get; init; } = "";
    public string Young { get; init; } = "";
    public string Begins { get; init; } = "";
    public List<RivalAct> Acts { get; init; } = [];
    public string Peace { get; init; } = "";
    /// <summary>When the last member of one of them is gone.</summary>
    public string Won { get; init; } = "";
}

public sealed class RivalAct
{
    public string Text { get; init; } = "";
    /// <summary>How much angrier they are afterwards.</summary>
    public double Heat { get; init; } = 0.06;
    /// <summary>How much more people think of those who did it.</summary>
    public double Favour { get; init; } = 0.05;
    /// <summary>Only when they are at least that angry, 0 to 1.</summary>
    public double From { get; init; }
    /// <summary>"duel": both need some days of rest. "poach": {b} changes sides. "learn": {a} takes a skill of {b}. "coins": the other house pays. "fire": it burns.</summary>
    public string What { get; init; } = "";
    public double Weight { get; init; } = 1;
}

/// <summary>Two houses that want the same people.</summary>
public sealed class HouseFeud
{
    public required string Id { get; init; }
    public string Old { get; init; } = "";
    public string Young { get; init; } = "";
    public long Since { get; init; }
    /// <summary>0 to 1.</summary>
    public double Heat { get; internal set; } = 0.25;
    /// <summary>What the town thinks: -1 all for the old one, 1 all for the young one.</summary>
    public double Favour { get; internal set; }
    public bool Peace { get; internal set; }
    public long Ended { get; internal set; }
    public List<(long Tick, string Text)> Story { get; } = [];
    internal List<int> Told { get; } = [];
}

/// <summary>A second temple, a second tower, a second inn. Everybody wins by it, apart from those who are in it.</summary>
public sealed partial class World
{
    public List<HouseFeud> HouseFeuds { get; } = [];
    public int RivalActs { get; private set; }

    private HouseFeud? FeudOf(string kind) => HouseFeuds.Find(f => f.Ended == 0 && (f.Old == kind || f.Young == kind));

    /// <summary>Whether somebody goes in and out there. If there are two houses for the same people, each of them has chosen one.</summary>
    public bool BelongsTo(BuildingDef def, Creature c)
    {
        if (c.Person is not { Job: "", Class: { } k } p || !def.Classes.Contains(k.Id)) return false;
        if (FeudOf(def.Id) is not { } f) return def.RivalOf == "" || p.Side == def.Id;
        if (p.Side != f.Old && p.Side != f.Young) return def.Id == (Mark($"side {f.Id} {c.Id}") % 1000 < 500 + (int)(300 * f.Favour) ? f.Young : f.Old);
        return p.Side == def.Id;
    }

    private void RivalsDay(Town t)
    {
        foreach (var r in Content.Rivalries)
        {
            var (old, young) = (Content.Buildings.Find(b => b.Id == r.Old), Content.Buildings.Find(b => b.Id == r.Young));
            if (old == null || young == null) continue;
            var (a, b) = (t.Buildings.Find(x => x.Kind == r.Old), t.Buildings.Find(x => x.Kind == r.Young));
            var feud = HouseFeuds.Find(f => f.Id == r.Id && f.Ended == 0);
            if (feud == null)
            {
                // Somebody who is good enough to lead, and not good enough to be the first.
                if (b == null && a is { State: BuildingState.Standing, Stage: >= 1 } && young.Classes.Count > 0 && t.Level >= young.FromLevel && Rng.Chance(0.02))
                {
                    var people = Creatures.Where(c => c.Alive && c.Person is { Job: "", Class: { } k } && young.Classes.Contains(k.Id)).OrderByDescending(c => c.Person!.Class!.Tier).ThenByDescending(c => c.TotalLevel).ToList();
                    if (people.Count >= 4 && people.Skip(1).FirstOrDefault(c => Deserves(young, c) > 0) is { } second)
                    {
                        foreach (var c in people) c.Person!.Side = c == second ? r.Young : c == people[0] ? r.Old : "";
                        FoundHall(t, young, second);
                        b = t.Buildings.Find(x => x.Kind == r.Young);
                    }
                }
                if (b is not { State: BuildingState.Standing } || a is not { State: BuildingState.Standing }) continue;
                HouseFeuds.Add(feud = new HouseFeud { Id = r.Id, Old = r.Old, Young = r.Young, Since = TickCount });
                string begins = Fill(r.Begins, t, a, b, null, null);
                feud.Story.Add((TickCount, begins));
                Record(News("rivals", 3, Importance.Historic, Importance.Major), begins, Creatures.Find(c => c.Id == b.PatronId));
                continue;
            }
            if (a == null || b == null || a.State is BuildingState.Empty or BuildingState.Ruin && a.Work == BuildingWork.None && !a.Burnt || b.State == BuildingState.Empty)
            {
                var winner = a is { State: BuildingState.Standing } ? a : b is { State: BuildingState.Standing } ? b : null;
                if (winner == null) continue;
                feud.Ended = TickCount;
                string won = Fill(r.Won, t, winner, winner == a ? b : a, null, null, winner == a ? old : young, winner == a ? young : old);
                feud.Story.Add((TickCount, won));
                Record(Importance.Major, won);
                foreach (var c in Creatures) if (c.Person != null && (c.Person.Side == r.Old || c.Person.Side == r.Young)) c.Person.Side = "";
                continue;
            }
            if (a.State != BuildingState.Standing || b.State != BuildingState.Standing) continue;
            feud.Heat = Math.Max(0, feud.Heat - 0.002);
            // Competition is good for the skin.
            foreach (var c in Creatures) if (c.Person is { Party: null } && InTown(c) && (BelongsTo(old, c) || BelongsTo(young, c))) GainXp(c, 1 + 2 * feud.Heat);
            if (!feud.Peace && feud.Heat < 0.12 && TickCount - feud.Since > Days(1.5 * Def.DaysPerYear, Def) && r.Peace != "" && Rng.Chance(0.02))
            {
                feud.Peace = true;
                string peace = Fill(r.Peace, t, a, b, PeopleOf(old).FirstOrDefault(), PeopleOf(young).FirstOrDefault());
                feud.Story.Add((TickCount, peace));
                Record(Importance.Major, peace);
            }
            if (Rng.Chance((feud.Peace ? 0.006 : 0.018) + 0.03 * feud.Heat)) RivalActs += Act(t, r, feud, a, b, old, young) ? 1 : 0;
        }
    }

    private bool Act(Town t, RivalryDef r, HouseFeud feud, Building a, Building b, BuildingDef old, BuildingDef young)
    {
        bool turn = Rng.Chance(0.5);
        var (from, to, fromDef, toDef) = turn ? (a, b, old, young) : (b, a, young, old);
        List<Creature> Of(BuildingDef d) => d.Classes.Count > 0 ? PeopleOf(d).Where(InTown).ToList() : Creatures.Concat(t.Folk).Where(c => c.Alive && c.Person != null && c.Person.Job == d.Job && d.Job != "").ToList();
        var (mine, theirs) = (Of(fromDef), Of(toDef));
        if (mine.Count == 0 || theirs.Count == 0) return false;
        // No story twice before all have been told.
        var open = r.Acts.Select((x, i) => (Act: x, At: i)).Where(x => x.Act.From <= feud.Heat && !feud.Told.Contains(x.At) && (x.Act.What != "poach" || theirs.Count > 1) && (x.Act.What != "fire" || !feud.Peace)).ToList();
        if (open.Count == 0) { feud.Told.Clear(); return false; }
        double at = Rng.NextDouble() * open.Sum(x => x.Act.Weight);
        var (act, index) = open[^1];
        foreach (var x in open) if ((at -= x.Act.Weight) < 0) { (act, index) = x; break; }
        feud.Told.Add(index);
        var (one, other) = (Rng.Pick(mine), Rng.Pick(act.What == "poach" ? theirs.Skip(1).ToList() : theirs));
        string text = Fill(act.Text, t, from, to, one, other);
        feud.Heat = Math.Clamp(feud.Heat + act.Heat * (feud.Peace ? 0.4 : 1), 0, 1);
        feud.Favour = Math.Clamp(feud.Favour + (turn ? -1 : 1) * act.Favour, -1, 1);
        switch (act.What)
        {
            case "duel":
                foreach (var c in new[] { one, other }) { c.Hp = Math.Max(1, c.Hp * 0.4); if (c.Person!.Job == "") c.Person.RestUntil = Math.Max(c.Person.RestUntil, TickCount + 3L * Def.TicksPerDay); }
                Remember(one, other, -0.25, Cause.NearlyKilled);
                Remember(other, one, -0.25, Cause.NearlyKilled);
                GainXp(one, 10);
                GainXp(other, 6);
                break;
            case "poach":
                other.Person!.Side = fromDef.Id;
                other.Log(TickCount, $"Goes to {TheHall(fromDef, from.Stage)} now. The way there is not longer, only different");
                break;
            case "learn":
                if (other.Skills.Where(s => s.Def.Rarity < Rarity.Unique && s.Def.Allowed[one.Species.Index] && !KnowsOrOutgrew(one, s.Def)).ToList() is { Count: > 0 } known && one.SlotsUsed < one.Slots) Give(one, Rng.Pick(known).Def, SkillSource.Taught);
                break;
            case "coins": t.Gold += 15; break;
            case "fire": SetOnFire(t, to); break;
        }
        feud.Story.Add((TickCount, text));
        if (feud.Story.Count > 60) feud.Story.RemoveAt(1);
        Record(act.What == "fire" ? Importance.Major : News($"rival {feud.Id}", 5, Importance.Normal, Importance.Minor), text, one);
        return true;
    }

    private string Fill(string text, Town t, Building? a, Building? b, Creature? one, Creature? other, BuildingDef? aDef = null, BuildingDef? bDef = null)
    {
        string Name(Building? x, BuildingDef? d) => (d ??= x == null ? null : DefOf(x)) == null ? "the other house" : x is { Name: not "" } ? x.Name : TheHall(d, x?.Stage ?? 0);
        text = text.Replace("{A}", Name(a, aDef)).Replace("{B}", Name(b, bDef)).Replace("{a}", one?.Name ?? "Somebody").Replace("{b}", other?.Name ?? "somebody").Replace("{town}", t.Name);
        return text.Capital();
    }
}
