namespace IsekaiSim;

public enum RaidState { Going, Returning }

/// <summary>Clever monsters who think that the town is a dungeon.</summary>
public sealed class RaidParty
{
    public required string Name { get; init; }
    public Creature Leader { get; internal set; } = null!;
    public List<Creature> Members { get; } = [];
    /// <summary>What they want, and the kind of building where it is.</summary>
    public required string Prize { get; init; }
    public required string Place { get; init; }
    public RaidState State { get; internal set; }
    public bool HasPrize { get; internal set; }
    public int Lost { get; internal set; }
    internal int HomeTile;
    internal long Until;
}

/// <summary>A blanket on the ground, a few swords, and prices.</summary>
public sealed class MonsterShop
{
    public required Creature Keeper { get; init; }
    public int X { get; init; }
    public int Y { get; internal set; }
    public List<Item> Stock { get; } = [];
    public double Gold { get; internal set; }
    public int Sold { get; internal set; }
    public long Opened { get; init; }
}

/// <summary>Where monsters and people do something else than kill each other: raids turned around, trade, and prisoners.</summary>
public sealed partial class World
{
    // ---- The dungeon upstairs ----

    public List<RaidParty> Raids { get; } = [];
    public int RaidsDone { get; private set; }

    private static readonly (string Prize, string Place, string Item)[] Prizes =
        [("the innkeeper's soup pot", "inn", "soup_pot"), ("the hammer of the Smith, who is said to be the boss of the floor", "smithy", "smiths_hammer"), ("a treasure chest that the locals call \"cash box\"", "market", "cash_box")];

    private bool Clever(Creature c) => c.Alive && c.Adult && c.Person == null && c.Species.UsesItems && c.Mind >= 9 && !c.Species.Undead && c.Species.Lineage is not ("hollow" or "thing") && !c.IsGuardian && !c.IsKeeper && c.Master == null && c.Raid == null && c.Shop == null && c.Captor == null && c.Prisoner == null && c.Duel == null && c.EvolvingTo == null && !c.Pregnant && c.Oath == null && c.Colony == null;

    private void RaidDay()
    {
        foreach (var r in Raids.ToList()) if (r.Members.Count == 0 || TickCount > r.Until) EndRaid(r);
        if (!HasTown || Raids.Count > 0 || TickCount < 15L * Def.TicksPerDay || !Rng.Chance(0.03)) return;
        foreach (var group in Creatures.Where(c => Clever(c) && FloorNumber(FloorOf(c.Y)) <= 3 && c.Hp > c.MaxHp * 0.7).GroupBy(c => (c.Species.LineageIndex, Floor: FloorOf(c.Y))).OrderByDescending(g => g.Count()))
        {
            var leader = group.MaxBy(c => c.Mind + c.TotalLevel)!;
            var crew = group.Where(c => c != leader && Dist(c, leader) <= 30).OrderBy(c => Dist(c, leader)).Take(4).ToList();
            if (crew.Count < 2) continue;
            var (prize, place, _) = Rng.Pick(Prizes);
            if (Town!.Buildings.Find(b => b.Kind == place) == null) continue;
            var raid = new RaidParty { Name = $"{leader.Name}'s {Rng.Pick(["Brave", "Fearless", "Hungry", "Nearly", "First"])} {Number(crew.Count + 1).Capital()}", Leader = leader, Prize = prize, Place = place, HomeTile = leader.Y * W + leader.X, Until = TickCount + 4L * Def.TicksPerDay };
            foreach (var c in crew.Prepend(leader)) { raid.Members.Add(c); c.Raid = raid; c.Sneaking = true; MakeNotable(c, $"joined {raid.Name}"); }
            Raids.Add(raid);
            Record(Importance.Major, $"{raid.Name} have formed a party. They have heard of a dungeon above floor 1, full of treasure and dangerous beings. Their quest: {prize}", leader);
            return;
        }
    }

    private void ThinkRaid(Creature c)
    {
        var r = c.Raid!;
        c.Energy = Math.Max(c.Energy, c.MaxEnergy * 0.4); // they have packed food
        if (c.Hidden) LeaveBurrow(c);
        bool inTown = InTown(c);
        if (inTown && c.Sneaking && Creatures.Exists(o => o.Person != null && o.Alive && InTown(o) && Dist(o, c) <= 5) && Rng.Chance(0.035))
        {
            foreach (var m in r.Members) m.Sneaking = false;
            Record(Importance.Major, $"{r.Name} have been seen in {Town!.Name}. \"The monsters are attacking!\" shout both sides", c);
        }
        if (c.LastAttacker is { Alive: true } foe && TickCount - c.LastHurt < 40 && Dist(c, foe) <= 4 && foe.Threat < c.Threat * 1.6 && c.Hp > c.MaxHp * 0.4) { SetGoal(c, Goal.Fight); c.Target = foe; return; }
        if (r.State == RaidState.Going && r.Members.Average(m => m.Hp / m.MaxHp) < 0.5) r.State = RaidState.Returning;
        var goal = r.State == RaidState.Returning ? null : Town?.Buildings.Find(b => b.Kind == r.Place);
        int x = goal?.DoorX ?? r.HomeTile % W, y = goal?.DoorY ?? r.HomeTile / W;
        if (Dist(c.X, c.Y, x, y) <= 2)
        {
            if (r.State == RaidState.Going) { if (c == r.Leader || Rng.Chance(0.05)) TakePrize(r, c); else if (c.Goal != Goal.Rest) SetGoal(c, Goal.Rest); return; }
            if (r.Members.Count(m => Dist(m.X, m.Y, x, y) <= 6) * 2 > r.Members.Count) EndRaid(r); else if (c.Goal != Goal.Rest) SetGoal(c, Goal.Rest);
            return;
        }
        if (c.Goal == Goal.Travel && c.Path is { Count: > 0 } && c.Path[0] == y * W + x) return;
        if (!TravelTo(c, x, y, 60000)) Wander(c);
    }

    private void TakePrize(RaidParty r, Creature c)
    {
        r.HasPrize = true;
        r.State = RaidState.Returning;
        var prize = Prizes.First(p => p.Prize == r.Prize);
        if (Content.Items.Find(i => i.Id == prize.Item) is { } def)
        {
            var item = MakeItem(def, $"Taken from the {r.Place} of {Town!.Name} by {r.Name}");
            var old = c.Equipped(def.Slot);
            if (old != null) { c.Items.Remove(old); Drop(old, c.X, c.Y); }
            c.Items.Add(item);
            Renew(c);
        }
        if (r.Place == "market") Town!.Gold = Math.Max(0, Town.Gold * 0.85);
        c.Log(TickCount, $"Took {r.Prize}");
    }

    private void EndRaid(RaidParty r)
    {
        Raids.Remove(r);
        bool home = r.Members.Count > 0 && r.HasPrize;
        foreach (var m in r.Members) { (m.Raid, m.Sneaking) = (null, false); if (InTown(m)) m.Stray = true; m.Goal = Goal.Idle; if (home) { GainXp(m, 15); m.Deeds[(int)Deed.Followers] += 5; } }
        if (home)
        {
            RaidsDone++;
            r.Leader = r.Members.Contains(r.Leader) ? r.Leader : r.Members[0];
            if (r.Leader.Title == "") r.Leader.Title = "Delver of Floor Zero";
            Record(News("raid home", 2, Importance.Historic, Importance.Major), $"{r.Name} have come home with {r.Prize.Split(',')[0]}{(r.Lost > 0 ? $". {Number(r.Lost).Capital()} did not return from Floor Zero" : "")}. The tribe has never been so proud", r.Leader);
            if (Town != null) Town.Prosperity = Math.Max(0.1, Town.Prosperity - 0.03);
        }
        else if (r.Members.Count > 0) Record(Importance.Normal, $"{r.Name} have given up. The dungeon above is too dangerous", r.Members[0]);
        else Record(Importance.Major, $"{r.Name} have not come back from the dungeon above. Nobody in the tribe knows what happened");
    }

    // ---- The shop on floor three ----

    public List<MonsterShop> Shops { get; } = [];

    private void ShopDay()
    {
        foreach (var s in Shops.ToList())
        {
            if (s.Keeper.Alive) continue;
            foreach (var i in s.Stock) Drop(i, s.X, s.Y);
            Shops.Remove(s);
            Record(Importance.Major, $"The shop of {s.Keeper.Name} on {FloorText(FloorOf(s.Y))} is closed for ever. It has sold {(s.Sold == 0 ? "nothing" : TextTools.Counted(s.Sold, "thing"))}", s.Keeper);
        }
        if (!HasTown || Shops.Count >= 2 || !Rng.Chance(0.04)) return;
        // Somebody clever, not too brave, who has seen what the dead leave behind.
        var keeper = Creatures.Where(c => Clever(c) && c.Mind >= 12 && c.Personality.Bravery < 0.55 && FloorNumber(FloorOf(c.Y)) is >= 1 and <= 6 && !Shops.Exists(s => FloorOf(s.Y) == FloorOf(c.Y)) && LooseItems.Count(l => FloorOf(l.Y) == FloorOf(c.Y)) >= 2).OrderByDescending(c => c.Mind).FirstOrDefault();
        if (keeper == null) return;
        var shop = new MonsterShop { Keeper = keeper, X = keeper.X, Y = keeper.Y, Opened = TickCount };
        keeper.Shop = shop;
        if (keeper.Title == "") keeper.Title = "Merchant";
        MakeNotable(keeper, "opened a shop");
        LeaveBurrow(keeper);
        Shops.Add(shop);
        Record(Importance.Historic, $"{keeper.Name}, {A(keeper.Kind.ToLowerInvariant())}, has put a blanket on the ground of {FloorText(FloorOf(keeper.Y))} and lined up what the dead have left. It does not attack anyone. It names a price", keeper);
    }

    private void ThinkShop(Creature c)
    {
        var s = c.Shop!;
        c.Energy = Math.Max(c.Energy, c.MaxEnergy * 0.5); // customers also pay with food
        if (c.Hidden) LeaveBurrow(c);
        if (c.LastAttacker is { Alive: true } foe && TickCount - c.LastHurt < 40 && Dist(c, foe) <= 3) { SetGoal(c, Goal.Fight); c.Target = foe; return; }
        for (int i = LooseItems.Count - 1; i >= 0 && s.Stock.Count < 14; i--)
            if (Dist(c.X, c.Y, LooseItems[i].X, LooseItems[i].Y) <= 1)
            {
                s.Stock.Add(LooseItems[i].Item);
                LooseItems[i].Item.Log(TickCount, $"For sale in the shop of {c.Name}");
                LooseItems.RemoveAt(i);
            }
        if (c.Goal == Goal.Travel && c.Path is { Count: > 0 }) return;
        // Goes out for new goods now and then, otherwise it waits for customers.
        if (s.Stock.Count < 14 && Rng.Chance(0.02) && LooseItems.Where(l => FloorOf(l.Y) == FloorOf(s.Y) && Dist(s.X, s.Y, l.X, l.Y) <= 45).MinBy(l => Dist(c.X, c.Y, l.X, l.Y)) is { } find && TravelTo(c, find.X, find.Y, 12000)) return;
        if (Dist(c.X, c.Y, s.X, s.Y) > 0) { TravelTo(c, s.X, s.Y, 12000); return; }
        if (c.Goal != Goal.Rest) SetGoal(c, Goal.Rest);
    }

    /// <summary>An adventurer who comes past looks at the blanket. True if something happened.</summary>
    private bool VisitShop(Creature c)
    {
        if (Shops.Count == 0 || c.Person is not { } p) return false;
        foreach (var s in Shops)
        {
            if (Dist(c.X, c.Y, s.X, s.Y) > 5 || !s.Keeper.Alive) continue;
            // Some things had an owner whom one knew.
            foreach (var i in s.Stock)
            {
                if (i.LastOwner == "" || !c.LifeLog.Exists(l => l.Text == $"Lost {i.LastOwner}") || !Rng.Chance(0.3)) continue;
                s.Stock.Remove(i);
                if (c.Personality.Bravery > 0.6 && Rng.Chance(0.5))
                {
                    s.Stock.Add(i);
                    Remember(c, s.Keeper, -0.8, Cause.Robbed, i.LastOwner);
                    Record(Importance.Major, $"{c.FullName} has recognised something of {i.LastOwner}, {ItemWords(i)}, on the blanket of {s.Keeper.Name}, and drew their own", c);
                }
                else
                {
                    double all = Math.Min(p.Gold, ShopPrice(i));
                    p.Gold -= all; s.Gold += all; s.Sold++;
                    i.Log(TickCount, $"Bought back by {c.FullName}");
                    if (Wants(c, i)) Equip(c, i, "Bought back"); else p.Spares.Add(i);
                    Record(Importance.Major, $"{c.FullName} has recognised something of {i.LastOwner}, {ItemWords(i)}, in the shop of {s.Keeper.Name}. They paid without a word, and {s.Keeper.Name} gave half of it back", c);
                    p.Gold += all / 2; s.Gold -= all / 2;
                }
                return true;
            }
            // Bandages, and a bowl of hot moss soup. Everybody needs that down here.
            if (p.Gold >= 9 && (c.Hp < c.MaxHp * 0.75 || c.Energy < c.MaxEnergy * 0.6) && Rng.Chance(0.5))
            {
                double paid = Math.Min(p.Gold, 9 + p.Rank * 3);
                p.Gold -= paid; s.Gold += paid; s.Sold++;
                if (c.Hp < c.MaxHp * 0.3) s.Keeper.PeopleSaved++; // that one would not have made it home
                c.Hp = Math.Min(c.MaxHp, c.Hp + c.MaxHp * 0.5);
                (c.Energy, c.Poison) = (c.MaxEnergy, 0);
                c.Log(TickCount, $"Had soup and bandages in the shop of {s.Keeper.Name}, for {paid:0} gold");
                GainXp(s.Keeper, 3);
                Remember(c, s.Keeper, 0.2, Cause.Traded);
                Remember(s.Keeper, c, 0.15, Cause.Traded);
                if (s.Sold == 1) Record(Importance.Major, $"{c.FullName} is the first customer of {s.Keeper.Name}: one soup, one bandage. Neither of them can quite believe it", c);
                return true;
            }
            if (!Rng.Chance(0.35)) return false;
            var wish = s.Stock.Where(i => Wants(c, i) && ShopPrice(i) * 1.1 <= p.Gold * 0.9).MaxBy(i => i.Worth);
            if (wish == null) return false;
            double price = ShopPrice(wish) * 1.1;
            p.Gold -= price; s.Gold += price; s.Sold++;
            s.Stock.Remove(wish);
            Equip(c, wish, $"Bought in the shop of {s.Keeper.Name},");
            GainXp(s.Keeper, 4 + price * 0.1);
            Remember(c, s.Keeper, 0.2, Cause.Traded);
            if (Remember(s.Keeper, c, 0.2, Cause.Traded) is { } m && s.Sold == 1) Record(Importance.Major, $"{c.FullName} is the first customer of {s.Keeper.Name}. Neither of them can quite believe it", c);
            return true;
        }
        return false;
    }

    // ---- Alive is worth more ----

    public int Captured { get; private set; }
    public int Freed { get; private set; }

    /// <summary>The last blow does not fall. True if somebody was taken prisoner instead.</summary>
    private bool TakePrisoner(Creature a, Creature v)
    {
        if (v.Person is not { Job: "" } p || Town == null || InTown(v) || !Clever(a) || a.NearKin < 1 || v.Captor != null || a.Memories.Exists(m => m.Id == v.Id && m.Feeling <= Hatred) || !Rng.Chance(0.6)) return false;
        v.Hp = Math.Max(1, v.MaxHp * 0.15);
        v.Poison = 0;
        (v.Captor, a.Prisoner, v.CaughtTick) = (a, v, TickCount);
        (v.Target, v.LastAttacker, v.Path) = (null, null, null);
        v.Goal = Goal.Rest;
        foreach (var o in Creatures) if (o.Target == v) { o.Target = null; if (o.Goal is Goal.Fight or Goal.Hunt) o.Goal = Goal.Idle; }
        if (a.LastAttacker == v) a.LastAttacker = null;
        Captured++;
        if (p.Party is { } party)
        {
            party.Members.Remove(v);
            party.Lost++;
            p.Party = null;
            foreach (var m in party.Members) m.Log(TickCount, $"Had to leave {v.FullName} behind, alive");
            if (party.Members.Count == 0) EndParty(party);
            else { if (party.Leader == v) party.Leader = party.Members[0]; TurnBack(party, $"{v.FullName} was taken prisoner"); }
        }
        double ransom = 40 + 25 * p.Rank + 10 * v.TotalLevel;
        v.Ransom = ransom;
        MakeNotable(a, $"took {v.Name} prisoner");
        Record(News("prisoner", 2), $"{a.FullName} did not strike the last blow. {v.FullName} is a prisoner on {FloorText(FloorOf(v.Y))}, and a note has been left at the stairs: {ransom:0} gold", v);
        Town.Quests.Add(new Quest { Kind = QuestKind.Rescue, Target = v.Name, Wanted = v, Needed = 1, Floor = FloorNumber(FloorOf(v.Y)), Rank = Math.Clamp(p.Rank, 1, 4), Reward = ransom * 1.3, Expires = TickCount + 30L * Def.TicksPerDay, Text = $"Bring {v.Name} home alive from floor {FloorNumber(FloorOf(v.Y))}" });
        return true;
    }

    /// <summary>Held, fed, and bored. The guard stays close.</summary>
    private void ThinkPrisoner(Creature c)
    {
        c.Energy = Math.Max(c.Energy, c.MaxEnergy * 0.4);
        if (c.Captor is not { Alive: true }) { SetFree(c, "The guard is dead, and the door stands open"); return; }
        // Friends have come.
        if (Creatures.Find(o => o.Alive && o.Person?.Party?.Quest is { Kind: QuestKind.Rescue } q && q.Wanted == c && Dist(o, c) <= 2) is { } friend)
        {
            friend.Person!.Party!.Quest!.Done = 1;
            Remember(c, friend, 0.7, Cause.Saved, c.Captor.Name);
            c.Person!.Party = friend.Person.Party;
            friend.Person.Party.Members.Add(c);
            Record(Importance.Major, $"{friend.FullName} has found {c.FullName} and cut the ropes", c);
            SetFree(c, $"{friend.Name} cut the ropes");
            return;
        }
        if (c.Goal != Goal.Rest) SetGoal(c, Goal.Rest);
    }

    private void SetFree(Creature c, string why)
    {
        if (c.Captor != null) c.Captor.Prisoner = null;
        c.Captor = null;
        c.Goal = Goal.Idle;
        c.Log(TickCount, why);
        Freed++;
        Town?.Quests.RemoveAll(q => q.Kind == QuestKind.Rescue && q.Wanted == c && q.TakenBy == null);
    }

    private void PrisonDay()
    {
        foreach (var c in Creatures)
        {
            if (c.Captor is not { Alive: true } guard) { if (c.Captor != null) SetFree(c, "The guard is gone"); continue; }
            double days = (TickCount - c.CaughtTick) / (double)Def.TicksPerDay;
            // They have time, and they talk.
            Remember(c, guard, 0.09, Cause.Talked);
            Remember(guard, c, 0.09, Cause.Talked);
            if (Rng.Chance(0.12))
            {
                var (teacher, pupil) = Rng.Chance(0.5) ? (c, guard) : (guard, c);
                var lesson = teacher.Skills.Where(s => s.Def.Rarity <= Rarity.Rare && s.Source != SkillSource.Species && s.Def.Allowed[pupil.Species.Index] && !KnowsOrOutgrew(pupil, s.Def)).OrderByDescending(s => s.Level).FirstOrDefault();
                if (lesson != null && Give(pupil, lesson.Def, SkillSource.Taught)) { pupil.Log(TickCount, $"Learned {lesson.Def.Name} from {teacher.Name}, to pass the time"); teacher.Log(TickCount, $"Taught {pupil.Name} {lesson.Def.Name}, to pass the time"); }
            }
            bool friends = guard.Memories.Find(m => m.Id == c.Id) is { Feeling: >= Trust };
            if (days >= 3 && Town!.Gold > c.Ransom * 2 && Rng.Chance(0.12))
            {
                Town.Gold -= c.Ransom;
                Town.Quests.RemoveAll(q => q.Kind == QuestKind.Rescue && q.Wanted == c);
                Record(Importance.Major, $"{Town.Name} has paid {c.Ransom:0} gold for {c.FullName}. {guard.Name} has counted it twice and {(friends ? $"looks sad when {c.Name} leaves" : "opens the door")}", c);
                GainXp(guard, 15);
                SetFree(c, $"The guild paid {c.Ransom:0} gold");
            }
            else if (days >= 6 && friends && Rng.Chance(0.1))
            {
                guard.PeopleSaved++;
                Record(Importance.Major, $"{guard.FullName} has let {c.FullName} go, without any gold. \"The door was open,\" it says, and nobody asks further", c);
                SetFree(c, $"{guard.Name} left the door open");
            }
            else if (days >= 4 && Rng.Chance(0.03 + c.Agility * 0.0015)) { Record(Importance.Normal, $"{c.FullName} has escaped from {guard.FullName}", c); SetFree(c, "Loosened the ropes at night and ran"); }
        }
    }

    private void DealingsDay()
    {
        RaidDay();
        ShopDay();
        PrisonDay();
    }
}
