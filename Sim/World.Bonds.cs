namespace IsekaiSim;

/// <summary>Why a creature follows a master.</summary>
public enum Bond { None, Raised, Tamed, Summoned, Contracted }

/// <summary>Summoning, taming, and the life of companions.</summary>
public sealed partial class World
{
    public int Tamed { get; private set; }
    public int Summoned { get; private set; }

    /// <summary>Animals that belong to somebody, or are on their way out, are no danger to the town.</summary>
    private static bool Invader(Creature c) => IsMonster(c) && !c.Welcome;

    private static int MostCompanions(Skill s) => 1 + s.Level / 4;

    /// <summary>Calls a helper out of nothing. It stays for a while and then returns to where it came from.</summary>
    private bool TrySummon(Creature c, Skill s, ActiveDef a)
    {
        if (c.Minions >= MostCompanions(s) || a.Summons.Count == 0) return false;
        // Only when it is needed.
        if (TickCount - c.LastHurt > 80 && c.Goal is not (Goal.Fight or Goal.Hunt)) return false;
        // Greater skill calls greater beings.
        int step = Math.Min(a.Summons.Count - 1, (s.Level - 1) * a.Summons.Count / 10);
        if (Content.Species.Find(x => x.Id == a.Summons[step]) is not { } kind) return false;
        var m = Spawn(kind, c.Y * W + c.X, special: false);
        m.LifeLog.Clear();
        m.Log(TickCount, $"Called by {c.FullName}");
        m.Level = Math.Clamp(1 + c.TotalLevel / 3 + s.Level, 1, m.LevelCap);
        m.Refresh();
        (m.Hp, m.Mp) = (m.MaxHp, m.MaxMp);
        m.LeavesTick = TickCount + (long)(a.Days * (1 + 0.1 * s.Level) * Def.TicksPerDay);
        Tie(m, c, Bond.Summoned);
        Summoned++;
        GainXp(c, 4);
        Cast(c, a);
        return true;
    }

    /// <summary>Offers a wild creature a bond instead of a fight. The weaker and more wounded it is, the sooner it agrees.</summary>
    private bool TryTame(Creature c, Skill s, ActiveDef a)
    {
        if (c.Minions >= MostCompanions(s)) return false;
        Creature? wish = null;
        double best = 0;
        int bx0 = Math.Max(0, (c.X - a.Range) / BucketSize), bx1 = Math.Min(_bw - 1, (c.X + a.Range) / BucketSize);
        int by0 = Math.Max(0, (c.Y - a.Range) / BucketSize), by1 = Math.Min(_bh - 1, (c.Y + a.Range) / BucketSize);
        for (int by = by0; by <= by1; by++)
        for (int bx = bx0; bx <= bx1; bx++)
        for (int i = _bucketStart[by * _bw + bx]; i < _bucketStart[by * _bw + bx + 1]; i++)
        {
            var o = _spots[i];
            if (!o.Alive || o.Floor != c.Floor || o.Person != null || o.Master != null || o.IsGuardian || o.IsKeeper || o.Colony != null || o.Species.Undead || o.Hidden || o.EvolvingTo != null || o.Species.LineageIndex == c.Species.LineageIndex || o.Species.Untouchable || o.Oath != null || o.Species.TakesToll) continue;
            if (!Content.Matches(o.Species, a.Tames) && !a.Tames.Contains(o.Species.Family) || Dist(c, o) > a.Range) continue;
            if (o.Threat > c.Threat0 * (0.45 + 0.07 * s.Level) || o.Threat0 <= best || !CanSee(c.X, c.Y, o.X, o.Y)) continue;
            // Nobody bothers to tame what would be no help.
            if (o.Threat0 < c.Threat0 * 0.12 && o.Species.Tier == 0) continue;
            (wish, best) = (o, o.Threat0);
        }
        if (wish == null) return false;
        Cast(c, a);
        double chance = 0.2 + 0.05 * s.Level + 0.4 * (1 - wish.Hp / wish.MaxHp) - (wish.Notable ? 0.12 : 0) - 0.08 * wish.Species.Tier;
        if (!Rng.Chance(Math.Clamp(chance, 0.03, 0.9)))
        {
            wish.LastAttacker = c; // it takes this personally
            wish.LastHurt = TickCount;
            return true;
        }
        if (wish.Concept != null && c.Contract == null)
        {
            // A spirit is not tamed. It reads what it signs.
            MakeContract(wish, c);
            GainXp(c, 10 + wish.TotalLevel * 2);
            return true;
        }
        Tie(wish, c, Bond.Tamed);
        wish.Feeding = false;
        SetGoal(wish, Goal.Idle);
        LeaveBurrow(wish);
        wish.LastAttacker = null;
        Tamed++;
        Remember(wish, c, 0.6, Cause.Tamed);
        if (wish.Species.Tier >= 2) FirstEver(c, "tame_mighty");
        c.Deeds[(int)Deed.Followers] += 10;
        GainXp(c, 10 + wish.TotalLevel * 2);
        Show("tame", wish.X, wish.Y);
        wish.Log(TickCount, $"Follows {c.FullName} from now on");
        MakeNotable(wish, $"was tamed by {c.Name}");
        Record(wish.Species.Tier >= 2 ? Importance.Major : Importance.Normal, $"{c.FullName} has tamed {wish.Name}, {A(wish.Kind.ToLowerInvariant())}", c);
        return true;
    }

    private static void Tie(Creature follower, Creature master, Bond bond)
    {
        follower.Master = master;
        follower.Bond = bond;
        master.Minions++;
        // Whoever was just being hunted is not hunted any more.
        foreach (var (a, b) in new[] { (follower, master), (master, follower) })
        {
            if (a.Target == b) { a.Target = null; if (a.Goal is Goal.Fight or Goal.Hunt) a.Goal = Goal.Idle; }
            if (a.LastAttacker == b) a.LastAttacker = null;
        }
    }

    /// <summary>Ends a bond: summoned beings vanish, tamed ones are wild again.</summary>
    private void Untie(Creature c)
    {
        if (c.Master is { } m) m.Minions = Math.Max(0, m.Minions - 1);
        if (c.Bond == Bond.Contracted && c.Master is { } partner) EndContract(c, partner);
        bool gone = c.Bond == Bond.Summoned;
        bool wasTamed = c.Bond == Bond.Tamed;
        string name = c.Master?.Name ?? "";
        (c.Master, c.Bond, c.LeavesTick) = (null, Bond.None, 0);
        if (gone)
        {
            Show("burst", c.X, c.Y, c.Attunement);
            ForgetUnique(c);
            LeaveBurrow(c);
            foreach (var item in c.Items) Drop(item, c.X, c.Y);
            c.Items.Clear();
            (c.DeathTick, c.Departed) = (TickCount, true); // it does not die, it goes home
            Note(c);
        }
        else if (wasTamed)
        {
            c.Stray = InTown(c);
            c.Log(TickCount, $"{name} is gone. It is free again, and does not know what to do with that");
        }
    }

    /// <summary>An animal without a master has no business in the town and trots back to the dungeon.</summary>
    private bool ThinkStray(Creature c)
    {
        if (!InTown(c)) { c.Stray = false; return false; }
        if (c.Hidden) LeaveBurrow(c);
        if (c.Goal == Goal.Travel && c.Path is { Count: > 0 }) return true;
        int stairs = StairTiles.Find(t => t / W < FloorHeight), below = StairsTo(stairs);
        return below >= 0 && TravelTo(c, below % W, below / W, 60000);
    }

    /// <summary>Companions fight what their master fights and never stay far behind. True if it is busy with that.</summary>
    private bool ThinkCompanion(Creature c)
    {
        if (c.Master is not { } m || c.Bond is Bond.None or Bond.Raised) return false;
        if (c.Hidden && Dist(c, m) > 4) LeaveBurrow(c);
        if (InTown(c)) c.Energy = c.MaxEnergy; // the inn has something for everyone
        var enemy = m.Goal is Goal.Fight or Goal.Hunt && m.Target is { Alive: true, Hidden: false } t ? t
            : TickCount - m.LastHurt < 60 && m.LastAttacker is { Alive: true, Hidden: false } a ? a
            : TickCount - c.LastHurt < 40 && c.LastAttacker is { Alive: true, Hidden: false } b ? b : null;
        if (enemy != null && enemy != m && enemy.Master != m && Dist(c, enemy) <= c.Sight && c.Hp > c.MaxHp * 0.25) { if (c.Hidden) LeaveBurrow(c); SetGoal(c, Goal.Fight); c.Target = enemy; return true; }
        int far = Dist(c, m);
        if (far <= 4) return false;
        if (far <= c.Sight && CanSee(c.X, c.Y, m.X, m.Y)) { SetGoal(c, Goal.Wander); (c.GoalX, c.GoalY) = (m.X, m.Y); return true; }
        if (c.Goal == Goal.Travel && c.Path is { Count: > 2 } && !Rng.Chance(0.1)) return true;
        return TravelTo(c, m.X, m.Y, 60000);
    }
}
