namespace IsekaiSim;

/// <summary>Two who have fought, both lived, and have not been able to leave it at that.</summary>
public sealed class Rivalry
{
    public required int Id { get; init; }
    public required int A { get; init; }
    public required int B { get; init; }
    public string NameA { get; internal set; } = "";
    public string NameB { get; internal set; } = "";
    public int WinsA { get; internal set; }
    public int WinsB { get; internal set; }
    public long Since { get; init; }
    public long Last { get; internal set; }
    /// <summary>From here on one of them goes to look for the other.</summary>
    internal long Next { get; set; }
    /// <summary>How it ended. Empty while it goes on.</summary>
    public string Ended { get; internal set; } = "";
    public int Bouts => WinsA + WinsB;
    public int WinsOf(int id) => id == A ? WinsA : WinsB;
    public int Other(int id) => id == A ? B : A;
    public string OtherName(int id) => id == A ? NameB : NameA;
}

/// <summary>
/// Rivals. They seek each other out once or twice a year, learn faster as long as the other one lives, let go when the other lies on the ground,
/// and do not leave the kill to anybody else.
/// </summary>
public sealed partial class World
{
    public List<Rivalry> Rivalries { get; } = [];
    private int _nextRivalry = 1;
    private long _nextRivals;
    private const int MostRivalries = 6;
    public int RivalsMade { get; private set; }

    public Rivalry? RivalryOf(Creature c) => c.RivalId <= 0 ? null : Rivalries.Find(r => r.Ended == "" && (r.A == c.Id || r.B == c.Id));

    /// <summary>For a card or a list: "2 to 1" from the side of the one who is looked at.</summary>
    public static string Score(Rivalry r, int of) => $"{r.WinsOf(of)} to {r.WinsOf(r.Other(of))}";

    /// <summary>True while both of them are still licking their wounds.</summary>
    private bool LetsRest(Creature c, Creature o) => c.RivalId == o.Id && TickCount < c.RivalRest;

    /// <summary>Called when a blow has brought somebody down to a third of its life. True if the fight ends here.</summary>
    private bool BoutEnds(Creature winner, Creature loser)
    {
        if (loser.RivalId == winner.Id && RivalryOf(loser) is { } r)
        {
            // Whoever has lost four times more than it has won has had its chances.
            if (r.WinsOf(winner.Id) - r.WinsOf(loser.Id) >= 4) return false;
            EndBout(r, winner, loser);
            return true;
        }
        if (loser.Hp <= 0 || TickCount < _nextRivals || !MayBeRival(winner) || !MayBeRival(loser) || winner.Person != null && loser.Person != null || winner.Species.LineageIndex == loser.Species.LineageIndex && winner.Person == null && !winner.Notable) return false;
        double ratio = winner.Threat0 / Math.Max(0.1, loser.Threat0);
        if (ratio is < 0.6 or > 1.6 || winner.Person?.Party?.Quest?.Wanted == loser || loser.Person?.Party?.Quest?.Wanted == winner) return false;
        if (FeelingFor(loser, winner) <= -0.9 || Rivalries.Count(x => x.Ended == "") >= MostRivalries || !Rng.Chance(0.4)) return false;
        BecomeRivals(winner, loser);
        return true;
    }

    private bool MayBeRival(Creature c) => c.Alive && c.RivalId == 0 && c.Adult && Remembers(c) && (c.Notable || c.Person is { Rank: >= 1 }) && c.Colony == null && !c.IsGuardian && c.Duel == null && c.Captor == null && c.Raid == null && c.Shop == null
        && c.Bond == Bond.None && c.SealedUntil == 0 && c.Oath == null && Rival?.Body != c && c.Person is not { Resident: true } and not { Wounded: true } && !(c.Species.Untouchable || c.Species.Rooted || c.Species.Worm || c.Species.TakesToll || c.Species.Collects || c.Species.HatesLiving);

    /// <summary>Makes two of them rivals, with the first fight already behind them. For the hand of a god and for tests, too.</summary>
    public Rivalry? BecomeRivals(Creature winner, Creature loser)
    {
        if (winner == loser || !winner.Alive || !loser.Alive || winner.RivalId != 0 || loser.RivalId != 0) return null;
        var r = new Rivalry { Id = _nextRivalry++, A = winner.Id, B = loser.Id, NameA = winner.Name, NameB = loser.Name, Since = TickCount, Last = TickCount };
        Rivalries.Add(r);
        if (Rivalries.Count > 80) Rivalries.Remove(Rivalries.Find(x => x.Ended != "") ?? Rivalries[0]);
        (winner.RivalId, loser.RivalId) = (loser.Id, winner.Id);
        _nextRivals = TickCount + 6L * Def.TicksPerDay;
        // Hatred is something else. It would not let go.
        winner.Memories.RemoveAll(m => m.Id == loser.Id);
        loser.Memories.RemoveAll(m => m.Id == winner.Id);
        RivalsMade++;
        EndBout(r, winner, loser);
        return r;
    }

    private void EndBout(Rivalry r, Creature winner, Creature loser)
    {
        bool first = r.Bouts == 0;
        if (winner.Id == r.A) r.WinsA++; else r.WinsB++;
        SettleWager(WagerKind.Bout, r.Id, winner.Id == r.A, $"{winner.Name} has won");
        r.Last = TickCount;
        r.Next = TickCount + Rng.Between(12, 26) * (long)Def.TicksPerDay;
        loser.Hp = Math.Max(loser.Hp, loser.MaxHp * 0.35);
        loser.ShelterUntil = Math.Max(loser.ShelterUntil, TickCount + Def.TicksPerDay * 2 / 3); // nobody dares to touch what the other one has left alive
        loser.Poison = 0;
        foreach (var c in new[] { winner, loser })
        {
            c.RivalRest = TickCount + (long)(1.5 * Def.TicksPerDay);
            (c.Target, c.LastAttacker, c.Path) = (null, null, null);
            SetGoal(c, Goal.Idle);
        }
        GainXp(winner, 10 + loser.TotalLevel * 2);
        GainXp(loser, 12 + winner.TotalLevel * 2.5); // one learns more from this side
        MakeNotable(winner, "has found a rival");
        MakeNotable(loser, "has found a rival");
        (r.NameA, r.NameB) = winner.Id == r.A ? (winner.Name, loser.Name) : (loser.Name, winner.Name); // both have one now
        BetOnBout(r);
        string score = $"{r.WinsOf(winner.Id)} to {r.WinsOf(loser.Id)}";
        if (first)
            Record(News("rivals", 5), Pun([
                $"{winner.FullName} had {loser.FullName} on the ground, and let go. There was only one word, and it sounds like \"again\" in every language. They are rivals from now on",
                $"{loser.FullName} should be dead. {winner.FullName} looked down for a while, stepped aside, and left the way open. That was the first fight. There will be others",
                $"{winner.FullName} and {loser.FullName} have fought until only one of them could stand, and then neither of them wanted it to be over. They are rivals from now on"]), winner);
        else
            Record(News("bout", 4, Importance.Major, Importance.Normal), Pun([
                $"{winner.FullName} and {loser.FullName} have met again. {winner.Name} has won, and it is {score} now. Both went home on foot",
                $"{Ordinal(r.Bouts).Capital()} fight between {winner.FullName} and {loser.FullName}. {winner.Name} stood at the end, {loser.Name} not quite. It is {score}",
                $"{winner.FullName} has beaten {loser.FullName}. It is {score}, and both of them know the number"]), winner);
        loser.Log(TickCount, first ? $"Lost to {winner.FullName}, and was left alive. That will not happen twice, or it will" : $"Lost to {winner.FullName}. It is {r.WinsOf(loser.Id)} to {r.WinsOf(winner.Id)}");
    }

    /// <summary>One of the two has died, whoever did it.</summary>
    private void RivalFell(Creature dead, Creature? killer)
    {
        if (RivalryOf(dead) is not { } r) return;
        int left = r.Other(dead.Id);
        dead.RivalId = 0;
        var other = Creatures.Find(c => c.Id == left);
        if (other != null) other.RivalId = 0;
        r.Last = TickCount;
        if (other is not { Alive: true }) { r.Ended = "Neither of them is left"; return; }
        if (killer == other) SettleWager(WagerKind.Bout, r.Id, other.Id == r.A, $"{other.Name} has won, for good");
        if (killer == other)
        {
            r.Ended = $"{other.Name} has won, {r.WinsOf(left) + 1} to {r.WinsOf(dead.Id)}";
            Record(News("rival won", 5), $"{other.FullName} has won against {dead.FullName}, for good this time. {other.Name} stayed beside the body for an evening, and did not look like somebody who has won", other);
        }
        else
        {
            r.Ended = $"{dead.Name} died by another hand";
            Record(News("rival lost", 5), killer != null
                ? $"{dead.FullName} has fallen to {killer.FullName}. {other.FullName} had been looking for {dead.Name} for days, and has taken this very badly"
                : $"{dead.FullName} is dead, and it was not even a fight. {other.FullName} still goes to the place where they used to meet", other);
            if (killer is { Alive: true }) Remember(other, killer, -0.9, Cause.KilledKin, $"rival {dead.Name}", 1);
        }
    }

    private void RivalDay()
    {
        foreach (var r in Rivalries)
        {
            if (r.Ended != "") continue;
            Creature? a = ById(r.A), b = ById(r.B);
            if (a == null || b == null)
            {
                // Whoever is in another world is only late.
                if (_elsewhere.Exists(e => e.Who.Id == r.A || e.Who.Id == r.B)) continue;
                r.Ended = "One of them is gone";
                if (a != null) a.RivalId = 0;
                if (b != null) b.RivalId = 0;
                continue;
            }
            // After enough fights nobody knows any more what it was about.
            if (r.Bouts >= 5 && Math.Abs(r.WinsA - r.WinsB) <= 2 && TickCount > a.RivalRest && Rng.Chance(0.03))
            {
                r.Ended = "They have stopped counting";
                (a.RivalId, b.RivalId) = (0, 0);
                a.Memories.RemoveAll(m => m.Id == b.Id);
                b.Memories.RemoveAll(m => m.Id == a.Id);
                Remember(a, b, 0.8, Cause.Peace);
                Remember(b, a, 0.8, Cause.Peace);
                Record(Importance.Major, $"{a.FullName} and {b.FullName} met again, after {Number(r.Bouts)} fights. They sat down. Nobody has heard what they talked about, but they have stopped counting", a);
                continue;
            }
            if (a.Threat0 > b.Threat0 * 3.5 || b.Threat0 > a.Threat0 * 3.5)
            {
                var (big, small) = a.Threat0 > b.Threat0 ? (a, b) : (b, a);
                r.Ended = $"{big.Name} has grown too far away";
                (a.RivalId, b.RivalId) = (0, 0);
                small.Log(TickCount, $"Has seen {big.FullName} from far away, and has understood that it is not a rivalry any more");
                big.Log(TickCount, $"Sometimes misses {small.Name}");
                continue;
            }
            if (TickCount < r.Next) continue;
            r.Next = TickCount + 2L * Def.TicksPerDay;
            foreach (var (c, o) in Rng.Chance(0.5) ? new[] { (a, b), (b, a) } : [(b, a), (a, b)])
            {
                if (c.Person != null || c.IsKeeper || c.IsGuardian || c.Pregnant || c.EvolvingTo != null || c.Hp < c.MaxHp * 0.8 || o.Hp < o.MaxHp * 0.6 || InTown(o) || Math.Abs(FloorOf(o.Y) - FloorOf(c.Y)) > 3 || c.Captor != null || c.Bond != Bond.None) continue;
                if (!TravelTo(c, o.X, o.Y, 24000)) continue;
                if (c.Hidden) LeaveBurrow(c);
                r.Next = TickCount + 6L * Def.TicksPerDay;
                c.Log(TickCount, $"Has gone to look for {o.FullName}. It is {Score(r, c.Id)}, and that cannot stay so");
                break;
            }
        }
    }

    /// <summary>The floor on which the rival of somebody in the party lives, or -1.</summary>
    private int FloorOfRival(Party party, int deepest)
    {
        foreach (var m in party.Members)
            if (m.RivalId > 0 && ById(m.RivalId) is { } o && FloorNumber(FloorOf(o.Y)) is >= 1 and var floor && floor <= deepest && !ClosedFor(floor))
            {
                m.Log(TickCount, $"Has talked the others into floor {floor}. {o.FullName} is there");
                return floor;
            }
        return -1;
    }

    /// <summary>Nobody else gets this one.</summary>
    private bool GuardRival(Creature c)
    {
        if (TickCount % 3 != 0 && c.Goal != Goal.Fight || c.Hp < c.MaxHp * 0.5 || c.Hidden || ById(c.RivalId) is not { } o || TickCount - o.LastHurt > 40 || o.Hp > o.MaxHp * 0.6 || o.LastAttacker is not { Alive: true } foe || foe == c || foe.Hidden) return false;
        if (Dist(c, o) > c.Sight || Dist(c, foe) > c.Sight || foe.Threat > c.Threat * 1.4 || foe.Person != null && c.Person != null || foe.Master == c || FeelingFor(c, foe) >= Trust || !CanSee(c.X, c.Y, foe.X, foe.Y)) return false;
        if (c.Goal != Goal.Fight || c.Target != foe)
        {
            Record(News("not yours", 3, Importance.Major, Importance.Minor), $"{c.FullName} has stepped between {o.FullName} and {foe.FullName}. That one is taken", c);
        }
        SetGoal(c, Goal.Fight);
        c.Target = foe;
        return true;
    }
}
