namespace IsekaiSim;

public enum PromiseKind { Winter, Gift, Enemy, Home }

/// <summary>One small promise to one being. It bends luck, never the rules.</summary>
public sealed class Promise
{
    public required PromiseKind Kind { get; init; }
    public required int Who { get; init; }
    /// <summary>The enemy it is about, if it is about one. Fate keeps both of them until they have met.</summary>
    public int Other { get; init; }
    public string Name { get; init; } = "";
    public long Since { get; init; }
    public long Until { get; init; }
    /// <summary>How often luck has already been bent for it.</summary>
    public int Bent { get; internal set; }
    /// <summary>"" while it is open, then what became of it.</summary>
    public string Outcome { get; internal set; } = "";
    public bool Kept { get; internal set; }
}

/// <summary>Once a year somebody who only watches may give their word. The chronicle does not know whose word it was.</summary>
public sealed partial class World
{
    public List<Promise> Promises { get; } = [];
    public readonly record struct PromiseChoice(int Who, PromiseKind Kind);
    public Promise? OpenPromise => Promises.Count > 0 && Promises[^1].Outcome == "" ? Promises[^1] : null;

    /// <summary>The day from which on the next promise can be made. 0 if it is possible now.</summary>
    public long NextPromise => Promises.Count == 0 || TickCount >= Promises[^1].Since + (long)Def.DaysPerYear * Def.TicksPerDay ? 0 : Promises[^1].Since + (long)Def.DaysPerYear * Def.TicksPerDay;

    /// <summary>What it would say, and why it is not possible, or "".</summary>
    public (string Words, string Hint, string Problem) PromiseText(PromiseKind kind, Creature c)
    {
        string problem = NextPromise > 0 ? $"One promise a year. The next one is possible from {DateText(NextPromise).Replace("Day", "day")}" : !c.Alive ? "It is too late for promises" : c.Species.Untouchable ? "It does not need your help" : "";
        switch (kind)
        {
            case PromiseKind.Winter:
                return ("You will not die this year", "Blows that should kill it do not, a few times, and it finds something to eat when it has nothing. Old age does not listen to promises.", problem != "" ? problem : c.LifespanTicks - (TickCount - c.BirthTick) < (long)Def.DaysPerYear * Def.TicksPerDay ? "It is too old. This would be a lie" : "");
            case PromiseKind.Gift:
                return ("Your child will have a gift", "The next child it has within two years is born with a rare skill.", problem != "" ? problem : c.Species.Undead || c.Species.Rooted || c.Person is { Job: "" } || c.Species.Reproduction.Mode is not ("birth" or "split" or "spores") ? "There will be no child" : "");
            case PromiseKind.Enemy:
                bool any = c.RivalId > 0 || c.Memories.Exists(m => m.Feeling <= Hatred && ById(m.Id) != null);
                return ("You will meet your enemy", "Whoever it hates most, or its rival, comes this way within a year. What happens then is up to the two of them.", problem != "" ? problem : c.Species.Rooted || c.Person is { Resident: true } ? "It does not leave this place" : any ? "" : "It has no enemy");
            default:
                return ("You will come home", "Whatever happens on the next way down: they come back up. Nobody has said in which condition.", problem != "" ? problem : c.Person is not { Job: "" } ? "This is for people who go down" : "");
        }
    }

    /// <summary>Gives the word. Returns what to tell the one who gave it.</summary>
    public GodAnswer MakePromise(PromiseKind kind, Creature c)
    {
        var (words, _, problem) = PromiseText(kind, c);
        if (problem != "") return new GodAnswer(false, problem);
        _aim = c;
        if (CardSays(GodPower.Blessings) is { } no) return new GodAnswer(false, no);
        CardCounts(null);
        var foe = kind == PromiseKind.Enemy ? EnemyOf(c) : null;
        if (foe != null) foe.Promised = true;
        Promises.Add(new Promise { Kind = kind, Who = c.Id, Other = foe?.Id ?? 0, Name = c.Name, Since = TickCount, Until = TickCount + (kind == PromiseKind.Gift ? 2L : 1L) * Def.DaysPerYear * Def.TicksPerDay });
        if (Promises.Count > 60) Promises.RemoveAt(0);
        c.Promised = true;
        c.Log(TickCount, c.Mind >= 6 || c.Person != null ? "Stopped in the middle of a step, as if somebody had said something. There was nobody there" : "Lifted its head, and listened for a moment");
        return new GodAnswer(true, $"\"{words}.\" {c.Name} will never know who has said it.");
    }

    private Creature? EnemyOf(Creature c) => c.RivalId > 0 ? ById(c.RivalId) : c.Memories.Where(m => m.Feeling <= Hatred).OrderBy(m => m.Feeling).Select(m => ById(m.Id)).FirstOrDefault(o => o != null);

    private Promise? PromiseTo(Creature c, PromiseKind kind) => c.Promised && OpenPromise is { } p && p.Who == c.Id && p.Kind == kind ? p : null;

    private void EndPromise(Promise p, bool kept, string how)
    {
        (p.Kept, p.Outcome) = (kept, how);
        foreach (var c in Creatures) if (c.Id == p.Who || c.Id == p.Other) c.Promised = false;
        if (kept) LuckIsNoticed(p, Creatures.Find(c => c.Id == p.Who));
    }

    /// <summary>A blow that should have ended it. True if luck had other plans.</summary>
    private bool LuckHolds(Creature c, Creature? by)
    {
        var p = PromiseTo(c, PromiseKind.Winter) ?? PromiseTo(c, PromiseKind.Home);
        if (p == null && c.Promised && OpenPromise is { Kind: PromiseKind.Enemy } meet && (meet.Who == c.Id || meet.Other == c.Id) && by?.Id != meet.Who && by?.Id != meet.Other) p = meet;
        if (p == null || p.Bent >= (p.Kind == PromiseKind.Enemy ? 16 : 6)) return false; // there are two of them to look after
        p.Bent++;
        c.Hp = c.MaxHp * 0.2;
        c.Poison = 0;
        if (by != null) { by.StunnedUntil = Math.Max(by.StunnedUntil, TickCount + 40); by.Target = null; if (by.LastAttacker == c) by.LastAttacker = null; }
        c.ShelterUntil = Math.Max(c.ShelterUntil, TickCount + Def.TicksPerDay / 3);
        c.Log(TickCount, p.Bent switch
        {
            1 => by == null ? "Should have died, and did not. There was a long silence afterwards" : $"{by.Name} slipped, in the one moment in which it mattered",
            2 => by == null ? "Was already lying down for it, and got up again" : $"A stone fell from the ceiling, right in front of {by.Name}. Stones fall. That is no proof of anything",
            3 => "Has been lucky for the third time, and has begun to turn round more often",
            _ => "Said \"thank you\" into an empty corridor",
        });
        return true;
    }

    /// <summary>Nothing to eat, and then something to eat.</summary>
    private bool LuckFeeds(Creature c)
    {
        if ((PromiseTo(c, PromiseKind.Winter) ?? PromiseTo(c, PromiseKind.Home)) is not { Bent: < 12 } p) return false;
        p.Bent++;
        c.Energy = c.MaxEnergy * 0.5;
        c.Hp = Math.Max(c.Hp, c.MaxHp * 0.4);
        c.Log(TickCount, c.Species.Undead ? "The mana was thick for an hour, just here" : "Found something to eat, exactly where there had been nothing yesterday");
        return true;
    }

    /// <summary>A newborn whose mother or father has somebody's word.</summary>
    private void LuckyBirth(Creature child, Creature? mother, Creature? father)
    {
        if (OpenPromise is not { Kind: PromiseKind.Gift } p || mother?.Id != p.Who && father?.Id != p.Who) return;
        var gifts = Content.Gifts.Where(g => g.Rarity is Rarity.Rare or Rarity.Epic && g.Allowed[child.Species.Index] && !child.Knows(g.Id)).ToList();
        if (gifts.Count == 0) return;
        var gift = Rng.Pick(gifts);
        Give(child, gift, SkillSource.Gift, 1);
        MakeNotable(child, "was born under a good star");
        child.Log(TickCount, $"Opened its eyes before the others, and knew {gift.Name}");
        EndPromise(p, true, $"{child.Name} was born with {gift.Name}");
    }

    private void PromiseDay()
    {
        if (OpenPromise is not { } p) return;
        var c = Creatures.Find(o => o.Id == p.Who);
        string year = "the year is over";
        if (c is not { Alive: true })
        {
            if (_elsewhere.Exists(e => e.Who.Id == p.Who)) return;
            bool mother = p.Kind == PromiseKind.Gift && Creatures.Exists(o => o.Alive && o.BirthDue >= 0 && o.PendingFather?.Id == p.Who);
            if (!mother) EndPromise(p, false, p.Bent > 0 ? $"{p.Name} is dead. You had bent luck {(p.Bent == 1 ? "once" : $"{Number(p.Bent)} times")}, and then it broke" : $"{p.Name} is dead. There are things that no word holds back");
            return;
        }
        if (p.Kind == PromiseKind.Home && c.Person?.Party == null && InTown(c) && c.Person!.Trips > 0 && c.LastTripHome > p.Since) { EndPromise(p, true, $"{c.Name} has come home"); return; }
        if (TickCount >= p.Until)
        {
            if (p.Kind == PromiseKind.Winter) { c.Log(TickCount, "The year is over. There is a feeling that something has been paid"); EndPromise(p, true, $"{c.Name} has lived, and {year}"); }
            else if (p.Kind == PromiseKind.Home) EndPromise(p, true, $"{c.Name} has not gone down again. That is also a way of coming home");
            else EndPromise(p, false, p.Kind == PromiseKind.Gift ? "There was no child" : "They have not met. The dungeon is large");
            return;
        }
        if (p.Kind != PromiseKind.Enemy) return;
        // The two are led towards each other, a little every few days.
        var foe = ById(p.Other);
        if (foe == null) { EndPromise(p, false, "Somebody else has met that enemy first"); return; }
        if (Dist(c, foe) <= 6 && !InTown(c)) { c.Log(TickCount, $"There stood {foe.FullName}. This day had always been on its way"); foe.Log(TickCount, $"Turned round, and there stood {c.FullName}"); EndPromise(p, true, $"{c.Name} and {foe.Name} have met"); return; }
        if (!Rng.Chance(0.75) || TickCount < c.RivalRest) return;
        foreach (var (a, b) in new[] { (foe, c), (c, foe) })
            if (a.Person == null && !a.IsGuardian && !a.Species.Rooted && a.EvolvingTo == null && a.Colony == null && a.SealedUntil == 0 && a.Captor == null && !InTown(b) && TravelTo(a, b.X, b.Y, 40000)) { if (a.Hidden) LeaveBurrow(a); a.Log(TickCount, "Went this way today, and could not have said why"); break; }
    }
}
