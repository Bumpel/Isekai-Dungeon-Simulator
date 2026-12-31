namespace IsekaiSim;

/// <summary>One of the dead who is carried, and by whom.</summary>
public sealed class Bearing
{
    public required Creature Who { get; init; }
    public required Creature By { get; set; }
    public List<Item> Items { get; } = [];
}

/// <summary>Somebody who lies in the temple while the living count their coins.</summary>
public sealed class Vigil
{
    public required Creature Who { get; init; }
    public long Since { get; init; }
    public double Price { get; internal set; }
    public double Paid { get; internal set; }
    public List<(int Id, string Name, double Gold)> Givers { get; } = [];
    public List<Item> Items { get; } = [];
}

/// <summary>
/// The way back. A temple that has grown far enough can call the dead by their name, if their friends carry them home and pay for it.
/// It does not always work, it is harder every time, and it costs a part of what they were.
/// </summary>
public sealed partial class World
{
    public List<Vigil> Vigils { get; } = [];
    public int CarriedToTown { get; private set; }
    public int CalledBack { get; private set; }
    public int NotAnswered { get; private set; }
    public int NotPaid { get; private set; }

    /// <summary>The house where the dead can be called, and how well it can do it: 0 to 1. The better one, if there are two.</summary>
    public (Building House, double Chance)? HouseOfReturns => Town?.Buildings.Where(b => b.State == BuildingState.Standing && !Burning(b)).Select(b => (House: b, Chance: StageOf(DefOf(b), b)?.Returns ?? 0))
        .Where(x => x.Chance > 0).OrderByDescending(x => x.Chance).Select(x => ((Building, double)?)x).FirstOrDefault();

    /// <summary>What it costs. Two temples in one town are good for the dead: it becomes cheaper.</summary>
    public double PriceOfReturn(Creature c)
    {
        int houses = Town?.Buildings.Count(b => b.State == BuildingState.Standing && StageOf(DefOf(b), b)?.Returns > 0) ?? 0;
        return Math.Round((70 + 45 * (c.Person?.Rank ?? 0) + 4 * c.TotalLevel) * (1 + 0.6 * c.TimesReturned) * (houses > 1 ? 0.7 : 1) * LawFactor("return_price") / 5) * 5;
    }

    // ---- The way home ----

    /// <summary>A companion has fallen, and somebody is left who can carry.</summary>
    private void LeaveNobody(Party party, Creature dead)
    {
        if (HouseOfReturns == null && !Rng.Chance(0.3)) return;
        if (dead.Mask == null && !InTown(dead)) party.LeftBehind.Add(dead);
    }

    /// <summary>True if it is busy with picking up somebody who did not get up again.</summary>
    private bool TakeUp(Creature c, Party party)
    {
        if (party.LeftBehind.Count == 0) return false;
        for (int i = party.LeftBehind.Count - 1; i >= 0; i--)
        {
            var dead = party.LeftBehind[i];
            if (Corpses.Find(k => k.Body == dead) is not { } body || body.Energy < 0.5 || dead.Alive) { party.LeftBehind.RemoveAt(i); continue; }
            if (FloorOf(body.Y) != FloorOf(c.Y) || party.Carries.Exists(b => b.By == c) || c.Hp < c.MaxHp * 0.25) continue;
            if (Dist(c.X, c.Y, body.X, body.Y) > 30) continue;
            if (Dist(c.X, c.Y, body.X, body.Y) > 1)
            {
                if (c.Goal == Goal.Travel && c.Path is { Count: > 0 } && c.Path[0] == body.Y * W + body.X || TravelTo(c, body.X, body.Y, 6000)) return true;
                continue;
            }
            party.LeftBehind.RemoveAt(i);
            var bearing = new Bearing { Who = dead, By = c };
            bearing.Items.AddRange(body.Items);
            body.Items.Clear();
            foreach (var (id, n) in body.Bag) c.Bag[id] = c.Bag.GetValueOrDefault(id) + n;
            body.Bag.Clear();
            Corpses.Remove(body);
            _corpsesByFloor[FloorOf(body.Y)].Remove(body);
            body.Energy = 0;
            party.Carries.Add(bearing);
            c.Person!.Carried++;
            CarriedToTown++;
            c.Log(TickCount, Pun([$"Has put {dead.Name} over the shoulder. \"You are coming with us\"", $"Carries {dead.Name}. Nobody has asked whether it is too far", $"Will not leave {dead.Name} down here"]));
            if (Town!.Quests.Find(q => q.Kind == QuestKind.Recover && q.Wanted == dead) is { } asked) { Town.Quests.Remove(asked); if (asked.TakenBy != null) asked.TakenBy.Quest = null; }
            TurnBack(party, $"they carry {dead.Name}");
            return true;
        }
        return false;
    }

    /// <summary>Whoever carried somebody is dead or lost. What they carried lies there again.</summary>
    private void PutDown(Party party, Creature bearer)
    {
        foreach (var b in party.Carries.Where(b => b.By == bearer).ToList())
        {
            party.Carries.Remove(b);
            double left = b.Who.Species.BodyEnergy * b.Who.Genes.Size * b.Who.Maturity;
            var body = new Corpse { X = bearer.X, Y = bearer.Y, Body = b.Who, Energy = left, FullEnergy = left, SmellTick = TickCount + (long)(Def.SmellDays * Def.TicksPerDay), RotTick = TickCount + (long)(Def.CorpseDays * Def.TicksPerDay) };
            body.Items.AddRange(b.Items);
            Corpses.Add(body);
            _corpsesByFloor[FloorOf(body.Y)].Add(body);
            if (party.Members.Count > 0) party.LeftBehind.Add(b.Who);
        }
    }

    /// <summary>Called for everybody of a party who comes home.</summary>
    private void BringsHome(Party party, Creature c)
    {
        foreach (var b in party.Carries.Where(b => b.By == c).ToList())
        {
            party.Carries.Remove(b);
            LieDown(b.Who, b.Items, c);
        }
    }

    private void LieDown(Creature dead, List<Item> items, Creature by)
    {
        var t = Town!;
        if (HouseOfReturns is not { } house)
        {
            by.Log(TickCount, $"Has brought {dead.Name} home. They lie in {t.Name} now, and not down there");
            HandDown(items, by);
            return;
        }
        var v = new Vigil { Who = dead, Since = TickCount, Price = PriceOfReturn(dead) };
        v.Items.AddRange(items);
        Vigils.Add(v);
        // Those who have thought of it before have a name in the book, and a purse under it.
        if (dead.Person!.PaidAhead > 0) { v.Paid += dead.Person.PaidAhead; v.Givers.Add((dead.Id, dead.Name, dead.Person.PaidAhead)); dead.Person.PaidAhead = 0; }
        if (dead.Person.Gold > 0) { double own = Math.Min(dead.Person.Gold, v.Price - v.Paid); if (own > 0) { dead.Person.Gold -= own; v.Paid += own; v.Givers.Add((dead.Id, dead.Name, own)); } }
        Record(News("vigil", 3, Importance.Normal, Importance.Minor), $"{by.Name} has carried {dead.FullName} up all the stairs and has laid them down in {TheHouse(house.House)}. To call them back costs {v.Price:0} gold", by);
    }

    private string TheHouse(Building b) => DefOf(b) is { } def ? TheHall(def, b.Stage) : "the temple";

    /// <summary>What nobody will come back for goes to those who carried it.</summary>
    private void HandDown(List<Item> items, Creature to)
    {
        foreach (var i in items)
            if (to is { Alive: true, Person: { } p } && p.Spares.Count < 8) p.Spares.Add(i); else Town!.Shop.Add(i);
    }

    // ---- In the temple ----

    /// <summary>How much somebody would give to see them again: 0 nothing, 1 everything.</summary>
    private double WouldGive(Creature c, Creature dead)
    {
        var p = c.Person!;
        double love = p.Spouse == dead || c.MotherId == dead.Id || c.FatherId == dead.Id || dead.MotherId == c.Id || dead.FatherId == c.Id ? 1 : 0;
        if (c.Memories.Find(m => m.Id == dead.Id) is { } m) love = Math.Max(love, m.Feeling >= 0.08 ? 0.25 + m.Feeling : m.Feeling);
        if (_lives.GetValueOrDefault(c.Id)?.Friend == dead.Id) love = Math.Max(love, 0.8);
        return Math.Clamp(love, 0, 1);
    }

    private void VigilDay(Town t)
    {
        PayAhead(t);
        if (Vigils.Count == 0) return;
        var house = HouseOfReturns;
        foreach (var v in Vigils.ToList())
        {
            if (v.Who.Alive) { Vigils.Remove(v); continue; }
            double days = (TickCount - v.Since) / (double)Def.TicksPerDay;
            if (house == null) { if (days > 6) GiveUp(t, v, $"There is nobody left in {t.Name} who could call {v.Who.Name}"); continue; }
            foreach (var c in Creatures.Concat(t.Folk).Where(c => c.Alive && c.Adult && c.Person is { Gold: > 8 } && InTown(c)).ToList())
            {
                if (v.Paid >= v.Price) break;
                double love = WouldGive(c, v.Who);
                if (love < 0.2 || !Rng.Chance(0.35 + 0.5 * love)) continue;
                double gold = Math.Ceiling(Math.Min(v.Price - v.Paid, (c.Person!.Gold - 5) * Math.Min(0.85, 0.25 + 0.6 * love)));
                if (gold < 1) continue;
                c.Person.Gold -= gold;
                v.Paid += gold;
                int at = v.Givers.FindIndex(g => g.Id == c.Id);
                if (at < 0) v.Givers.Add((c.Id, c.Name, gold)); else v.Givers[at] = (c.Id, c.Name, v.Givers[at].Gold + gold);
                c.Log(TickCount, gold > 60 ? $"Has put {gold:0} gold on the altar for {v.Who.Name}. It was meant for something else" : $"Has given {gold:0} gold, so that {v.Who.Name} may come back");
            }
            // The town does not let go of its great names either.
            if (v.Paid < v.Price && v.Who.Person!.Rank >= 4 && t.Chest > 150) { double help = Math.Min(v.Price - v.Paid, t.Chest * 0.3); t.Chest -= help; v.Paid += help; v.Givers.Add((0, t.Name, help)); }
            if (v.Paid >= v.Price - 0.5) Call(t, v, house.Value.House, house.Value.Chance, days);
            else if (days > 12) GiveUp(t, v, v.Paid > 0 ? $"{v.Paid:0} of {v.Price:0} gold were on the altar for {v.Who.FullName}. It was not enough, and they have been buried" : $"Nobody has come to the temple for {v.Who.FullName}. They have been buried, by people who did not know them");
        }
    }

    /// <summary>Some think of it before they go down.</summary>
    private void PayAhead(Town t)
    {
        if (HouseOfReturns == null) return;
        foreach (var c in Creatures)
        {
            if (c.Person is not { Job: "", Party: null, Rank: >= 2 } p || !c.Alive || p.PaidAhead > 0 || !InTown(c)) continue;
            double price = PriceOfReturn(c);
            if (p.Gold < price * 1.8 || !Rng.Chance(0.04 + 0.08 * (1 - c.Personality.Bravery))) continue;
            p.Gold -= price;
            p.PaidAhead = price;
            c.Log(TickCount, $"Has left {price:0} gold at the temple, just in case. The priest has written the name into a book, in ink");
        }
    }

    private void GiveUp(Town t, Vigil v, string text)
    {
        Vigils.Remove(v);
        NotPaid++;
        foreach (var (id, _, gold) in v.Givers) if (FindCreature(id)?.Person is { } p) p.Gold += gold; else t.Gold += gold;
        var heir = v.Givers.OrderByDescending(g => g.Gold).Select(g => FindCreature(g.Id)).FirstOrDefault(c => c is { Alive: true, Person: not null });
        if (heir != null) HandDown(v.Items, heir); else t.Shop.AddRange(v.Items);
        Record(News("not paid", 2, Importance.Normal, Importance.Minor), text);
    }

    private void Call(Town t, Vigil v, Building house, double chance, double days)
    {
        Vigils.Remove(v);
        var (c, def) = (v.Who, DefOf(house)!);
        var priest = PeopleOf(def).FirstOrDefault(InTown) ?? Creatures.Find(o => o.Alive && o.Person?.Job == "priest");
        string by = priest?.Name ?? "Somebody in a white coat";
        t.Gold += v.Price * 0.5;                                            // the other half were candles
        var friends = v.Givers.Where(g => g.Id != c.Id && g.Id != 0).OrderByDescending(g => g.Gold).ToList();
        string who = friends.Count == 0 ? "" : And(friends.Take(3).Select(g => g.Name).ToList());
        if (!Rng.Chance(Math.Clamp(chance - 0.14 * c.TimesReturned - 0.015 * days, 0.08, 0.95)))
        {
            NotAnswered++;
            t.Shop.AddRange(v.Items);
            foreach (var g in friends) if (FindCreature(g.Id) is { Alive: true } f) f.Log(TickCount, $"Stood in the temple all night. {c.Name} has not answered");
            Record(News("no answer", 3, Importance.Major, Importance.Normal), Pun([
                $"{by} has called {c.FullName} three times. After the third time all the candles went out, and that was the answer",
                $"{c.FullName} has been called and has not come. {by} says that somebody was there and listened, and then went on",
                $"The gold for {c.FullName} is gone, and so is {c.Name}. {(who != "" ? $"{who} stayed until the morning" : "The doors stood open until the morning")}"]), priest);
            return;
        }
        int slept = Math.Max(1, (int)Math.Round((TickCount - c.DeathTick) / (double)Def.TicksPerDay));
        var bed = new Corpse { X = house.DoorX, Y = house.DoorY - 1, Body = c, Energy = 1, FullEnergy = 1 };
        bed.Items.AddRange(v.Items);
        StandUp(bed);
        CalledBack++;
        c.TimesReturned++;
        // It costs a part of what they were.
        int lost = Math.Min(c.Level - 1, 1 + Rng.Next(2) + c.TimesReturned / 2);
        c.Level -= lost;
        c.Xp = 0;
        c.SkillsChanged();
        (c.Hp, c.Mp) = (c.MaxHp * 0.5, c.MaxMp * 0.3);
        c.Person!.RestUntil = TickCount + 6L * Def.TicksPerDay;
        c.Person.BadTrips = 0;
        t.Graves.RemoveAll(g => g.Who == c.Id);
        t.Mourned.RemoveAll(g => g.Who == c.Id);
        t.Legends.RemoveAll(g => g.Who == c.Id);
        MakeNotable(c, "was called back from the dead");
        if (c.Title == "" && c.TimesReturned >= 3) c.Title = "Who Keeps Coming Back";
        c.Log(TickCount, Pun([
            $"Was dead for {HowMany(slept, "day")}. Remembers a desk, a very long queue, and somebody who said: \"Oh. You are not finished\"",
            $"Was dead for {HowMany(slept, "day")}, and says that it was quiet, and that there was no soup",
            $"Was dead for {HowMany(slept, "day")}. Somebody there offered another world with better weather. Said no, because of the people here",
            $"Came back after {HowMany(slept, "day")}, and first of all asked who was feeding the cat"]) + (lost > 0 ? $". {HowMany(lost, "level")} stayed there" : ""));
        foreach (var g in friends)
            if (FindCreature(g.Id) is { Alive: true } f)
            {
                Remember(c, f, 0.5, Cause.Saved, "death");
                Remember(f, c, 0.25, Cause.Comrade);
                f.Log(TickCount, $"{c.Name} has opened their eyes. It was worth every coin");
            }
        Record(CalledBack == 1 ? Importance.Historic : News("called back", 6), CalledBack == 1
            ? $"{c.FullName} was dead, and is not any more. {by} has called them in {TheHall(def, house.Stage)} of {t.Name}{(who != "" ? $", and {who} paid for it" : "")}. It is the first time that anybody has come back up that road"
            : Pun([
                $"{c.FullName} has been called back in {TheHall(def, house.Stage)}{(who != "" ? $". {who} paid {v.Price:0} gold for it, and would do it again" : "")}",
                $"{by} has called {c.FullName}, and after {HowMany(slept, "day")} they sat up and asked what day it was",
                $"The stone of {c.FullName} has been taken away again. {c.Name} has asked whether they may keep it"]), c);
        TownChanged();
    }

    private static string HowMany(int n, string what) => $"{(n == 1 ? "a" : Number(n))} {what}{(n == 1 ? "" : "s")}";
}
