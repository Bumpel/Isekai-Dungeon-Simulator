namespace IsekaiSim;

/// <summary>A challenge for a post that the dungeon core gives: guardian of the heart, or keeper of a floor.</summary>
public sealed class Duel
{
    public required Creature Challenger { get; init; }
    public required Creature Holder { get; init; }
    /// <summary>-1 for the guardian of the core, otherwise the floor of the keeper.</summary>
    public int Post { get; init; }
    public long Started { get; init; }
    /// <summary>True once they stand face to face.</summary>
    public bool Fighting { get; internal set; }
}

public sealed partial class World
{
    public List<Duel> Duels { get; } = [];
    public int DuelsFought { get; private set; }
    /// <summary>How often a challenger has won.</summary>
    public int PostsTaken { get; private set; }
    private long _nextGuardianDuel, _nextKeeperDuel;

    /// <summary>What the post gives: food and youth from the core, room to grow, and power.</summary>
    private void TakePost(Creature c, int post)
    {
        var core = Core!;
        // One post is enough for anybody.
        foreach (var (z, k) in core.Keepers.ToList()) if (k == c && z != post) core.Keepers.Remove(z);
        if (post < 0) c.IsKeeper = false;
        c.LevelCap += 5 + 5 * core.Level;
        c.Legacy += 0.4;
        c.Biomass += 8 + 2 * core.Level;
        if (!c.Species.Undead) c.CoreSize += 3 + core.Level;
        // The core shares a little of its power: a special skill for those who have none yet.
        if (!c.Skills.Exists(s => s.Def.Rarity >= Rarity.Rare && s.Source == SkillSource.Granted))
        {
            var gifts = Content.Gifts.Where(g => g.Rarity is Rarity.Rare or Rarity.Epic && g.Allowed[c.Species.Index] && !c.Knows(g.Id)).ToList();
            if (gifts.Count > 0 && Rng.Pick(gifts) is var gift && Give(c, gift, SkillSource.Granted, 1 + core.Level)) Announce(c, gift, "received {0} from the dungeon core");
        }
        if (post < 0)
        {
            c.IsGuardian = true;
            c.LifespanTicks = long.MaxValue / 4;
            c.HomeFloor = FloorOf(core.Y);
            core.Guardian = c;
            if (c.Title == "" || c.Title.StartsWith("Keeper of") || c.Title.StartsWith("Former ")) c.Title = "Guardian";
        }
        else
        {
            c.IsKeeper = true;
            c.LifespanTicks += 200L * Def.TicksPerDay;
            core.Keepers[post] = c;
            MakeNotable(c, "was chosen by the dungeon");
            c.Title = $"Keeper of Floor {FloorNumber(post)}";
        }
        Renew(c);
        c.Hp = c.MaxHp;
        Note(c);
    }

    /// <summary>The power it has gained stays, the protection of the core does not.</summary>
    private void LosePost(Creature c)
    {
        if (c.IsGuardian) c.LifespanTicks = TickCount - c.BirthTick + (long)(c.Species.LifespanDays * 0.4 * Def.TicksPerDay);
        if (c.IsKeeper || c.IsGuardian && c.Title == "Guardian") c.Title = $"Former {(c.Title.StartsWith("Keeper of") ? "Keeper" : c.Title)}";
        (c.IsGuardian, c.IsKeeper) = (false, false);
        // The post is free, or it would have to challenge itself one day.
        if (Core != null) foreach (var (z, k) in Core.Keepers.ToList()) if (k == c) Core.Keepers.Remove(z);
        Note(c);
    }

    /// <summary>Looks for somebody who is strong and bold enough to want more.</summary>
    private void DuelDay()
    {
        for (int i = Duels.Count - 1; i >= 0; i--)
            if (TickCount - Duels[i].Started > 4L * Def.TicksPerDay || Core == null) EndDuel(Duels[i], null, "");
        if (Core is not { } core) return;
        // In older worlds some hold several posts. They keep the one where they are.
        foreach (var several in core.Keepers.GroupBy(k => k.Value).Where(g => g.Count() > 1 || g.Key.IsGuardian).ToList())
        {
            int stays = several.Key.IsGuardian ? -1 : several.Select(k => k.Key).OrderBy(z => Math.Abs(z - FloorOf(several.Key.Y))).ThenBy(z => z).First();
            foreach (var (z, _) in several) if (z != stays) core.Keepers.Remove(z);
            if (several.Key.IsGuardian) several.Key.IsKeeper = false;
        }

        if (core.Guardian is not { Alive: true })
        {
            // An empty post is taken by the first who dares.
            if (Ambitious(FloorOf(core.Y), 14).MaxBy(c => c.Threat0) is { } heir && Rng.Chance(0.5))
            {
                MakeNotable(heir, "claimed the post of guardian");
                TakePost(heir, -1);
                Did("guardians claimed");
                Record(Importance.Major, $"{heir.FullName}, {A(heir.Kind.ToLowerInvariant())}, has claimed the empty post of guardian. The core accepts", heir);
            }
        }
        else if (TickCount >= _nextGuardianDuel && !Duels.Exists(d => d.Post < 0) && Rng.Chance(0.25))
            Challenge(core.Guardian, -1, Ambitious(FloorOf(core.Y), core.Guardian.Threat0 * 0.75).ToList());

        if (TickCount < _nextKeeperDuel || core.Keepers.Count == 0) return;
        var (floor, keeper) = core.Keepers.OrderBy(k => k.Key).ElementAt(Rng.Next(core.Keepers.Count)); // in the same order after loading
        if (keeper.Alive && !Duels.Exists(d => d.Post == floor) && Rng.Chance(0.3)) Challenge(keeper, floor, Ambitious(floor, keeper.Threat0 * 0.7).ToList());
    }

    private IEnumerable<Creature> Ambitious(int floor, double strength) => Creatures.Where(c => c.Alive && c.Person == null && c.Colony == null && c.Adult && !c.IsGuardian && !c.IsKeeper && c.Duel == null
        && c.EvolvingTo == null && c.Species.Tier > 0 && c.Personality.Bravery > 0.4 && c.Hp > c.MaxHp * 0.8 && FloorOf(c.Y) == floor && c.Threat0 >= strength);

    private void Challenge(Creature holder, int post, List<Creature> bold)
    {
        bold.Remove(holder);
        if (bold.Count == 0) return;
        var c = Rng.Pick(bold);
        var duel = new Duel { Challenger = c, Holder = holder, Post = post, Started = TickCount };
        Duels.Add(duel);
        (c.Duel, holder.Duel) = (duel, duel);
        BetOnDuel(duel);
        LeaveBurrow(c);
        if (post < 0) _nextGuardianDuel = TickCount + 8L * Def.TicksPerDay; else _nextKeeperDuel = TickCount + 5L * Def.TicksPerDay;
        MakeNotable(c, post < 0 ? "wants to be guardian" : "wants to rule a floor");
        Record(post < 0 ? Importance.Major : Importance.Normal, $"{c.FullName}, {A(c.Kind.ToLowerInvariant())}, challenges {holder.FullName} for the post of {(post < 0 ? "guardian of the core" : $"keeper of {FloorText(post)}")}", c);
    }

    /// <summary>Two who fight for a post look at nobody else. True if this creature is busy with its duel.</summary>
    private bool ThinkDuel(Creature c)
    {
        if (c.Duel is not { } duel) return false;
        var other = duel.Challenger == c ? duel.Holder : duel.Challenger;
        if (!other.Alive) { EndDuel(duel, c, "killed"); return false; }
        if (Dist(c, other) <= 3)
        {
            if (!duel.Fighting) { duel.Fighting = true; DuelsFought++; }
            // Some prefer to live and try again another day.
            if (c.Hp < c.MaxHp * 0.22 && Rng.Chance(0.12)) { EndDuel(duel, other, "yielded"); return false; }
            SetGoal(c, Goal.Fight);
            c.Target = other;
            return true;
        }
        if (duel.Challenger != c) return false; // the holder waits where it is
        if (c.Goal == Goal.Travel && c.Path is { Count: > 0 } && !Rng.Chance(0.1)) return true;
        if (!TravelTo(c, other.X, other.Y, 30000)) { EndDuel(duel, null, ""); return false; }
        return true;
    }

    private void EndDuel(Duel duel, Creature? winner, string how)
    {
        Duels.Remove(duel);
        (duel.Challenger.Duel, duel.Holder.Duel) = (null, null);
        foreach (var c in new[] { duel.Challenger, duel.Holder })
            if (c.Alive && c.Goal == Goal.Fight) { SetGoal(c, Goal.Idle); c.LastAttacker = null; }
        if (winner == null || Core == null || !winner.Alive) { if (OpenOn(WagerKind.Duel, duel.Challenger.Id) is { } bet) Void(bet, "They have not met"); return; }
        SettleWager(WagerKind.Duel, duel.Challenger.Id, winner == duel.Challenger, $"{winner.Name} has won");
        var loser = winner == duel.Challenger ? duel.Holder : duel.Challenger;
        string post = duel.Post < 0 ? "guardian of the core" : $"keeper of {FloorText(duel.Post)}";
        string end = how == "yielded" ? $"{loser.Name} yielded and lives" : $"{loser.Name} is dead";
        GainXp(winner, 40 + loser.TotalLevel * 6);
        winner.Deeds[(int)Deed.StrongKills]++;
        if (winner == duel.Holder)
        {
            winner.Legacy += 0.05;
            Renew(winner);
            Record(Importance.Normal, $"{winner.FullName} remains {post}. {end}", winner);
            return;
        }
        if (loser.Alive) LosePost(loser);
        TakePost(winner, duel.Post);
        PostsTaken++;
        FirstEver(winner, "win_post");
        Record(Importance.Major, $"{winner.Name}, {A(winner.Kind.ToLowerInvariant())}, has won the duel and is the new {post}. {end}", winner);
    }
}
