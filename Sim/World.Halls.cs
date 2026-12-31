namespace IsekaiSim;

/// <summary>What a building becomes when the best of its people have come far enough.</summary>
public sealed class HallStage
{
    public string Name { get; init; } = "";
    public string Description { get; init; } = "";
    /// <summary>The tier of the class and the level that somebody must have.</summary>
    public int Tier { get; init; } = 1;
    public int Level { get; init; }
    /// <summary>For buildings that live from a trade: the rank, 0 to 4.</summary>
    public int TradeRank { get; init; }
    /// <summary>How often the dead who are called here answer: 0 never, 1 always. See World.Revival.cs.</summary>
    public double Returns { get; init; }
}

/// <summary>
/// Buildings that belong to a class: a tower where there is a mage, a lodge where there are hunters. They rise with the best of their people,
/// teach the others, and stand empty when nobody of the kind is left.
/// </summary>
public sealed partial class World
{
    public int HallsBuilt { get; private set; }
    public int HallsRisen { get; private set; }
    public int HallsLeft { get; private set; }

    public static HallStage? StageOf(BuildingDef? def, Building b) => def != null && b.Stage > 0 && b.Stage <= def.Stages.Count ? def.Stages[b.Stage - 1] : null;

    /// <summary>The members of a hall, or those who have the trade it lives from. The best one first.</summary>
    public List<Creature> PeopleOf(BuildingDef def) => def.Trade != ""
        ? Creatures.Concat(Town?.Folk ?? []).Where(c => c.Alive && c.Person != null && c.Trade?.Def.Id == def.Trade).OrderByDescending(c => c.Trade!.Level).ThenBy(c => c.Id).ToList()
        : Creatures.Where(c => c.Alive && BelongsTo(def, c)).OrderByDescending(c => c.Person!.Class!.Tier).ThenByDescending(c => c.TotalLevel).ThenBy(c => c.Id).ToList();

    private static int Deserves(BuildingDef def, Creature c)
    {
        int stage = 0;
        for (int i = 0; i < def.Stages.Count; i++)
        {
            var s = def.Stages[i];
            if (def.Trade != "" ? c.Trade != null && c.Trade.Rank >= s.TradeRank : c.Person?.Class is { } k && (k.Tier > s.Tier || k.Tier == s.Tier && c.TotalLevel >= s.Level)) stage = i + 1;
        }
        return stage;
    }

    private void HallsDay(Town t)
    {
        if (t.Plan == null) return;
        foreach (var def in Content.Buildings)
        {
            if (def.Stages.Count == 0) continue;
            var people = PeopleOf(def);
            var best = people.FirstOrDefault();
            var b = t.Buildings.Find(b => b.Kind == def.Id);
            int deserved = best == null ? 0 : Deserves(def, best);
            if (b == null)
            {
                if (def.Vanishes && def.RivalOf == "" && deserved > 0 && t.Level >= def.FromLevel && t.Buildings.Count(o => DefOf(o)?.Vanishes == true) < 2 + 2 * t.Level && Rng.Chance(0.05)) FoundHall(t, def, best!);
                continue;
            }
            if (b.State == BuildingState.Site || b.State == BuildingState.Ruin || Burning(b)) continue;
            if (def.Vanishes)
            {
                if (people.Count > 0) b.Changed = b.State == BuildingState.Standing ? TickCount : b.Changed;
                if (b.State == BuildingState.Standing && people.Count == 0 && TickCount - b.Changed > 25L * Def.TicksPerDay) { LeaveHall(t, b, def); continue; }
                if (b.State == BuildingState.Empty)
                {
                    if (best != null && deserved > 0 && Rng.Chance(0.15)) OpenHall(t, b, def, best);
                    else if (TickCount - b.Changed > 90L * Def.TicksPerDay && Rng.Chance(0.02)) RemoveHall(t, b, def);
                    continue;
                }
            }
            // One step at a time. What has been built stays, even if the one for whom it was built does not.
            if (best != null && deserved > b.Stage && b.Work == BuildingWork.None && t.Buildings.Count(o => o.Work != BuildingWork.None) <= 1 + t.Level && Rng.Chance(0.08))
            {
                (b.Work, b.Progress, b.PatronId, b.Patron) = (BuildingWork.Rise, 0, best.Id, best.Name);
                b.Story.Add((TickCount, $"Being rebuilt because of {best.Name}"));
            }
            if (b.State == BuildingState.Standing) LifeInTheHall(t, b, def, people);
        }
    }

    private void FoundHall(Town t, BuildingDef def, Creature? best)
    {
        var plan = t.Plan!;
        // Not at the end of the world, and not in the middle of somebody's plans: a free plot not too far from the square.
        var lot = plan.Lots.Where(l => !l.Taken && (l.Kind == def.Id || l.Kind == "house" && l.Area.W >= 5)).OrderBy(l => l.Kind == def.Id ? 0 : 1).ThenBy(l => Dist(l.DoorX, l.DoorY, plan.Square.MiddleX, plan.Square.MiddleY) + 0.01 * l.Order).FirstOrDefault();
        if (lot == null) return;
        CutTrees(t, 5);
        var (w, h) = def.SizeAt(t.Level);
        var b = new Building { Kind = def.Id, DoorX = lot.DoorX, DoorY = lot.DoorY, Lot = plan.Lots.IndexOf(lot), Built = TickCount, Changed = TickCount, Stage = def.Stages.Count > 0 ? 1 : 0, PatronId = best?.Id ?? 0, Patron = best?.Name ?? "" };
        if (def.Names.Count > 0) b.Name = Rng.Pick(def.Names);
        Shape(b, lot, w, h);
        lot.Taken = true;
        t.Buildings.Add(b);
        (b.Style, b.State, b.Work) = (StyleNow(t), BuildingState.Site, BuildingWork.Build);
        ClearGround(t, lot.Area, 1);
        for (int y = b.Y; y < b.Y + b.H; y++) for (int x = b.X; x < b.X + b.W; x++) Unblock(y * W + x, Ground.Sand);
        Pave(t, WayToStreet(lot));
        if (best == null) Record(Importance.Normal, $"{t.Name} is building {A(def.Name.ToLowerInvariant())}");
        best?.Log(TickCount, $"Has asked the town for a piece of ground, and has got it. It will be {ItsName(def, 1)}");
        TownChanged();
    }

    /// <summary>"a wizard tower", "the tower that thinks" as part of a sentence.</summary>
    private static string ItsName(BuildingDef def, int stage)
    {
        string name = stage > 0 && stage <= def.Stages.Count ? def.Stages[stage - 1].Name : def.Name;
        return name.Contains(" of ") || name.Contains(" That ") || name.Contains(" above ") || name.Contains(" under ") || name.Contains(" without ") || name.Contains(" with ") || name.Contains(" in ") || name.Contains(" at ") || name.Contains(" to") ? $"the {name}" : A(name.ToLowerInvariant());
    }

    private static string TheHall(BuildingDef def, int stage) => ItsName(def, stage) is var n && n.StartsWith("a ") ? $"the {n[2..]}" : n.StartsWith("an ") ? $"the {n[3..]}" : n;

    /// <summary>Called when the carpenters have finished it. True if it was a hall, so that nobody else has to say anything.</summary>
    private bool HallStands(Town t, Building b)
    {
        if (DefOf(b) is not { Vanishes: true } def || b.Stage == 0) return false;
        HallsBuilt++;
        Record(News($"hall {def.Id}", 1), $"{t.Name} has {ItsName(def, b.Stage)} now, because of {b.Patron}. {StageOf(def, b)?.Description.TrimEnd('.')}", Creatures.Find(c => c.Id == b.PatronId));
        OpenedPlace(b.Kind);
        return true;
    }

    private void HallRises(Town t, Building b)
    {
        if (DefOf(b) is not { } def || b.Stage >= def.Stages.Count) return;
        string before = NameOf(b);
        b.Stage++;
        b.Style = Math.Min(3, Math.Max(b.Style, StyleNow(t)) + (b.Stage >= 3 ? 1 : 0));
        HallsRisen++;
        b.Story.Add((TickCount, $"Rebuilt as {ItsName(def, b.Stage)}, because of {b.Patron}"));
        bool last = b.Stage == def.Stages.Count;
        Record(last ? Importance.Historic : News("hall rises", 6), $"{(before.StartsWith("The ") ? before : $"The {(b.Name != "" ? before : before.ToLowerInvariant())}")} of {t.Name} has grown with {b.Patron}. It is {ItsName(def, b.Stage)} now. {StageOf(def, b)?.Description.TrimEnd('.')}", Creatures.Find(c => c.Id == b.PatronId));
        OpenedPlace(b.Kind);
    }

    private void LeaveHall(Town t, Building b, BuildingDef def)
    {
        (b.State, b.Changed) = (BuildingState.Empty, TickCount);
        HallsLeft++;
        b.Story.Add((TickCount, "Nobody comes any more"));
        Record(News("hall empty", 3, Importance.Major, Importance.Normal), Pun([
            $"There is nobody left in {t.Name} who has a key to {TheHall(def, b.Stage)}. Somebody still sweeps in front of the door",
            $"The windows of {TheHall(def, b.Stage)} in {t.Name} stay dark. The last one who lived from it is gone",
            $"In {t.Name} they have put boards across the door of {TheHall(def, b.Stage)}. Loosely, in case somebody comes back"]));
        TownChanged();
    }

    private void OpenHall(Town t, Building b, BuildingDef def, Creature best)
    {
        (b.State, b.Changed, b.PatronId, b.Patron) = (BuildingState.Standing, TickCount, best.Id, best.Name);
        b.Story.Add((TickCount, $"Opened again by {best.Name}"));
        Record(News("hall open", 3, Importance.Major, Importance.Normal), $"{best.FullName} has taken the boards off the door of {TheHall(def, b.Stage)} in {t.Name}. The cups were still on the table", best);
        TownChanged();
    }

    private void RemoveHall(Town t, Building b, BuildingDef def)
    {
        for (int y = b.Y; y < b.Y + b.H; y++) for (int x = b.X; x < b.X + b.W; x++) Unblock(y * W + x, Ground.Grass);
        t.Buildings.Remove(b);
        t.Plan!.Lots[b.Lot].Taken = false;
        Record(Importance.Normal, $"{TheHall(def, b.Stage).Capital()} of {t.Name} has been taken down. The stones are in seven other houses now");
        TownChanged();
    }

    // ---- What it is good for ----

    private void LifeInTheHall(Town t, Building b, BuildingDef def, List<Creature> people)
    {
        if (def.Classes.Count == 0) return;
        int stage = Math.Max(1, b.Stage);
        var here = people.Where(c => InTown(c) && c.Person!.Party == null && !c.Person.Wounded).ToList();
        foreach (var c in here)
        {
            GainXp(c, (1 + 1.5 * stage) * (def.Gives == "drill" ? 1.8 : 1));
            if (def.Teaches.Count == 0 || !Rng.Chance(0.012 * stage)) continue;
            var open = def.Teaches.Select(id => Content.Skills.Find(s => s.Id == id)).OfType<SkillDef>().Where(s => s.Allowed[c.Species.Index] && !KnowsOrOutgrew(c, s)).ToList();
            if (open.Count == 0 || c.SlotsUsed >= c.Slots) continue;
            var lesson = Rng.Pick(open);
            if (Give(c, lesson, SkillSource.Taught)) c.Log(TickCount, $"Learned {lesson.Name} in {TheHall(def, b.Stage)}{(people[0] != c ? $", from {people[0].Name}" : ", from an old book")}");
        }
        switch (def.Gives)
        {
            case "spells":
                if (here.Count > 0 && Rng.Chance(0.1 * stage) && t.Provisions.Count < MostProvisions && Content.Provisions.Where(p => p.Trade == "runemaker" && p.Level <= 2 + 2 * stage).ToList() is { Count: > 0 } slips)
                    t.Provisions.Add(new Provision { Def = Rng.Pick(slips), Quality = 0.9 + 0.08 * stage, Maker = here[0].Name, MakerId = here[0].Id });
                break;
            case "brews":
                if (here.Count > 0 && Rng.Chance(0.12 * stage) && t.Provisions.Count < MostProvisions && Content.Provisions.Where(p => p.Trade == "alchemist" && p.Level <= 2 + 3 * stage).ToList() is { Count: > 0 } bottles)
                    t.Provisions.Add(new Provision { Def = Rng.Pick(bottles), Quality = 0.9 + 0.08 * stage, Maker = here[0].Name, MakerId = here[0].Id });
                break;
            case "hunt":
                t.Stock["raw_meat"] = Math.Min(30, t.Stock.GetValueOrDefault("raw_meat") + stage);
                break;
            case "blessing":
                foreach (var c in Creatures) if (c.Person is { } p && p.RestUntil > TickCount && InTown(c)) p.RestUntil -= (long)(0.25 * stage * Def.TicksPerDay);
                break;
            case "songs":
                t.Prosperity = Math.Min(3, t.Prosperity + 0.004 * stage);
                if (here.Count > 0 && t.Gathering == null | t.Gathering?.Until < TickCount && NextFeast is not { Days: < 2 } && Rng.Chance(0.05 * stage))
                {
                    long from = TickCount + (18 - MorningHour) * Def.TicksPerDay / 24;
                    t.Gathering = new Gathering { Place = b.Kind, Reason = $"listens to {here[0].Name}", From = from, Until = from + Def.TicksPerDay / 8 };
                    Concerts++;
                    if (Concerts <= 2 || Rng.Chance(0.1)) Record(News("concert", 2), $"{here[0].FullName} {(here[0].Person != null ? "plays" : "plays")} in {TheHall(def, b.Stage)} of {t.Name} tonight. {(stage >= 3 ? "There are people on the roof" : "The door had to be left open, so that the last ones could breathe")}", here[0]);
                }
                break;
            case "market":
                if (here.Count > 0 && Rng.Chance(0.035 * stage) && Content.Items.Where(i => i.InChests && i.Rarity >= Rarity.Rare && i.Rarity <= Rarity.Uncommon + stage).ToList() is { Count: > 0 } goods)
                {
                    var thing = MakeItem(Rng.Pick(goods), $"Was suddenly for sale in {t.Name}. Nobody has asked");
                    if (t.Shop.Count >= 30 && t.Shop.Where(i => i.Name == "").MinBy(i => i.Worth) is { } dull) t.Shop.Remove(dull);
                    t.Shop.Add(thing);
                    DarkDeals++;
                    Record(News("dark deal", 2), $"{A(thing.FullName).Capital()} is for sale in {t.Name} this morning. It was not there in the evening. {here[0].Name} knows nothing about it, and has said so without being asked", here[0]);
                }
                break;
            case "stillness":
                foreach (var c in here) if (c.Memories.Find(m => m.Feeling <= Hatred && m.Cause != Cause.KilledKin) is { } old && Rng.Chance(0.02 * stage)) { c.Memories.Remove(old); c.Log(TickCount, $"Has walked around the courtyard until {old.Name} did not matter any more"); }
                break;
            case "beasts":
                if (t.Animals.Count < 14 + 2 * stage && Rng.Chance(0.02 * stage) && t.Animals.Count > 0) { var like = Rng.Pick(t.Animals); t.Animals.Add(new TownAnimal { Kind = like.Kind, X = b.DoorX, Y = b.DoorY + 1, PrevX = b.DoorX, PrevY = b.DoorY + 1 }); }
                break;
        }
    }
    public int Concerts { get; private set; }
    public int DarkDeals { get; private set; }
}
