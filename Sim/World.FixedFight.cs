namespace IsekaiSim;

/// <summary>Two who have found out that a good fight without a winner is better for both of them than a good fight with one.</summary>
public sealed class FixedFight
{
    public required int Id { get; init; }
    public int Person { get; init; }
    public int Monster { get; init; }
    public string PersonName { get; internal set; } = "";
    public string MonsterName { get; internal set; } = "";
    public long Since { get; init; }
    public int Shows { get; internal set; }
    internal long Next;
    /// <summary>How much people have begun to wonder.</summary>
    internal double Doubt;
    /// <summary>A real hero who has come along to help, or 0.</summary>
    public int Helper { get; internal set; }
    internal string HelperName = "";
    /// <summary>What comes of the help: 0 not decided, 1 they tell the hero, 2 the hero strikes, 3 the hero is in the way.</summary>
    internal int Turn;
    internal long TurnSince;
    /// <summary>Everybody knows, and they still come to watch.</summary>
    public bool Theatre { get; internal set; }
    public string Ended { get; internal set; } = "";
    public int Other(int id) => id == Person ? Monster : Person;
    public string OtherName(int id) => id == Person ? MonsterName : PersonName;
}

/// <summary>
/// The fixed fight. An adventurer and a monster with a mind meet again and again on the same floor and pretend. The town talks about both of
/// them, until somebody wants to help, or somebody looks closely.
/// </summary>
public sealed partial class World
{
    public List<FixedFight> FixedFights { get; } = [];
    private int _nextFixed = 1;
    private long _restFixed;
    public int ShowsPlayed { get; private set; }

    public FixedFight? FixedFightOf(Creature c) => FixedFights.Find(f => f.Ended == "" && (f.Person == c.Id || f.Monster == c.Id));
    private static bool OnStage(Creature c, long now) => c.StagedUntil > now;
    /// <summary>True for two who only pretend.</summary>
    public bool Pretending(Creature c) => OnStage(c, TickCount);

    private bool CouldPretend(Creature m) => m.Alive && m.Person == null && m.Adult && m.Mind >= 8 && m.Colony == null && m.Bond == Bond.None && m.Captor == null && m.Duel == null && !m.IsGuardian && m.Raid == null && m.Oath == null && m.Shop == null
        && m.EvolvingTo == null && m.SealedUntil == 0 && m.LeavesTick == 0 && !(m.Species.Rooted || m.Species.Untouchable || m.Species.Worm || m.Species.TakesToll || m.Species.Collects || m.Species.HatesLiving || m.Species.Book || m.Species.Mimic || m.Species.Undead)
        && m.Species.BoundToMana <= 0 && FixedFightOf(m) == null && FloorNumber(FloorOf(m.Y)) is >= 1 and var z && z <= Town!.DeepestKnown;
    private bool CouldPretend(Creature c, Creature m) => c.Alive && c.Person is { Job: "", Rank: >= 1 and < 5, Wounded: false } && c.Mask == null && FixedFightOf(c) == null && c.Threat0 > m.Threat0 * 0.35 && c.Threat0 < m.Threat0 * 3;

    private void FixedDay()
    {
        if (Town is not { Plan: not null } t) return;
        foreach (var f in FixedFights.ToList())
        {
            if (f.Ended != "") continue;
            Creature? c = ById(f.Person), m = ById(f.Monster);
            if (c == null || m == null)
            {
                if (_elsewhere.Exists(e => e.Who.Id == f.Person || e.Who.Id == f.Monster)) continue;
                f.Ended = "One of them is gone";
                (c ?? m)?.Log(TickCount, $"Still thinks of {f.OtherName((c ?? m)!.Id)} when the day comes. Nobody else falls so well");
                continue;
            }
            (f.PersonName, f.MonsterName) = (c.Name, m.Name);
        }
        if (TickCount < _restFixed || FixedFights.Count(f => f.Ended == "") >= 2) return;

        // Two rivals who have stopped wanting to win.
        foreach (var r in Rivalries)
        {
            if (r.Ended != "" || r.Bouts < 2 || Math.Abs(r.WinsA - r.WinsB) > 2 || ById(r.A) is not { } a || ById(r.B) is not { } b || a.Person == null == (b.Person == null)) continue;
            var (c, m) = a.Person != null ? (a, b) : (b, a);
            if (!CouldPretend(m) || !CouldPretend(c, m) || !Rng.Chance(0.03)) continue;
            r.Ended = "They meet for other reasons now";
            (a.RivalId, b.RivalId) = (0, 0);
            Agree(c, m);
            return;
        }
        // Or somebody who has met something large on the stairs, on a day on which both were tired.
        if (!Rng.Chance(0.02)) return;
        var beasts = Creatures.Where(m => (m.Notable || m.Level >= 6) && m.Species.Tier > 0 && FloorNumber(FloorOf(m.Y)) <= 3 && CouldPretend(m)).ToList();
        if (beasts.Count == 0) return;
        var beast = Rng.Pick(beasts);
        var bold = Creatures.Where(c => CouldPretend(c, beast) && c.RivalId == 0 && FeelingFor(c, beast) > Hatred && c.Person!.Trips >= 3 && c.TotalLevel >= 9 && c.Personality.Sociability > 0.35).ToList();
        // Those who have been here for long know best how tired one can be.
        if (bold.Count > 0) Agree(new[] { Rng.Pick(bold), Rng.Pick(bold), Rng.Pick(bold) }.MaxBy(c => c.TotalLevel)!, beast);
    }

    /// <summary>A few times a day: whoever has the day marked goes, as soon as they are in town and awake.</summary>
    private void FixedTurn()
    {
        if (Town is not { Plan: not null } t) return;
        foreach (var f in FixedFights) if (f.Ended == "" && TickCount >= f.Next && ById(f.Person) is { } c && ById(f.Monster) is { } m) GoToTheStage(t, f, c, m);
    }

    /// <summary>They shake hands on it, or whatever it has instead. For tests, too.</summary>
    public FixedFight? Agree(Creature c, Creature m)
    {
        if (c.Person == null || m.Person != null || FixedFightOf(c) != null || FixedFightOf(m) != null) return null;
        MakeNotable(m, "has begun to be talked about", quiet: true);
        var f = new FixedFight { Id = _nextFixed++, Person = c.Id, Monster = m.Id, PersonName = c.Name, MonsterName = m.Name, Since = TickCount, Next = TickCount + 2L * Def.TicksPerDay };
        FixedFights.Add(f);
        if (FixedFights.Count > 40) FixedFights.Remove(FixedFights.Find(x => x.Ended != "") ?? FixedFights[0]);
        _restFixed = TickCount + 30L * Def.TicksPerDay;
        Trusts(c, m);
        c.Log(TickCount, Vary([$"Sat opposite {m.FullName} on floor {FloorNumber(FloorOf(m.Y))}, both too tired to go on. One of them had an idea. It is not clear which", $"Has an agreement with {m.FullName}. They fall in turns, and nobody lands on the bad knee", $"Has been on the ground with {m.FullName} above, and neither of them wanted to go on. They have talked, mostly with the hands. There will be another fight, and a plan"]));
        m.Log(TickCount, Vary([$"Has an agreement with {c.FullName}, one of the small loud ones. They shout, it falls. The next time it is the other way round", $"Has learned from {c.FullName} how to fall without being hurt. It is harder than hunting, and it is fun", $"{c.FullName} brings ham. For ham it can be beaten now and then, if it looks good"]));
        return f;
    }

    private void Trusts(Creature c, Creature m)
    {
        foreach (var (a, b) in new[] { (c, m), (m, c) })
        {
            a.Memories.RemoveAll(x => x.Id == b.Id);
            if (Remember(a, b, 0.95, Cause.Staged) != null) continue;
            a.Memories.Remove(a.Memories.MinBy(x => Math.Abs(x.Feeling))!); // the head is full, and this is more important
            Remember(a, b, 0.95, Cause.Staged);
        }
    }

    // ---- The show ----

    private void GoToTheStage(Town t, FixedFight f, Creature c, Creature m)
    {
        var p = c.Person!;
        int floor = FloorNumber(FloorOf(m.Y));
        if (!InTown(c) || p.Party != null || p.Wounded || TickCount < p.BusyUntil || TickCount < p.RestUntil || c.Hp < c.MaxHp * 0.7 || c.Energy < c.MaxEnergy * 0.6 || !CouldBeThere(m) || floor < 1 || floor > t.DeepestKnown || ClosedFor(floor)) return;
        f.Next = TickCount + Rng.Between(4, 8) * (long)Def.TicksPerDay;
        Trusts(c, m);
        var party = GoAlone(c, floor);
        party.Fixed = f.Id;
        // Real heroes hear about it, too, and are sorry for somebody who has to do this alone.
        (f.Helper, f.Turn) = (0, 0);
        if (f.Shows >= 2 && !f.Theatre && Rng.Chance(0.2)
            && Creatures.Where(h => h != c && h.Alive && InTown(h) && h.Person is { Job: "", Party: null, Wounded: false, Rank: >= 1 } q && TickCount >= q.RestUntil && h.Hp > h.MaxHp * 0.8 && h.Threat0 > m.Threat0 * 0.7 && h.Personality.Bravery > 0.45 && FeelingFor(h, m) < Trust).MaxBy(h => h.Threat0) is { } hero)
        {
            (f.Helper, f.HelperName) = (hero.Id, hero.Name);
            party.Members.Add(hero);
            (hero.Person!.Party, hero.Person.Errand, hero.Person.SignedUp) = (party, Errand.None, false);
            hero.Log(TickCount, $"Has heard that {c.Name} has to fight {m.FullName} alone, again and again. That will not do. Has come along, and {c.Name} was speechless");
            c.Log(TickCount, $"{hero.Name} wants to help against {m.Name}. Has said that it is really not necessary, four times");
        }
        else if (f.Shows >= 2 && !f.Theatre && Rng.Chance(0.4)) OpenWager(WagerKind.Show, f.Id, $"{c.Name} against {m.Name}", $"They have met {Number(f.Shows)} times, and nobody has fallen yet. Will {c.Name} win this time?", c.Name, m.Name, c.Threat0 / Math.Max(0.1, c.Threat0 + m.Threat0), [c]);
    }

    private static bool CouldBeThere(Creature m) => m.EvolvingTo == null && m.Captor == null && m.Duel == null && m.Raid == null && m.Hp > m.MaxHp * 0.5 && m.SealedUntil == 0;

    /// <summary>The way to the place, and the first shout. True while there is nothing else to do.</summary>
    private bool PlayTheFight(Creature c, Party party)
    {
        if (party.Fixed == 0 || party.State == PartyState.Returning) return false;
        if (FixedFights.Find(f => f.Id == party.Fixed) is not { Ended: "" } f || ById(f.Monster) is not { } m) { TurnBack(party, "nobody had come"); return false; }
        if (c.Id == f.Helper)
        {
            if (f.Turn != 2 || Dist(c, m) > 16 || c.Person!.Wounded) return false;
            SetGoal(c, Goal.Fight); // means it
            c.Target = m;
            return true;
        }
        if (c.Id != f.Person) return false;
        c.ShelterUntil = TickCount + 30; // down here it is known by now that this one is taken
        if (TickCount - party.Started > 6L * Def.TicksPerDay || !CouldBeThere(m)) { TurnBack(party, $"{m.Name} had something else to do"); return false; }
        // Whoever has brought a hero walks slowly.
        var hero = f.Helper > 0 ? ById(f.Helper) : null;
        if (hero != null && (hero.Person!.Party != party || hero.Person.Wounded))
        {
            if (f.Turn == 2) Record(News("fixed hero", 3, Importance.Major), $"{hero.FullName} has attacked {m.FullName} to help {c.FullName}, and nobody had told {m.Name} that this one was not part of it. {c.Name} has carried {hero.Name} home, and has been thanked for it", c);
            (f.Helper, f.Turn) = (0, 0);
            TurnBack(party, "somebody had taken it seriously");
            return false;
        }
        if (hero != null && (FloorOf(hero.Y) != FloorOf(c.Y) || Dist(hero, c) > 7) && TickCount - party.Started < 3L * Def.TicksPerDay) { if (c.Goal != Goal.Rest) SetGoal(c, Goal.Rest); return true; }
        if (f.Turn == 2)
        {
            if (TickCount - f.TurnSince > 300) { f.Turn = 3; return true; }
            SetGoal(c, Goal.Rest); // does not know where to look
            return true;
        }
        if (FloorOf(m.Y) != FloorOf(c.Y) || Dist(c, m) > 2)
        {
            if (FloorOf(m.Y) == FloorOf(c.Y) && Dist(c, m) < 14 && m.Hidden) LeaveBurrow(m);
            if (FloorOf(m.Y) == FloorOf(c.Y) && Dist(c, m) < 14 && m.Goal is Goal.Wander or Goal.Rest or Goal.Idle or Goal.Graze) SetGoal(m, Goal.Rest); // is waiting already
            if (c.Goal == Goal.Travel && c.Path is { Count: > 0 } && !Rng.Chance(0.12)) return true;
            if (!TravelTo(c, m.X, m.Y, 60000)) Wander(c);
            return true;
        }
        if (hero != null && f.Turn == 0)
        {
            double what = Rng.NextDouble();
            (f.Turn, f.TurnSince) = (what < 0.4 ? 1 : what < 0.7 ? 2 : 3, TickCount);
            if (f.Turn == 1) { Confess(f, c, m, hero, party); return false; }
            if (f.Turn == 2) return true;
        }
        foreach (var (a, b) in new[] { (c, m), (m, c) }) { a.StagedUntil = TickCount + 90; a.StagedWith = b.Id; ThinkOnStage(a); }
        return true;
    }

    /// <summary>For both of them, while it lasts.</summary>
    private void ThinkOnStage(Creature c)
    {
        var other = ById(c.StagedWith);
        // Somebody has not been told.
        bool real = c.LastAttacker is { Alive: true } foe && foe != other && TickCount - c.LastHurt < 20;
        if (other == null || real || Dist(c, other) > 8) { c.StagedUntil = 0; if (other != null) other.StagedUntil = 0; return; }
        SetGoal(c, Goal.Fight);
        c.Target = other;
    }

    /// <summary>A blow that looks like one.</summary>
    private void PlayBlow(Creature c)
    {
        if (c.Target is not { } o) return;
        if (Dist(c, o) > 1) { StepTowards(c, o.X, o.Y); return; }
        if ((TickCount + c.Id) % 12 != 0) return;
        Show("hit", o.X, o.Y);
        if (c.HasBolt) Bolts.Add(new Bolt(c.X, c.Y, o.X, o.Y, Element.Light, TickCount));
    }

    private void EndOfShow(Creature either)
    {
        int id = either.StagedWith;
        var other = ById(id);
        (either.StagedUntil, either.StagedWith) = (0, 0);
        SetGoal(either, Goal.Idle);
        if (other == null) return;
        (other.StagedUntil, other.StagedWith) = (0, 0);
        SetGoal(other, Goal.Idle);
        if (FixedFightOf(either) is not { } f || ById(f.Person) is not { } c || ById(f.Monster) is not { } m || Town is not { } t) return;
        f.Shows++;
        ShowsPlayed++;
        Trusts(c, m);
        GainFame(c, f.Theatre ? 2 : 3);
        if (!f.Theatre) Gossip(m, 0.7);
        double purse = Math.Min(t.Gold, 6 + Math.Min(14, f.Shows * 1.5));
        t.Gold -= purse;
        Earned(c, purse);
        Eat(m, m.MaxEnergy * 0.4); // half of the purse, in ham
        GainXp(c, 3);
        GainXp(m, 3);
        if (OpenOn(WagerKind.Show, f.Id) is { } bet) { Void(bet, "Neither of them has fallen, again"); f.Doubt += 0.06; }
        if (f.Helper > 0 && ById(f.Helper) is { } hero && Dist(hero, c) < 20)
        {
            hero.Log(TickCount, $"Has looked for an opening for a whole hour, to help {c.Name} against {m.Name}. There was none. One of the two was always in the way");
            c.Log(TickCount, $"Fought {m.Name} with {hero.Name} beside them. Has had to push {hero.Name} aside four times, and has called it teamwork");
            f.Doubt += 0.1;
        }
        (f.Helper, f.Turn) = (0, 0);
        if (c.Person?.Party is { } party) TurnBack(party, "the fight was over");
        int floor = FloorNumber(FloorOf(m.Y));
        if (f.Shows == 1)
            Record(News("fixed fight", 4), Vary([
                $"{c.FullName} and {m.FullName}, {A(m.Kind.ToLowerInvariant())}, have fought on floor {floor} until neither of them could stand, and nobody has won. {t.Name} talks about nothing else. The two had practised the fall beforehand, on moss",
                $"In {t.Name} they drink to {c.FullName}, who has stood up to {m.FullName}, {A(m.Kind.ToLowerInvariant())}, for a whole hour. On floor {floor} {m.Name} has counted its bruises and found none. It was well agreed",
                $"{c.FullName} and {m.FullName}, {A(m.Kind.ToLowerInvariant())}, have met on floor {floor} for the fight of the year. It had everything: a fall, a second fall, and a pause in which both of them whispered. {t.Name} has heard about everything except the whispering"]), c);
        else if (f.Theatre) { if (f.Shows % 6 == 0) c.Log(TickCount, $"{Ordinal(f.Shows).Capital()} evening with {m.Name}. Somebody has thrown a flower. {m.Name} has eaten it, and there was applause"); }
        else if (f.Shows % 5 == 0)
            Record(News("fixed again", 3, Importance.Normal, Importance.Minor), $"{Ordinal(f.Shows).Capital()} fight between {c.FullName} and {m.FullName}, and still nobody has won. In {t.Name} children play it on the square. Whoever has to be {m.Name} is allowed to roar", c);
        else if (f.Shows == 3)
        {
            c.Log(TickCount, $"Fought {m.Name} again. {m.Name} has suggested a longer pause before the last blow. It was right about that");
            m.Log(TickCount, $"Fought {c.Name} again, with a new roar. It was meant to be frightening. {c.Name} has laughed, and had to cough");
        }
        f.Doubt += 0.025;
        if (f.Shows >= 3 && !f.Theatre && Rng.Chance(Math.Min(0.3, f.Doubt))) FoundOut(t, f, c, m);
    }

    private void FoundOut(Town t, FixedFight f, Creature c, Creature m)
    {
        c.Person!.Fame *= 0.6;
        string who = Creatures.Where(o => o != c && o.Alive && o.Person is { Job: "" } && InTown(o)).MaxBy(o => o.Mind)?.Name ?? "Somebody";
        if (m.VictimsOfGuild > 0)
        {
            // It is not funny for everybody.
            f.Ended = "It has come out, and nobody has laughed";
            Record(News("fixed found", 4), $"The fights of {c.FullName} and {m.FullName} were agreed, all {Number(f.Shows)} of them. {who} has seen them sit together afterwards. {m.Name} has also killed {(m.VictimsOfGuild == 1 ? "one member" : $"{Number(m.VictimsOfGuild)} members")} of the guild, and that was not agreed. For a week nobody in {t.Name} has spoken to {c.Name}", c);
            c.Log(TickCount, $"It has come out. Has been asked at the guild how one can laugh with something that has killed {(m.VictimsOfGuild == 1 ? "one of them" : $"{Number(m.VictimsOfGuild)} of them")}, and did not know");
            return;
        }
        if (Rng.Chance(0.55))
        {
            f.Theatre = true;
            Record(News("fixed theatre", 3), $"{who} has found out that {c.FullName} and {m.FullName} only pretend. {t.Name} was angry for two days. On the third somebody asked when the next one is, and the inn sells cushions now", c);
            c.Log(TickCount, $"Everybody knows about {m.Name} now, and everybody comes. Has asked for a curtain");
            m.Log(TickCount, "The small ones know. They come all the same, and sit down, and it has never had so many of them so close without anybody running");
            return;
        }
        f.Ended = "It has come out";
        Record(News("fixed found", 4), $"{who} has looked at the wounds of {c.FullName} after the {Ordinal(f.Shows)} fight with {m.FullName}, and has wiped them off with a wet cloth. {c.Name} has given back what was left of the money. That was a cloth, too", c);
        c.Log(TickCount, $"It has come out. Has gone down once more to tell {m.Name}, who had already warmed up");
        m.Log(TickCount, $"{c.Name} came without a sword and said that it is over. They shared the ham");
    }

    /// <summary>The hero had come to help.</summary>
    private void Confess(FixedFight f, Creature c, Creature m, Creature hero, Party party)
    {
        f.Ended = $"{hero.Name} had wanted to help";
        Remember(hero, m, 0.6, Cause.Staged);
        Remember(hero, c, 0.3, Cause.Comrade);
        c.Person!.Fame *= 0.8;
        TurnBack(party, "there was nothing to fight about");
        Record(News("fixed helped", 4), $"{hero.FullName} had come along to help {c.FullName} against {m.FullName}, and had already drawn the sword when {c.Name} said that there was something they should talk about. All three of them have sat there for a while. {hero.Name} has promised not to tell, and has told everybody", c);
    }

    /// <summary>One of the two has died. The other one knows what to do on that day, and has nobody to do it with.</summary>
    private void PartnerFell(Creature dead, Creature? killer)
    {
        if (FixedFightOf(dead) is not { } f) return;
        f.Ended = $"{dead.Name} has died";
        if (ById(f.Other(dead.Id)) is not { } left) return;
        (left.StagedUntil, left.StagedWith) = (0, 0);
        if (f.Shows == 0) { left.Log(TickCount, $"{dead.Name} is dead. They had agreed on everything, and had not begun yet"); return; }
        if (killer != null && killer.Id == f.Helper && dead.Id == f.Monster)
        {
            Record(News("fixed killed", 4), $"{killer.FullName} has come to help {left.FullName} and has killed {dead.FullName} with one blow, a very good one. {left.Name} has said thank you. It took {left.Name} a long time to say it, and {killer.Name} thinks that it was the wounds", left);
            left.Log(TickCount, $"{dead.Name} had already begun to fall, as they had practised, when {killer.Name} struck. Has carried on with the scene to the end, alone");
            return;
        }
        if (killer == left)
        {
            Record(News("fixed killed", 4), $"{left.FullName} has killed {dead.FullName}, with whom everything had been agreed. It was dark, or it was loud, and one of the two had not given the sign. {left.Name} does not talk about it", left);
            return;
        }
        string t0 = Town?.Name ?? "The town";
        if (dead.Id == f.Person)
            Record(News("fixed alone", 4), Vary([
                $"{dead.FullName} is dead{(killer != null ? $", killed by {killer.FullName}, who had not rehearsed" : "")}. On the day of their next fight {left.FullName} has come to the usual place, has waited, and has roared once, not very loud",
                $"{dead.FullName} is dead{(killer != null ? $", and it was {killer.FullName}, and it was real" : "")}. {left.FullName}, who had fallen before {dead.Name} {Counts(f.Shows)}, has gone through the whole fight alone, with a stone in the other part",
                $"{t0} has buried {dead.FullName}, who had fought {left.FullName} {Counts(f.Shows)} and had never been hurt. Beside the stone lies half a ham. Nobody has seen who brought it"]), left);
        else
            Record(News("fixed alone", 4), Vary([
                $"{dead.FullName} is dead, and {t0} congratulates {left.FullName}, who had fought it {Counts(f.Shows)}. {left.Name} has gone to bed without eating, and nobody has understood it",
                $"Somebody has told {left.FullName} at the inn that {dead.FullName} is dead, and has bought a round on it. {left.Name} has drunk to {dead.Name}, longer than the others, and has gone home without the hat",
                $"{dead.FullName} is dead{(killer != null ? $". {killer.FullName} has done in earnest what {left.FullName} had only pretended {Counts(f.Shows)}" : "")}. {left.Name} still practises the fall now and then, in the yard. People think that it is the knee"]), left);
    }

    /// <summary>What stands in the chronicle and must not stand in the paper: the town does not know that the two only pretend.</summary>
    private static bool OnlyWeKnow(string text) => text.Contains("It was well agreed") || text.Contains("practised the fall") || text.Contains("except the whispering") || text.Contains("nobody has understood it") || text.Contains("in the other part")
        || text.Contains("had only pretended") || text.Contains("who had not rehearsed") || text.Contains("It took ") && text.Contains("a long time to say it");

    private static string Counts(int n) => n == 1 ? "once" : n == 2 ? "twice" : $"{Number(n)} times";
}
