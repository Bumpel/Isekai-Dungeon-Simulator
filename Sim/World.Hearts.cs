namespace IsekaiSim;

/// <summary>A worm that has no life of its own.</summary>
public sealed class Parasite
{
    public string Name { get; internal set; } = "";
    /// <summary>0 at the beginning, 1 when the host no longer decides anything.</summary>
    public double Hold { get; internal set; }
    public int Hosts { get; internal set; } = 1;
    public long Since { get; internal set; }
    /// <summary>It has decided to help instead. Both grow stronger.</summary>
    public bool Friend { get; internal set; }
}

/// <summary>A monster that has become a second heart of the dungeon, and the floors that listen to it.</summary>
public sealed class RivalHeart
{
    public required Creature Body { get; init; }
    public HashSet<int> Floors { get; } = [];
    public double Mana { get; internal set; }
    public Temper Temper { get; init; }
    public long Since { get; init; }
    public int Won { get; internal set; }
    public int Lost { get; internal set; }
    internal int Tile;
    internal double LifeBefore;
}

/// <summary>A night of peace, crabs that move house, worms that move people, and a dungeon with two hearts.</summary>
public sealed partial class World
{
    // ---- The Night Without Hunger ----

    private long _peaceUntil;
    public bool Peace => TickCount < _peaceUntil;

    /// <summary>Once a year the mana stands still.</summary>
    private void PeaceDay()
    {
        long day = TickCount / Def.TicksPerDay;
        if (_peaceUntil > 0 && TickCount >= _peaceUntil && TickCount < _peaceUntil + Def.TicksPerDay)
        {
            // Those who sat together remember it.
            int friends = 0;
            foreach (var c in Creatures)
            {
                if (!c.Alive || !Remembers(c) || !Rng.Chance(0.5)) continue;
                var other = Creatures.Where(o => o != c && o.Alive && o.Species.LineageIndex != c.Species.LineageIndex && Dist(o, c) <= 5 && !o.Hidden && !o.Species.Untouchable).MinBy(o => Dist(o, c));
                if (other == null) continue;
                Remember(c, other, 0.4, Cause.Shared);
                Remember(other, c, 0.4, Cause.Shared);
                friends++;
            }
            Record(Importance.Normal, friends == 0 ? "The night is over, and everyone is hungry again" : $"The night is over, and everyone is hungry again. {friends} {(friends == 1 ? "pair does" : "pairs do")} not want to go back to how it was");
        }
        if (day % Def.DaysPerYear != Def.DaysPerYear / 2) return;
        _peaceUntil = TickCount + Def.TicksPerDay;
        foreach (var c in Creatures) { c.LastAttacker = null; c.Target = null; if (c.Goal is Goal.Hunt or Goal.Fight or Goal.Flee) c.Goal = Goal.Idle; c.Feeding = false; }
        Record(Importance.Major, "The mana stands still. For one night nobody is hungry, and nobody is angry");
    }

    // ---- The Hoarder Crab ----

    private const string ShellSkill = "borrowed_shell";

    /// <summary>It is as strong as the thing it lives in.</summary>
    private void CrabDay()
    {
        if (Content.Skills.Find(s => s.Id == ShellSkill) is not { } def) return;
        foreach (var c in Creatures)
        {
            if (!c.Species.Hoards || !c.Alive) continue;
            double now = c.Tolls.GetValueOrDefault("shell"), best = now;
            Action? take = null;
            string what = "";
            foreach (var l in LooseItems)
            {
                double worth = l.Item.Def.Slot == ItemSlot.Armor ? 3 + l.Item.Worth / 14 : l.Item.Def.Slot == ItemSlot.Weapon ? 0 : 1;
                if (worth <= best * 1.15 || Dist(l.X, l.Y, c.X, c.Y) > 14 || l.Item.Def.Id == "ash") continue;
                (best, what, take) = (worth, A(l.Item.FullName), () => LooseItems.Remove(l));
            }
            foreach (var k in Chests)
                if (k.Opened && 7 > best * 1.15 && Dist(k.X, k.Y, c.X, c.Y) <= 14) (best, what, take) = (7, "an empty treasure chest", () => Chests.Remove(k));
            foreach (var k in Corpses)
                if (k.Body.Species.BodyEnergy >= 60 && 2 > best * 1.15 && Dist(k.X, k.Y, c.X, c.Y) <= 10) (best, what, take) = (2, $"the skull of {k.Body.Name}", () => { });
            // Once it is large enough it carries a whole house, stone by stone.
            if (c.Species.Tier >= 1 && c.Level >= 8 && best < 12 && Rng.Chance(0.1)) (best, what, take) = (12, "a small house, brick by brick", () => { });
            else if (c.Species.Tier >= 2 && c.Level >= 12 && best < 20 && Rng.Chance(0.05)) (best, what, take) = (20, "half a watchtower", () => { });
            if (take != null)
            {
                take();
                c.Tolls["shell"] = best;
                c.Log(TickCount, $"Moved into {what}");
                if (best >= 7) Record(best >= 12 ? Importance.Major : Importance.Normal, $"{c.FullName} has moved out of {(now < 2 ? "nothing at all" : "its old home")} and into {what}", c);
                int level = Math.Clamp((int)(best / 2), 1, 10);
                if (c.Find(def.Id) is { } s) { s.Level = level; Renew(c); } else Give(c, def, SkillSource.Granted, level);
            }
            // The large ones let rooms.
            if (c.Species.Tier < 2) continue;
            int tenants = Creatures.Count(o => o != c && o.Alive && o.Person == null && o.Species.BodyEnergy <= 30 && Dist(o, c) <= 3);
            if (tenants > 0) { Eat(c, tenants * 3); if (Rng.Chance(0.1)) c.Log(TickCount, $"Has {tenants} {(tenants == 1 ? "tenant" : "tenants")}. They pay in moss"); }
        }
    }

    /// <summary>Whoever is small and close to such a house is under its roof.</summary>
    private bool UnderRoof(Creature o)
    {
        if (_houses.Count == 0 || o.Species.BodyEnergy > 30 || o.Person != null) return false;
        foreach (var h in _houses) if (h != o && h.Alive && h.Floor == o.Floor && Dist(h, o) <= 2) return true;
        return false;
    }

    // ---- The Threadling ----

    public int HostsTaken { get; private set; }

    /// <summary>Eggs wait in dead flesh for somebody who is not careful.</summary>
    private void MaybeInfect(Creature c, Corpse k)
    {
        if (c.Guest != null || c.Species.Undead || c.Species.Bloodless || c.Mind < 5 || Kind("threadling") == null || !Belongs(Kind("threadling")!) || !Rng.Chance(0.0004) || Creatures.Count(o => o.Guest != null) >= 4) return;
        Enter(c, new Parasite { Name = InventName(Kind("threadling")!), Since = TickCount });
        c.Log(TickCount, "Has eaten something that is still awake");
    }

    private void Enter(Creature c, Parasite p)
    {
        c.Guest = p;
        p.Since = TickCount;
        p.Hold = Math.Min(p.Hold, 0.2);
        HostsTaken++;
    }

    private void ThreadDay()
    {
        foreach (var c in Creatures.ToList())
        {
            if (c.Guest is not { } p || !c.Alive) continue;
            if (p.Friend) { if (Rng.Chance(0.1)) GainXp(c, 5); continue; }
            double before = p.Hold;
            p.Hold = Math.Min(1, p.Hold + 0.05 / (1 + c.Spirit * 0.04));
            if (before < 0.4 && p.Hold >= 0.4) c.Log(TickCount, "Has begun to finish sentences it did not start");
            // A strong spirit can talk to what lives in it.
            if (p.Hold is > 0.4 and < 1 && Rng.Chance(0.002 * c.Spirit))
            {
                p.Friend = true;
                if (Content.Skills.Find(s => s.Id == "second_soul") is { } gift) Give(c, gift, SkillSource.Granted, 1 + p.Hosts / 2);
                Record(Importance.Major, $"{c.FullName} has found out that somebody lives inside, and has started a conversation. {p.Name} is not alone any more, and neither is {c.Name}", c);
                continue;
            }
            if (before < 1 && p.Hold >= 1)
            {
                bool crowned = c.IsGuardian || c.IsKeeper || c == CrownHolder || c.Colony?.Queen == c || c.Mod(Stat.Leadership) > 0.15;
                (c.Personality.Bravery, c.Personality.Sociability) = (1, 0.2);
                Record(crowned ? Importance.Historic : Importance.Major, crowned ? $"{c.FullName} still gives the orders. But the voice belongs to {p.Name}, a worm behind the eyes" : $"{c.FullName} is still walking, but {p.Name} decides where. The worm has taken over", c);
                Renew(c);
            }
            // From a good seat it reaches others of the same kind.
            if (p.Hold >= 1 && p.Hosts < 8 && Rng.Chance(0.02) && Creatures.Find(o => o.Alive && o != c && o.Guest == null && o.Species.LineageIndex == c.Species.LineageIndex && Dist(o, c) <= 4 && o.Mind >= 5) is { } next && Creatures.Count(o => o.Guest != null) < 10)
            {
                p.Hosts++;
                Enter(next, new Parasite { Name = p.Name, Hosts = p.Hosts });
                next.Log(TickCount, $"Slept too close to {c.Name}");
            }
        }
    }

    /// <summary>When the host dies, the worm has a few hours.</summary>
    private void LeaveHost(Creature dead)
    {
        if (dead.Guest is not { } p) return;
        dead.Guest = null;
        if (p.Friend || Kind(p.Hosts >= 6 ? "crown_worm" : p.Hosts >= 3 ? "puppeteer" : "threadling") is not { } kind) return;
        var w = Create(kind, dead.X, dead.Y);
        w.Name = p.Name;
        w.Notable = true;
        w.LifespanTicks = Def.TicksPerDay * 3 / 4;
        w.Guest = p; // it carries its own story with it
        w.Level = Math.Min(w.LevelCap, p.Hosts);
        w.Stray = InTown(w); // the streets are no place for it
        UpdateAge(w);
        w.Maturity = 1;
        w.Refresh();
        (w.Hp, w.Mp, w.Energy) = (w.MaxHp, w.MaxMp, w.MaxEnergy);
        w.LifeLog.Clear();
        w.Log(TickCount, $"Had to leave {dead.Name}, and needs somebody new before the night is over");
        _newborn.Add(w);
        if (p.Hold >= 1) Record(Importance.Normal, $"Something thin has left the ear of {dead.FullName} and is looking for a new home", w);
    }

    private void ThinkWorm(Creature w)
    {
        w.Energy = w.MaxEnergy;
        Creature? host = null;
        int near = 13;
        foreach (var o in Creatures)
        {
            if (o == w || !o.Alive || o.Floor != w.Floor || o.Guest != null || o.Species.Undead || o.Species.Bloodless || o.Species.Untouchable || o.Mind < 5 || !o.Adult) continue;
            int d = Dist(o, w) - (o.Goal == Goal.Rest ? 3 : 0);
            if (d < near && CanSee(w.X, w.Y, o.X, o.Y)) (host, near) = (o, d);
        }
        if (host == null) { if (w.Goal != Goal.Wander || w.X == w.GoalX && w.Y == w.GoalY) Wander(w); return; }
        if (Dist(host, w) > 1) { SetGoal(w, Goal.Wander); (w.GoalX, w.GoalY) = (host.X, host.Y); return; }
        if (!Rng.Chance(host.Goal == Goal.Rest ? 0.5 : 0.12)) return;
        var p = w.Guest ?? new Parasite { Name = w.Name };
        p.Hosts++;
        w.Guest = null;
        Enter(host, p);
        host.Log(TickCount, "Woke up with an itch behind the ear");
        w.DeathTick = TickCount; // it lives on inside
        Note(w);
    }

    /// <summary>The priest looks into the ears of everyone who comes.</summary>
    private void PullWorm(Creature c)
    {
        if (c.Guest is not { Friend: false } p || p.Hold < 0.3 || !Rng.Chance(0.6)) return;
        c.Guest = null;
        c.Log(TickCount, $"The priest pulled {p.Name} out of its ear. It took a while");
        Record(Importance.Normal, $"The priest of {Town!.Name} has pulled a very long worm out of the ear of {c.FullName}", c);
    }

    // ---- Two hearts ----

    public RivalHeart? Rival { get; private set; }
    public int RivalsRisen { get; private set; }

    public bool ListensToRival(int floor) => Rival?.Floors.Contains(floor) == true;

    private void HeartDay()
    {
        if (Core == null) { if (Rival != null) CrownRival(); return; }
        if (Rival == null)
        {
            if (Floors.Count - FirstDungeonFloor < 4 || TickCount < 2L * Def.DaysPerYear * Def.TicksPerDay || !Rng.Chance(0.02 * Law.Hearts)) return;
            var c = Creatures.Where(c => c.Alive && c.Person == null && c.CoreRank >= 4 && c.Species.Tier >= 2 && !c.IsGuardian && c.Colony == null && c.Master == null && !c.Species.Undead && IsNative(c.Species) && c.Raid == null && c.Shop == null && FloorOf(c.Y) != FloorOf(Core.Y) && FloorOf(c.Y) >= FirstDungeonFloor).MaxBy(c => c.CoreSize);
            if (c == null) return;
            int z = FloorOf(c.Y);
            LeaveBurrow(c);
            var r = Rival = new RivalHeart { Body = c, Since = TickCount, Mana = 300, Temper = (Temper)Rng.Next(5), Tile = c.Y * W + c.X, LifeBefore = c.LifespanTicks };
            r.Floors.Add(z);
            if (z > FirstDungeonFloor && z - 1 != FloorOf(Core.Y)) r.Floors.Add(z - 1);
            if (c.IsKeeper) c.IsKeeper = false;
            c.LifespanTicks = long.MaxValue / 4;
            if (Content.Skills.Find(s => s.Id == "second_heart") is { } gift) Give(c, gift, SkillSource.Granted, 5);
            Renew(c);
            c.Hp = c.MaxHp;
            RivalsRisen++;
            Record(Importance.Historic, $"{c.FullName}, {A(c.Kind.ToLowerInvariant())}, has stopped obeying. The core in its chest beats louder than the one below, and {(r.Floors.Count == 1 ? FloorText(z) + " listens" : $"{r.Floors.Count} floors listen")} to it now. The dungeon has two hearts", c);
            return;
        }
        var rival = Rival;
        // What it holds, the old core does not earn.
        double income = (Def.Core!.IncomePerFloor + 6) * rival.Floors.Count;
        rival.Mana += income;
        Core.Mana = Math.Max(0, Core.Mana - Def.Core.IncomePerFloor * rival.Floors.Count);
        if (rival.Mana > 160 && Rng.Chance(0.35))
        {
            rival.Mana -= 120;
            int floor = Rng.Pick(rival.Floors.Order().ToList());
            var kind = rival.Body.Species.Child;
            if (kind.Reproduction.Mode is "none" or "colony" || !IsNative(kind)) kind = Creatures.Where(c => c.Alive && c.Person == null && IsNative(c.Species) && c.Colony == null && FloorOf(c.Y) == floor && c.Species.Child.Reproduction.Mode is "birth" or "split").Select(c => c.Species.Child).FirstOrDefault() ?? kind;
            int tile = RandomOpen(floor);
            for (int i = 0; i < 3; i++) Spawn(kind, tile, special: i == 0, female: i % 2 == 0);
        }
        if ((TickCount - rival.Since) / Def.TicksPerDay % 8 == 7) BorderFight(rival);
    }

    /// <summary>Each side sends its best to the stairs between them. The winner takes a floor.</summary>
    private void BorderFight(RivalHeart r)
    {
        bool Can(Creature c) => c.Alive && c.SealedUntil == 0 && c.Captor == null && c.Person == null && c.Adult && !c.IsGuardian && c != r.Body && c.EvolvingTo == null && c.Colony == null && !c.Species.Rooted && IsNative(c.Species) && c.Hp > c.MaxHp * 0.6;
        var ours = Creatures.Where(c => Can(c) && FloorOf(c.Y) >= FirstDungeonFloor && !r.Floors.Contains(FloorOf(c.Y))).MaxBy(c => c.Threat0);
        var theirs = Creatures.Where(c => Can(c) && r.Floors.Contains(FloorOf(c.Y))).MaxBy(c => c.Threat0) ?? r.Body;
        if (ours == null) return;
        // The closer it comes to the old core, the harder that defends what is left.
        double held = r.Floors.Count / (double)Math.Max(1, Floors.Count - FirstDungeonFloor), pressed = 1 + 1.5 * held * held;
        double a = ours.Threat0 * Rng.Range(0.6, 1.4) * pressed, b = theirs.Threat0 * Rng.Range(0.6, 1.4) * 1.1;
        var (winner, loser) = a > b ? (ours, theirs) : (theirs, ours);
        loser.Hp = Math.Max(1, loser.Hp * 0.15);
        loser.LastHurt = TickCount;
        GainXp(winner, 25);
        MakeNotable(winner, "fought for a heart of the dungeon");
        Remember(loser, winner, -0.5, Cause.NearlyKilled);
        int core = FloorOf(Core!.Y);
        if (winner == ours)
        {
            r.Lost++;
            int z = r.Floors.OrderByDescending(f => Math.Abs(f - FloorOf(r.Body.Y))).First();
            r.Floors.Remove(z);
            Record(Importance.Major, $"{winner.FullName} has beaten {loser.FullName} at the stairs. {FloorText(z).Capital()} beats with the old heart again", winner);
            if (r.Floors.Count == 0) EndRival(r, $"No floor listens to {r.Body.FullName} any more. Its heart has become quiet, and the dungeon is one again");
        }
        else
        {
            r.Won++;
            var free = Enumerable.Range(FirstDungeonFloor, Floors.Count - FirstDungeonFloor).Where(f => !r.Floors.Contains(f) && f != core && r.Floors.Any(g => Math.Abs(g - f) == 1)).ToList();
            if (free.Count > 0)
            {
                int z = Rng.Pick(free);
                r.Floors.Add(z);
                Record(Importance.Major, $"{winner.FullName} has beaten {loser.FullName} at the stairs. {FloorText(z).Capital()} listens to {r.Body.Name} from now on", winner);
            }
            else if (r.Floors.Count >= Floors.Count - FirstDungeonFloor - 1)
            {
                Record(Importance.Historic, $"Every floor but the last listens to {r.Body.FullName}. It walks down to the old core, and the core does not defend itself", r.Body);
                ShatterCore(r.Body);
                CrownRival();
            }
        }
    }

    private void CrownRival()
    {
        var r = Rival!;
        Rival = null;
        if (!r.Body.Alive) return;
        r.Body.LifespanTicks = Math.Max((long)r.LifeBefore, TickCount - r.Body.BirthTick + 60L * Def.TicksPerDay);
        Record(Importance.Historic, $"{r.Body.FullName} is the only heart that is left", r.Body);
    }

    private void EndRival(RivalHeart r, string how)
    {
        Rival = null;
        if (r.Body.Alive) r.Body.LifespanTicks = Math.Max((long)r.LifeBefore, TickCount - r.Body.BirthTick + 20L * Def.TicksPerDay);
        if (Core != null) Core.Mana += r.Mana * 0.5;
        Record(Importance.Historic, how, r.Body.Alive ? r.Body : null);
    }

    /// <summary>A heart does not walk.</summary>
    private void ThinkHeart(Creature c)
    {
        c.Energy = c.MaxEnergy;
        if (c.LastAttacker is { Alive: true } foe && TickCount - c.LastHurt < 80 && Dist(c, foe) <= 6) { SetGoal(c, Goal.Fight); c.Target = foe; return; }
        int x = Rival!.Tile % W, y = Rival.Tile / W;
        if (Dist(c.X, c.Y, x, y) > 0) { if (c.Goal != Goal.Travel || c.Path is not { Count: > 0 }) if (!TravelTo(c, x, y, 20000)) Rival.Tile = c.Y * W + c.X; return; }
        if (c.Goal != Goal.Rest) SetGoal(c, Goal.Rest);
    }

    private void HeartsDay()
    {
        PeaceDay();
        CrabDay();
        ThreadDay();
        HeartDay();
    }
}
