namespace IsekaiSim;

/// <summary>How adventurers live: errands in town, parties, and the way down and back.</summary>
public sealed partial class World
{
    private void ThinkPerson(Creature c, Creature? danger, Creature? prey, Creature? wounded)
    {
        var p = c.Person!;
        if (p.Job != "") { ThinkTownsfolk(c, p); return; }
        if (InTown(c))
        {
            if (p.Party is { State: PartyState.Returning } home) ArriveHome(c, home);
            if (p.Party == null) { ThinkInTown(c, p); return; }
        }
        else if (Core != null)
        {
            // Living visitors feed the dungeon.
            double leak = Def.Core!.LeakPerVisitor * ThinkInterval / Def.TicksPerDay;
            Earn(leak);
            ManaFromVisitors += leak;
        }
        if (c.Pack.Count > 0) ReachIntoPack(c, danger ?? c.Target ?? prey);
        if (p.Wounded && !InTown(c)) { LimpHome(c); return; }
        if (c.Trade != null && danger == null && !InTown(c) && TickCount - c.LastHurt > 60 && WorkInTheField(c)) return;
        ThinkInDungeon(c, p, danger, prey, wounded);
    }

    private void ThinkTownsfolk(Creature c, PersonInfo p)
    {
        (c.Energy, c.Feeding) = (c.MaxEnergy, false);
        if (Town is { Plan: not null } t && InTown(c))
        {
            if (c.Goal == Goal.Fight && c.Target is { Alive: true }) return;
            c.Path = null;
            FolkThink(t, c);
            FolkMove(t, c);
            if (c.Goal is not (Goal.Rest or Goal.Work or Goal.Idle)) c.Goal = Goal.Idle;
            return;
        }
        if (Dist(c.X, c.Y, p.PostX, p.PostY) > 1) { TravelTo(c, p.PostX, p.PostY, 6000); return; }
        if (c.Goal is not (Goal.Rest or Goal.Work)) SetGoal(c, Goal.Rest);
        if (Rng.Chance(0.02)) SetGoal(c, c.Goal == Goal.Rest ? Goal.Work : Goal.Rest);
    }

    /// <summary>Starts walking unless already on the way there.</summary>
    private bool TravelTo(Creature c, int x, int y, int limit)
    {
        if (c.SealedUntil > 0) return false; // the door is shut
        if (c.Goal == Goal.Travel && c.Path is { Count: > 0 } && c.Path[0] == y * W + x) return true;
        // The long way home has no limit: from the twelfth floor it leads past more ground than any fixed number allows.
        if (FindPath(c.X, c.Y, x, y, limit >= 40000 ? int.MaxValue : Roomy(limit)) is not { Count: > 0 } way) return false;
        SetGoal(c, Goal.Travel);
        c.Path = way;
        return true;
    }

    // ---- In town ----

    private void ThinkInTown(Creature c, PersonInfo p)
    {
        if (TickCount < p.BusyUntil) { if (c.Goal != Goal.Rest) SetGoal(c, Goal.Rest); return; }
        if (p.Errand == Errand.None) p.Errand = NextErrand(c, p);
        string kind = p.Errand switch { Errand.Rest => c.Hp < c.MaxHp * 0.4 || p.Wounded ? "temple" : "inn", Errand.Sell or Errand.Shop => "market", Errand.Repair => "smithy", Errand.Enchant => "enchanter", _ => "guild" };
        if (p.Errand == Errand.Guild && TickCount < p.RestUntil) { (p.Errand, p.SignedUp) = (Errand.None, false); SpendTime(c, p); return; }
        if (p.Errand != Errand.Guild) p.SignedUp = false;
        else if (p.SignedUp)
        {
            // Nobody sets out in the dead of night. Until a party leaves, everyone does what they like.
            if (Hour >= 4) FormParty(c);
            if (p.Party != null) return;
            if (NeedsNothing(c, p)) SpendTime(c, p); else (p.Errand, p.SignedUp) = (Errand.None, false);
            return;
        }
        if (Town!.Buildings.Find(b => b.Kind == kind) is not { } b) { p.Errand = Errand.None; Wander(c); return; }
        bool inside = c.X > b.X && c.X < b.X + b.W - 1 && c.Y > b.Y && c.Y < b.Y + b.H - 1;
        if (!inside)
        {
            if (c.Goal == Goal.Travel && c.Path is { Count: > 0 }) return;
            int x = Rng.Between(b.X + 1, b.X + b.W - 2), y = Rng.Between(b.Y + 2, b.Y + b.H - 2);
            if (!(Town.Plan != null ? WalkTo(c, (b.DoorY - 1) * W + b.DoorX, y * W + x) : TravelTo(c, x, y, 8000))) Wander(c);
            return;
        }
        switch (p.Errand)
        {
            // Whoever has written their name into the book at the guild can be called for a party, wherever they are in town.
            case Errand.Guild: (p.SignedUp, p.StayUntil, p.Place) = (true, TickCount + 40, "guild"); return;
            case Errand.Rest:
                double price = kind == "temple" ? 8 : 3;
                if (p.Gold >= price) { p.Gold -= price; Town.Gold += price; }
                (c.Hp, c.Energy, c.Mp, c.Poison) = (c.MaxHp, c.MaxEnergy, c.MaxMp, 0);
                if (kind == "temple") PullWorm(c); else Dine(c);
                p.BusyUntil = TickCount + 150;
                if (p.Wounded) PutToBed(c, p);
                break;
            case Errand.Sell: SellAll(c); p.BusyUntil = TickCount + 30; break;
            case Errand.Repair: VisitSmith(c); Refit(Town, c); p.BusyUntil = TickCount + 60; break;
            case Errand.Shop: if (BestOffer(c) is { } item) Buy(c, item); else if (WantedProvision(c) is { } bottle) BuyProvision(c, bottle); p.BusyUntil = TickCount + 40; break;
            case Errand.Enchant:
                if (EnchantChoice(c) is { } wish)
                {
                    p.Gold -= EnchantPrice(wish);
                    Town.Gold += EnchantPrice(wish);
                    var hand = Creatures.Find(o => o.Person?.Job == "enchanter");
                    if (Enchant(wish, 0.35 + 0.02 * (hand?.Trade?.Level ?? 5), hand?.FullName ?? "the enchanter")) { Renew(c); if (hand?.Trade != null) Practise(hand, 3); }
                }
                p.BusyUntil = TickCount + 80;
                break;
        }
        p.Errand = Errand.None;
    }

    private bool NeedsNothing(Creature c, PersonInfo p) => NextErrand(c, p) == Errand.Guild;

    private Errand NextErrand(Creature c, PersonInfo p)
    {
        if (p.Wounded || c.Hp < c.MaxHp * 0.85 || c.Energy < c.MaxEnergy * 0.7 || c.Poison > 1) return Errand.Rest;
        if (c.Bag.Count > 0 || p.Spares.Count > 0 || p.Cores.Count > 0) return Errand.Sell;
        if (NeedsRepair(c)) return Errand.Repair;
        if (BestOffer(c) != null || WantedProvision(c) != null) return Errand.Shop;
        if (EnchantChoice(c) != null) return Errand.Enchant;
        return Errand.Guild;
    }

    // ---- Parties ----

    /// <summary>A party of one. Only for those who are a party by themselves.</summary>
    private Party GoAlone(Creature c, int floor)
    {
        while (floor > 1 && ClosedFor(floor)) floor--;
        var party = new Party { Name = c.Name, Started = TickCount, Leader = c, TargetFloor = floor, State = PartyState.Travelling };
        party.Members.Add(c);
        (c.Person!.Party, c.Person.Errand, c.Person.SignedUp) = (party, Errand.None, false);
        Town!.Parties.Add(party);
        Record(Importance.Minor, $"{c.FullName} goes alone to floor {floor}", c);
        return party;
    }

    /// <summary>Whoever is hungry down there cooks what has just been killed, if it is something one can eat.</summary>
    private void EatOutdoors(Creature c)
    {
        if (c.Energy > c.MaxEnergy * 0.7) return;
        foreach (var k in _corpsesByFloor[FloorOf(c.Y)])
        {
            if (k.Energy <= 2 || Dist(k.X, k.Y, c.X, c.Y) > 2 || k.Body.Species.Undead || k.Body.Species.Lineage is "people" or "construct" or "thing" or "slime" or "spirit" or "elemental") continue;
            double bite = Math.Min(k.Energy, 14);
            k.Energy -= bite;
            Eat(c, bite * 0.8);
            return;
        }
    }

    private void FormParty(Creature c)
    {
        if (!Rng.Chance(0.04)) return;
        var waiting = Creatures.Where(o => o.Alive && o.Person is { Job: "", Party: null, Errand: Errand.Guild, SignedUp: true } && InTown(o) && Math.Abs(o.Person!.Rank - c.Person!.Rank) <= 1).ToList();
        if (waiting.Count < 3 && !(waiting.Count == 2 && Rng.Chance(0.2)))
        {
            // Somebody who has outgrown everyone else does not wait for ever.
            if (c.TotalLevel >= 30 && c.Person!.SignedUp && Rng.Chance(0.15)) GoAlone(c, Math.Clamp((int)(0.6 + c.TotalLevel / 6.0 * 0.7), 1, Math.Max(1, Math.Min(Floors.Count - 1, Town!.DeepestKnown))));
            return;
        }
        int size = Math.Min(waiting.Count, Rng.Between(3, 5));
        // For those whom the guild fears it waits until the table is full.
        if (size < 5 && waiting.Count >= 5 && Town!.Quests.Exists(q => q.TakenBy == null && q.Wanted is { VictimsOfGuild: >= Feared })) size = 5;
        var party = new Party { Name = $"Party of {c.Name}", Started = TickCount, Leader = c };
        party.Members.Add(c);
        waiting.Remove(c);
        // First somebody for every role, then whoever is there.
        foreach (var role in new[] { "front", "healer", "back" })
            if (party.Members.Count < size && !party.Members.Exists(m => m.Person!.Class?.Role == role) && waiting.Find(o => o.Person!.Class?.Role == role) is { } fit) Join(fit);
        while (party.Members.Count < size && waiting.Count > 0) Join(waiting[0]);
        void Join(Creature o) { party.Members.Add(o); waiting.Remove(o); }

        party.Leader = party.Members.MaxBy(m => m.TotalLevel * 2 + m.Mind * 0.1)!;
        double level = party.Members.Average(m => m.TotalLevel);
        bool TooDangerous(int z) => z > 1 && (Town!.Danger.GetValueOrDefault(z) > 2 + level * 0.3 || TerrorOn(z, party) || ClosedFor(z));
        party.Quest = Town!.Quests.Where(q => q.TakenBy == null && MayTake(party, q) && (q.Kind == QuestKind.Bounty && Town!.Danger.GetValueOrDefault(q.Floor) <= 2 + level * 0.3 || !TooDangerous(q.Floor)) && q.Floor <= 0.6 + level / 5 + party.Leader.Personality.Bravery).OrderByDescending(q => q.Kind == QuestKind.Recover || Owes(party, q.Wanted)).ThenByDescending(q => q.Reward).ThenBy(q => q.Text, StringComparer.Ordinal).FirstOrDefault();
        if (party.Quest != null) party.Quest.TakenBy = party;
        int deepest = Math.Min(Floors.Count - 1, Town.DeepestKnown);
        // Whoever comes home with empty hands again and again dares to go deeper.
        int need = party.Members.Average(m => m.Person!.BadTrips) >= 1 && level >= 2.5 ? 1 : 0;
        if (need > 0) deepest = Math.Min(Floors.Count - 1, deepest + 1);
        party.TargetFloor = party.Quest?.Floor ?? Math.Clamp((int)(0.6 + level / 6 + party.Leader.Personality.Bravery * 0.8) + need, 1, Math.Max(1, deepest));
        if (party.Quest == null && FloorOfRevenge(party, Math.Min(deepest, party.TargetFloor + 1)) is > 0 and var old) party.TargetFloor = old;
        if (party.Quest == null && FloorOfRival(party, Math.Min(deepest, party.TargetFloor + 1)) is > 0 and var known) party.TargetFloor = known;
        while (party.Quest == null && party.TargetFloor > 1 && TooDangerous(party.TargetFloor)) party.TargetFloor--;
        party.State = PartyState.Travelling;
        foreach (var m in party.Members) { m.Person!.Party = party; (m.Person.Errand, m.Person.SignedUp) = (Errand.None, false); m.Deeds[(int)Deed.Followers] += m == party.Leader ? party.Members.Count : 0; }
        Town.Parties.Add(party);
        ShareOut(party);
        BuyMap(party);
        if (CurrentExpedition == null) SendOff(party);
        if (CurrentExpedition?.Since != TickCount) SetOutForTheFeared(party);
        BetOnReturn(party);
        Record(Importance.Minor, $"{party.Leader.FullName} leads {party.Members.Count} adventurers to floor {party.TargetFloor}{(party.Quest != null ? $". Quest: {party.Quest.Text}" : "")}", party.Leader);
    }

    private void TurnBack(Party party, string why)
    {
        if (party.State == PartyState.Returning) return;
        party.State = PartyState.Returning;
        if (Town is { } t && party.Quest is { Complete: false } q)
        {
            string kind = $"{q.Kind.ToString().ToLowerInvariant()}: {(why.EndsWith("was too strong") ? "too strong" : why.EndsWith("has fallen") ? "somebody has fallen" : why)}";
            t.Turned[kind] = t.Turned.GetValueOrDefault(kind) + 1;
        }
        party.Leader.Log(TickCount, $"Turned back: {why}");
    }

    private void ArriveHome(Creature c, Party party)
    {
        if (!InTown(c)) return;
        c.Person!.Party = null;
        party.Members.Remove(c);
        c.Person.Trips++;
        c.LastTripHome = TickCount;
        BringsHome(party, c);
        if (c == party.Leader) GreetHero(c, party.Quest is { Complete: true, Kind: QuestKind.Bounty } || party.Deepest > Town!.DeepestKnown);
        foreach (var m in party.Members) { Remember(m, c, 0.15, Cause.Comrade); Remember(c, m, 0.15, Cause.Comrade); }
        TellTheStory(c, party);
        TellTales(c, party);
        double haul = c.Bag.Sum(b => b.Value * (Content.Materials.Find(m => m.Id == b.Key)?.Value ?? 0) * Town!.PriceFactor(b.Key)) + c.Person.Cores.Sum(x => 6 + x * 5) + c.Person.Spares.Sum(i => i.Worth * 0.5);
        c.Person.BadTrips = haul + (party.Quest is { Complete: true } ? party.Quest.Reward / 3 : 0) < 6 ? c.Person.BadTrips + 1 : 0;
        // Survivors tell the guild what they saw.
        foreach (var (lineage, kills) in party.Seen) Report(Town!, lineage, kills, Math.Max(1, party.Deepest));
        party.Seen.Clear();
        if (party.Deepest > Town!.DeepestKnown)
        {
            Town.DeepestKnown = party.Deepest;
            Record(Importance.Major, $"{c.FullName} has returned from floor {party.Deepest}. Nobody has come back from so deep before", c);
        }
        if (party.Quest is { } q && q.TakenBy == party)
        {
            if (q.Kind == QuestKind.Gather) q.Done = Math.Max(q.Done, party.Members.Append(c).Sum(m => m.Bag.GetValueOrDefault(q.Target)));
            if (q.Complete)
            {
                int share = party.Members.Count + 1;
                foreach (var m in party.Members.Append(c).ToList())
                {
                    Earned(m, q.Reward * LawFactor("quest_pay") / share);
                    m.Person!.QuestsDone++;
                    GainFame(m, 3 + q.Rank * 4);
                    GainXp(m, 8 + q.Rank * 8);
                }
                Town.QuestsDone++;
                Town.Quests.Remove(q);
                Record(q.Kind == QuestKind.Bounty ? Importance.Major : Importance.Minor, $"{party.Name} has completed a quest: {q.Text}", c);
                party.Quest = null;
            }
        }
        if (party.Members.Count > 0) { if (party.Leader == c) party.Leader = party.Members[0]; return; }
        MapComesHome(party, c);
        EndParty(party);
        Town.TripsHome++;
    }

    private void EndParty(Party party)
    {
        SettleReturn(party);
        if (party.Quest != null) party.Quest.TakenBy = null;
        party.Quest = null;
        Town!.Parties.Remove(party);
    }

    private void GainFame(Creature c, double fame)
    {
        var p = c.Person!;
        p.Fame += fame;
        while (p.Rank < 6 && p.Fame >= 12 * Math.Pow(2.1, p.Rank) && c.TotalLevel >= 3 + p.Rank * 6)
        {
            p.Rank++;
            string text = $"{c.FullName} has been promoted to rank {p.RankName}";
            if (p.Rank >= 3) { MakeNotable(c, $"reached rank {p.RankName}"); Record(News($"rank {p.Rank}", 5), text, c); } else c.Log(TickCount, text);
        }
    }

    /// <summary>Called when a member of the guild dies.</summary>
    private void PersonDied(Creature c, Creature? killer)
    {
        var p = c.Person!;
        if (killer != null && killer.Person == null) killer.VictimsOfGuild++;
        if (p.Job == "") NoteLoss(killer, 1);
        Engrave(c, p.Job != "" ? $"{p.Job} of {Town?.Name}" : $"{Describe(c)}, {(InTown(c) ? "died in town" : $"fell on floor {FloorNumber(FloorOf(c.Y))}")}", fallen: p.Job == "", great: p.Rank >= 4 || p.Class is { Tier: >= 3 } || c.Title == "Corebreaker");
        LetGo(c);
        if (p.Job != "" || Town == null) return;
        Town.Fallen++;
        Digest(c);
        AskForTheBody(c);
        Town.Obituaries.Add((TickCount, c.FullName, $"{p.Class?.Name.ToLowerInvariant() ?? "adventurer"} of rank {p.RankName}", FloorNumber(FloorOf(c.Y)), p.Party is { Members.Count: > 1 } ? killer?.Species.Name ?? "" : ""));
        Town.Renown += 1 + p.Rank * 0.6 + (p.Class?.Tier ?? 1) * 0.5;
        int where = FloorNumber(FloorOf(c.Y));
        Town.Danger[where] = Town.Danger.GetValueOrDefault(where) + 1;
        if (p.Party is not { } party) return;
        if (party.Quest is { Complete: false, Kind: QuestKind.Hunt or QuestKind.Gather or QuestKind.Bounty } open) { p.Unfinished = open; p.Comrades.AddRange(party.Members.Where(m => m != c).Select(m => m.Id)); }
        party.Members.Remove(c);
        party.Lost++;
        p.Party = null;
        PutDown(party, c);
        if (party.Members.Count == 1) party.Members[0].Deeds[(int)Deed.SoleSurvivor]++;
        if (party.Members.Count == 0)
        {
            Record(News("party lost", 8), $"{party.Name} has not returned. Nobody in {Town.Name} knows what happened");
            MapComesHome(party, null);
            EndParty(party);
            return;
        }
        if (party.Leader == c) party.Leader = party.Members.MaxBy(m => m.TotalLevel)!;
        foreach (var m in party.Members) m.Log(TickCount, $"Lost {c.FullName}");
        LeaveNobody(party, c);
        TurnBack(party, $"{c.FullName} has fallen");
        if (killer != null) party.Seen[killer.Species.Lineage] = party.Seen.GetValueOrDefault(killer.Species.Lineage);
    }

    private void PersonKilled(Creature c, Creature victim)
    {
        GainFame(c, 0.1 + victim.TotalLevel * 0.06 + victim.Species.Tier * 0.8);
        if (c.Person!.Party is not { } party) return;
        party.Kills++;
        party.Seen[victim.Species.Lineage] = party.Seen.GetValueOrDefault(victim.Species.Lineage) + 1;
        if (party.Quest is not { } q) return;
        if (q.Kind == QuestKind.Hunt && q.Target == victim.Species.Lineage || q.Kind == QuestKind.Bounty && q.Wanted == victim) q.Done++;
    }

    // ---- In the dungeon ----

    private void ThinkInDungeon(Creature c, PersonInfo p, Creature? danger, Creature? prey, Creature? wounded)
    {
        var party = p.Party;
        EatOutdoors(c);
        if (party == null)
        {
            // Lost its party. The strong do not see that as a reason to go home at once.
            if (c.TotalLevel < 30 || InTown(c) || c.Hp < c.MaxHp * 0.7 || c.Energy < c.MaxEnergy * 0.6) { GoToTown(c); return; }
            party = GoAlone(c, FloorNumber(FloorOf(c.Y)));
        }
        int floor = FloorNumber(FloorOf(c.Y));
        party.Deepest = Math.Max(party.Deepest, floor);

        bool attacked = c.LastAttacker != null && TickCount - c.LastHurt < 40 && Dist(c, c.LastAttacker) <= 3;
        var enemy = danger ?? (attacked ? c.LastAttacker : null);
        if (enemy != null)
        {
            party.Seen.TryAdd(enemy.Species.Lineage, 0);
            bool hopeless = TooStrong(c, party, enemy) || c.Hp < c.MaxHp * StepsBackAt(party, enemy);
            if (hopeless)
            {
                // One look at something large is no reason to go home. They walk around it, twice.
                bool serious = c.Hp < c.MaxHp * 0.65 || attacked && c.LastAttacker == enemy && enemy.Threat > c.Threat * 3;
                if (!serious && party.LastScare != enemy.Id) { party.LastScare = enemy.Id; party.Scares++; }
                if ((serious || party.Scares > 2) && (!CameFor(party, enemy) || TooStrong(c, party, enemy))) TurnBack(party, $"{enemy.FullName} was too strong");
                if (Dist(c, enemy) <= 5) { if (c.Goal != Goal.Flee && RuleFlee(c, enemy)) return; SetGoal(c, Goal.Flee); c.Target = enemy; return; }
                if (prey == enemy) prey = null;
            }
            else { SetGoal(c, Goal.Fight); c.Target = enemy; return; }
        }
        if (PlayTheFight(c, party) || UseMagic(c, wounded)) return;

        if (c == party.Leader && party.State != PartyState.Returning) Command(party);
        if (VisitShop(c)) return;
        if (TakeUp(c, party) || FetchBody(c, party)) return;
        // Word gets around that somebody down here sells things.
        if (c == party.Leader && Shops.Count > 0 && p.Gold >= 9 && c.Goal != Goal.Fight && (c.Goal != Goal.Travel || Rng.Chance(0.1))
            // Whoever is hurt or hungry remembers the soup.
            && Rng.Chance(party.Members.Exists(m => m.Hp < m.MaxHp * 0.75 || m.Energy < m.MaxEnergy * 0.6) ? 0.25 : party.State == PartyState.Hunting ? 0.08 : 0)
            && Shops.Find(s => s.Keeper.Alive && FloorOf(s.Y) == FloorOf(c.Y) && Dist(s.X, s.Y, c.X, c.Y) is > 4 and < 70) is { } stall && TravelTo(c, stall.X, stall.Y, 20000)) return;
        // To where the prisoner is held.
        if (party.Quest is { Kind: QuestKind.Rescue, Complete: false, Wanted: { Alive: true } held } && party.State == PartyState.Hunting && FloorOf(held.Y) == FloorOf(c.Y) && Dist(c, held) > 1)
        { if (c.Goal == Goal.Travel && c.Path is { Count: > 0 } && c.Path[0] == held.Y * W + held.X || TravelTo(c, held.X, held.Y, 20000)) return; }
        if (party.State == PartyState.Returning) { GoToTown(c); return; }
        if (c.Goal is Goal.Loot or Goal.Harvest or Goal.TakeCore) return;
        if (prey != null && party.State == PartyState.Hunting || prey != null && Dist(c, prey) <= 3) { SetGoal(c, Goal.Hunt); c.Target = prey; return; }
        if (party.Quest is { Kind: QuestKind.Conquest } conquest && Core != null && FloorOf(c.Y) == FloorOf(Core.Y))
        {
            conquest.Wanted = Core.Guardian;
            if (c.Goal == Goal.StrikeCore) return;
            if (!CoreIsGuarded && FindPath(c.X, c.Y, Core.X, Core.Y, Roomy(20000)) is { } toCore) { SetGoal(c, Goal.StrikeCore); c.Path = toCore; return; }
            if (CoreIsGuarded && c == party.Leader && Dist(c.X, c.Y, Core.X, Core.Y) > 8) { TravelTo(c, Core.X, Core.Y, 20000); return; }
        }
        if (_books.Count > 0 && ChaseBook(c)) return;
        if (SeekHarvest(c) || SeekLoot(c)) return;

        if (c != party.Leader)
        {
            var leader = party.Leader;
            if (FloorOf(leader.Y) == FloorOf(c.Y) && Dist(c, leader) <= 3) { if (c.Goal != Goal.Rest) SetGoal(c, Goal.Rest); return; }
            if (c.Goal == Goal.Travel && c.Path is { Count: > 3 } && !Rng.Chance(0.15)) return;
            TravelTo(c, leader.X, leader.Y, 40000);
            return;
        }
        // The leader waits for those who fall behind.
        if (party.Members.Exists(m => m != c && (FloorOf(m.Y) != FloorOf(c.Y) || Dist(m, c) > 9)) && (InTown(c) || Rng.Chance(0.9))) { if (c.Goal != Goal.Rest) SetGoal(c, Goal.Rest); return; }
        if (c.Goal == Goal.Travel && c.Path is { Count: > 0 }) return;
        if (FollowMap(c, party, floor)) return;
        if (floor != party.TargetFloor)
        {
            // A step instead of a journey, if there is a waystone near the goal. The others stand close by, see above.
            if (party.State == PartyState.Travelling && FloorOf(c.Y) == FirstDungeonFloor && WaystoneFor(party.TargetFloor + FirstDungeonFloor - 1) is >= 0 and var stone)
            {
                foreach (var m in party.Members.ToList()) if (FloorOf(m.Y) == FirstDungeonFloor) StepThrough(m, stone);
                return;
            }
            // One staircase after the other.
            int here = FloorOf(c.Y), step = party.TargetFloor > floor ? 1 : -1;
            var stairs = StairTiles.Where(t => FloorOf(t / W) == here && FloorOf(StairsTo(t) / W) == here + step).ToList();
            if (stairs.Count == 0) { TurnBack(party, "there was no way further"); return; }
            int goal = StairsTo(stairs.MinBy(t => Dist(t % W, t / W, c.X, c.Y)));
            TravelTo(c, goal % W, goal / W, 40000);
            return;
        }
        if (SearchForChild(c, party) || SeekQuest(c, party)) return;
        if (Rng.Chance(0.12)) { int tile = RandomOpen(FloorOf(c.Y)); if (!NearNest(tile)) TravelTo(c, tile % W, tile / W, 12000); }
        else if (Rng.Chance(0.3)) Wander(c);
    }

    /// <summary>Now and then the leader looks at the state of the party.</summary>
    private void Command(Party party)
    {
        if (!Rng.Chance(0.2)) return;
        int floor = FloorNumber(FloorOf(party.Leader.Y));
        if (party.State == PartyState.Travelling && floor == party.TargetFloor)
        {
            party.State = PartyState.Hunting;
            party.HuntUntil = TickCount + (long)(Rng.Range(1.5, 3.5) * Def.TicksPerDay);
            if (party.Quest is { Kind: QuestKind.Explore } q) q.Done = 1;
            if (party.Quest is { Kind: QuestKind.Hunt or QuestKind.Gather or QuestKind.Bounty }) party.HuntUntil += (long)(1.5 * Def.TicksPerDay); // whoever has a list does not go home after the first corner
            if (party.Quest is { Kind: QuestKind.Conquest }) party.HuntUntil += 2L * Def.TicksPerDay;
        }
        double health = party.Members.Average(m => m.Hp / m.MaxHp);
        // Who came for one enemy does not go home because of a few scratches.
        bool grim = party.Quest is { Kind: QuestKind.Bounty, Complete: false, Wanted: { Alive: true } w } && Dist(party.Leader, w) <= 12;
        if (health < (grim ? 0.3 : 0.72) || !grim && party.Members.Exists(m => m.Hp < m.MaxHp * 0.4)) TurnBack(party, "too many wounds");
        else if (party.Members.Exists(m => m.Energy < m.MaxEnergy * 0.35)) TurnBack(party, "the food was running out");
        else if (party.Members.Average(m => BagSpace(m)) < 5) TurnBack(party, "the bags were full");
        else if (party.State == PartyState.Hunting && TickCount > party.HuntUntil) 
        {
            // Almost done is not done. One more day.
            if (party.Quest is { Complete: false, Kind: QuestKind.Hunt or QuestKind.Gather or QuestKind.Bounty } open && !party.Longer && (open.Done * 2 >= open.Needed || open.Kind == QuestKind.Gather && party.Members.Sum(m => m.Bag.GetValueOrDefault(open.Target)) * 2 >= open.Needed || open.Wanted is { Alive: true } near && FloorOf(near.Y) == FloorOf(party.Leader.Y)))
            {
                (party.Longer, party.HuntUntil) = (true, TickCount + (long)(1.5 * Def.TicksPerDay));
                party.Leader.Log(TickCount, "Has talked the others into one more day");
            }
            else TurnBack(party, "the time was up");
        }
        else if (party.Quest is { Complete: true, Kind: not QuestKind.Explore } && Rng.Chance(0.1)) TurnBack(party, "the quest was done");
        else if (party.Members.Exists(m => m.Equipped(ItemSlot.Weapon) is not { Condition: > 0 }) && Rng.Chance(0.2)) TurnBack(party, "a weapon broke");
    }

    /// <summary>Sensible people keep away from ant nests, unless a quest leads there.</summary>
    private bool NearNest(int tile)
    {
        foreach (var k in Colonies) if (!k.Ended && Home(k)[tile] < 22) return true;
        return false;
    }

    private void GoToTown(Creature c)
    {
        if (c.Goal == Goal.Travel && c.Path is { Count: > 0 } && c.Path[0] / W < FloorHeight) return;
        int way = StairTiles.Find(t => t / W < FloorHeight);
        if (Waystones.Count > 0 && FloorOf(c.Y) > FirstDungeonFloor && WaystoneFor(FloorOf(c.Y)) is >= 0 and var stone)
        {
            if (Dist(c.X, c.Y, stone % W, stone / W) <= 1 && FloorOf(c.Y) == FloorOf(stone / W)) { StepThrough(c, StairsTo(way)); return; }
            if (c.Goal == Goal.Travel && c.Path is { Count: > 0 } && c.Path[0] == stone || Rng.Chance(0.3) && TravelTo(c, stone % W, stone / W, 60000)) return;
        }
        if (!Rng.Chance(0.3) || !TravelTo(c, way % W, way / W, 60000)) { if (c.Goal is not (Goal.Travel or Goal.Rest)) SetGoal(c, Goal.Rest); }
    }

    /// <summary>The leader reads tracks. They go where that is what they have come for, and not where the next noise is.</summary>
    private bool SeekQuest(Creature c, Party party)
    {
        if (party.Quest is not { Complete: false } q || !Rng.Chance(0.3)) return false;
        int floor = FloorOf(c.Y);
        Creature? goal = null;
        switch (q.Kind)
        {
            case QuestKind.Bounty:
                if (q.Wanted is not { Alive: true } w || w.SealedUntil > 0) return false;
                if (FloorOf(w.Y) == floor) { goal = w; break; }
                // It has moved. One floor further is still worth the way, if somebody has been there before.
                int there = FloorNumber(FloorOf(w.Y));
                if (Math.Abs(there - party.TargetFloor) == 1 && there >= 1 && there <= Town!.DeepestKnown && !ClosedFor(there)) { party.TargetFloor = there; party.State = PartyState.Travelling; }
                return false;
            case QuestKind.Hunt:
            case QuestKind.Gather:
                double near = 70;
                foreach (var o in Creatures)
                {
                    if (!o.Alive || o.Hidden || o.Person != null || FloorOf(o.Y) != floor || !(q.Kind == QuestKind.Hunt ? o.Species.Lineage == q.Target : o.Species.Drops.ContainsKey(q.Target)) || Town!.Protected.ContainsKey(o.Species.Lineage) || o.Bond is Bond.Tamed or Bond.Summoned or Bond.Contracted) continue;
                    double d = Dist(c, o) + (o.Colony != null ? 25 : 0);
                    if (d < near && !TooStrong(c, party, o)) (goal, near) = (o, d);
                }
                break;
        }
        return goal != null && Dist(c, goal) > 2 && !(NearNest(goal.Y * W + goal.X) && q.Kind != QuestKind.Bounty) && TravelTo(c, goal.X, goal.Y, 20000);
    }

    /// <summary>Looks for a fresh body that still has something to give.</summary>
    private bool SeekHarvest(Creature c)
    {
        if (BagSpace(c) <= 0) return false;
        Corpse? best = null;
        int near = c.Sight + 1;
        foreach (var k in _corpsesByFloor[FloorOf(c.Y)])
        {
            if (k.Harvested && k.Core <= 0 && k.Items.Count == 0 && k.Bag.Count == 0) continue;
            int d = Dist(c.X, c.Y, k.X, k.Y);
            if (d < near && k.Body.Person == null | k.Items.Count > 0 && CanSee(c.X, c.Y, k.X, k.Y)) (best, near) = (k, d);
        }
        if (best == null) return false;
        SetGoal(c, Goal.Harvest);
        c.TargetCorpse = best;
        c.GoalUntil = TickCount + 200;
        return true;
    }

    private void HarvestStep(Creature c)
    {
        if (c.TargetCorpse is not { } k || TickCount > c.GoalUntil || !Corpses.Contains(k)) { c.Goal = Goal.Idle; return; }
        if (Dist(c.X, c.Y, k.X, k.Y) > 1) { StepTowards(c, k.X, k.Y); return; }
        c.Goal = Goal.Idle;
        Harvest(c, k);
        k.Harvested = true;
        if (k.Core > 0) { c.Person!.Cores.Add(k.Core); k.Core = 0; }
        LootCorpse(c, k);
        while (k.Items.Count > 0 && c.Person!.Spares.Count < 6) { c.Person.Spares.Add(k.Items[^1]); k.Items.RemoveAt(k.Items.Count - 1); }
        if (k.Items.Count > 0) DropItems(k);
    }

    /// <summary>True if somebody has earned the offer of this class.</summary>
    public static bool ClassFits(Creature c, ClassDef k)
    {
        if (c.Person == null || c.Person.Rank < k.MinRank) return false;
        if (k.Wields != "" && c.Equipped(ItemSlot.Weapon)?.Def.Kind != k.Wields) return false;
        if (k.Attuned != "" && (c.Attunement == null || k.Attuned != "any" && k.Attuned != c.Attunement.Id)) return false;
        foreach (var (deed, amount) in k.Deeds) if (c.Deeds[(int)deed] < amount) return false;
        return KnowsAll(c, k.NeedsSkills);
    }

    /// <summary>
    /// Whoever has mastered a class can advance to one of the next tier. Rare classes are only offered to those who have
    /// earned them. Like an evolution, this starts the level again, keeps all attributes and raises the level cap.
    /// </summary>
    private void ConsiderPromotion(Creature c)
    {
        if (c.Person?.Class is not { } old || old.Options.Count == 0 || c.Level < old.LevelCap || !InTown(c)) return;
        ClassDef? chosen = null;
        double total = 0;
        foreach (var k in old.Options)
        {
            if (!ClassFits(c, k)) continue;
            double weight = Math.Pow(2.5, (int)k.Rarity); // nobody turns down a legend
            total += weight;
            if (Rng.Chance(weight / total)) chosen = k;
        }
        if (chosen == null) return;
        Advance(c, chosen);
        ClassStats[chosen.Id] = ClassStats.GetValueOrDefault(chosen.Id) + 1;
        MakeNotable(c, $"became {A(chosen.Name.ToLowerInvariant())}");
        Record(chosen.Tier >= 3 ? Importance.Major : Importance.Normal, $"{c.FullName} has advanced from {old.Name} to {chosen.Name}, a class of tier {chosen.Tier}{(chosen.Rarity >= Rarity.Epic ? $" ({chosen.Rarity.ToString().ToLowerInvariant()})" : "")}", c);
    }

    /// <summary>The change itself, without any announcement.</summary>
    private void Advance(Creature c, ClassDef chosen)
    {
        c.KeepAttributes(Def.EvolutionKeeps);
        c.Person!.Mastered.Add(c.Person.Class!);
        c.Person.Class = chosen;
        c.LevelCap = Math.Max(c.LevelCap + 5, chosen.LevelCap);
        c.Level = 1;
        c.Xp = 0;
        if (chosen.Tier == 5) FirstEver(c, "fifth_tier");
        foreach (var id in chosen.Skills) if (Content.Skills.Find(s => s.Id == id) is { } def) Give(c, def, SkillSource.Taught, 1 + chosen.Tier);
        // What the new class does not use is sold.
        foreach (var item in c.Items.Where(i => !Suits(c, i.Def)).ToList()) { c.Items.Remove(item); c.Person.Spares.Add(item); }
        Renew(c);
    }
    public Dictionary<string, int> ClassStats { get; } = [];
}
