namespace IsekaiSim;

/// <summary>
/// The first defeat is a lesson: whoever goes down is left for dead, and comes home carried or limping. The second one within
/// half a year is the end. So people are here long enough to have friends, enemies and a table of their own at the inn.
/// </summary>
public sealed partial class World
{
    /// <summary>Days in bed after a defeat, and years until luck has forgotten the last time.</summary>
    private const double WoundDays = 10, LuckReturns = 0.6;
    /// <summary>How often somebody survives a first defeat: with friends close by, and alone.</summary>
    private const double CarriedHome = 0.95, LimpsHome = 0.8;
    /// <summary>From so many dead members on the guild does not send just anybody any more.</summary>
    private const int Feared = 3;

    /// <summary>How many adventurers have come home from a fight they had lost.</summary>
    public int LeftForDead { get; private set; }

    /// <summary>Called instead of a death. True if the monster turns away from somebody who still breathes.</summary>
    private bool OnlyWounded(Creature? by, Creature v)
    {
        if (v.Person is not { Job: "" } p || Town == null || !HasTown || InTown(v) || v.Captor != null || v.Oath != null) return false;
        if (p.Wounded) { v.Hp = Math.Max(1, v.Hp); return true; }
        if (p.BeatenAt > 0 && TickCount - p.BeatenAt < LuckReturns * Def.DaysPerYear * Def.TicksPerDay) return false;
        // Between those who owe each other a life nobody turns away.
        if (by != null && (Owed(v, by) || Owed(by, v))) return false;
        var friend = p.Party?.Members.Find(m => m != v && m.Alive && m.Person is { Wounded: false } && Dist(m, v) <= 12);
        if (!Rng.Chance(friend != null ? CarriedHome : LimpsHome)) return false;

        LeftForDead++;
        (p.Wounded, p.BeatenAt) = (true, TickCount);
        (v.Hp, v.Poison, v.Energy) = (Math.Max(1, v.MaxHp * 0.15), 0, Math.Max(v.Energy, v.MaxEnergy * 0.5));
        v.StunnedUntil = TickCount + (friend != null ? 20 : 90);
        SetGoal(v, Goal.Rest);
        v.LastAttacker = null;
        foreach (var o in Creatures)
        {
            if (o == v || o.Target != v && o.LastAttacker != v) continue;
            if (o.LastAttacker == v) o.LastAttacker = null;
            if (o.Target == v) { o.Target = null; o.Goal = Goal.Idle; }
        }
        string where = FloorText(FloorOf(v.Y)), home = friend != null
            ? Pun([$"{friend.Name} is carrying them home", $"{friend.Name} has them over the shoulder and is not stopping", $"{friend.Name} pulled them out by the collar"])
            : Pun(["They are on their feet again, and it is a long way to the stairs", by != null ? "It was wrong about that" : "They have opinions about traps now", "They have decided to walk home, slowly"]);
        if (by != null)
        {
            Remember(v, by, -0.8, Cause.NearlyKilled);
            GainXp(by, 3 + v.TotalLevel);
            if (by.Notable) by.Log(TickCount, $"Left {v.FullName} for dead");
        }
        Record(v.Notable || by is { Notable: true } ? News("left for dead", 3) : Importance.Minor, by != null ? $"{by.FullName} has left {v.FullName} for dead on {where}. {home}" : $"{v.FullName} went down on {where}, and nobody was there to finish it. {home}", v);
        NoteLoss(by, 0.5);
        Town.Danger[FloorNumber(FloorOf(v.Y))] = Town.Danger.GetValueOrDefault(FloorNumber(FloorOf(v.Y))) + 0.5;
        // Those who came for this one enemy finish it first, as long as enough of them are standing.
        if (p.Party is { } party && !(by != null && CameFor(party, by) && by.Hp < by.MaxHp * 0.6 && party.Members.Count(m => m.Person is { Wounded: false }) >= 2)) TurnBack(party, $"{v.Name} could not go on");
        return true;
    }

    private static bool Owed(Creature a, Creature b) => a.Memories.Exists(m => m.Id == b.Id && m.Feeling <= Hatred && m.Cause is Cause.KilledKin or Cause.Told);

    /// <summary>Nobody takes notice of them, and they take notice of nothing but the way, and of soup.</summary>
    private void LimpHome(Creature c)
    {
        c.Energy = Math.Max(c.Energy, c.MaxEnergy * 0.4);
        // Somebody down here sells soup, and does not ask who has won.
        if (Shops.Count > 0 && c.Person!.Gold >= 9 && c.Hp < c.MaxHp * 0.7)
        {
            if (VisitShop(c)) return;
            if (Shops.Find(s => s.Keeper.Alive && Dist(s.X, s.Y, c.X, c.Y) is > 4 and < 60) is { } stall
                && (c.Goal == Goal.Travel && c.Path is { Count: > 0 } && c.Path[0] == stall.Y * W + stall.X || TravelTo(c, stall.X, stall.Y, 20000))) return;
        }
        GoToTown(c);
    }

    /// <summary>The priest has done what can be done. The rest is soup and time.</summary>
    private void PutToBed(Creature c, PersonInfo p)
    {
        p.Wounded = false;
        p.BusyUntil = TickCount + 2L * Def.TicksPerDay;
        p.RestUntil = TickCount + (long)(WoundDays * Def.TicksPerDay);
        var enemy = c.Memories.Where(m => m.Feeling <= Hatred && m.Cause == Cause.NearlyKilled).MaxBy(m => m.Tick);
        c.Log(TickCount, enemy != null ? $"In bed for ten days, with a view of the ceiling. It looks like {enemy.Name}" : "In bed for ten days, with a view of the ceiling");
    }

    // ---- What the guild has learned from it ----

    /// <summary>How strong a party is against a single enemy. Several who stand together count for more than their sum.</summary>
    private static double Force(IEnumerable<Creature> members)
    {
        double sum = 0;
        int n = 0;
        foreach (var m in members) { sum += m.Threat0 * Skill(m); n++; }
        return sum * n;
    }

    /// <summary>The rank the guild wants to see for a quest. Whoever has killed several members is not left to beginners.</summary>
    private static int RankFor(Quest q) => q is { Kind: QuestKind.Bounty, Wanted: { VictimsOfGuild: >= Feared } w } ? Math.Clamp(Math.Max(q.Rank, 1 + w.VictimsOfGuild / Feared), 0, 5) : q.Rank;

    /// <summary>For somebody the guild fears, the rank must be high or the table full, and in any case there must be no doubt who is stronger.</summary>
    private static bool MayTake(Party party, Quest q)
    {
        int best = party.Members.Max(m => m.Person!.Rank);
        if (q.Kind != QuestKind.Bounty || q.Wanted is not { } w) return best >= q.Rank;
        if (w.VictimsOfGuild < Feared) return best >= q.Rank && Force(party.Members) > w.Threat0 * 1.5 && party.Members.Sum(m => m.Threat0 * Skill(m)) * 1.35 > w.Threat0; // nobody takes a bounty from which they would run
        return best >= q.Rank && (best >= RankFor(q) && party.Members.Count >= 3 || party.Members.Count >= 5) && Force(party.Members) > w.Threat0 * Superior;
    }

    /// <summary>True if one of those the guild is afraid of lives there, and the party is not the one to look for it.</summary>
    private bool TerrorOn(int floor, Party party) => Town!.Quests.Exists(q => q is { Kind: QuestKind.Bounty, Wanted: { Alive: true, VictimsOfGuild: >= Feared } w } && FloorNumber(FloorOf(w.Y)) == floor && !MayTake(party, q));

    private static bool Owes(Party party, Creature? enemy) => enemy is { Alive: true, Person: null } && party.Members.Exists(m => FeelingFor(m, enemy) <= Hatred);

    /// <summary>Somebody at the table has an unpaid bill. The floor it leads to, or -1.</summary>
    private int FloorOfRevenge(Party party, int deepest)
    {
        foreach (var m in party.Members)
            foreach (var old in m.Memories)
            {
                if (old.Feeling > Hatred || Creatures.Find(o => o.Id == old.Id) is not { Alive: true, Person: null } enemy || Force(party.Members) < enemy.Threat0 * Superior) continue;
                int floor = FloorNumber(FloorOf(enemy.Y));
                if (floor < 1 || floor > deepest || ClosedFor(floor)) continue;
                m.Log(TickCount, $"Goes back down for {enemy.FullName}");
                return floor;
            }
        return -1;
    }

    // ---- Closed floors ----

    /// <summary>A floor is closed after so many losses to one and the same enemy, and for so many days the first time. Those who came home hurt count half.</summary>
    private const double LossesUntilClosed = 4, ClosedDays = 40;
    /// <summary>How much stronger than a feared enemy a party has to be.</summary>
    private const double Superior = 4;

    /// <summary>A loss is written on the slate of whoever caused it.</summary>
    private void NoteLoss(Creature? by, double weight)
    {
        if (Town == null || by is not { Person: null, Alive: true } || by.Colony != null) return;
        Town.Tolls[by.Id] = Town.Tolls.GetValueOrDefault(by.Id) + weight;
    }

    /// <summary>True if the guild sends nobody there. What lies below can only be reached if a waystone leads past the closed floor.</summary>
    /// <summary>The board across the stairs to a floor, if there is one.</summary>
    public ClosedFloor? BoardAt(int floor) => Town?.Closed.Find(k => !k.Open && k.Until > TickCount && k.Who.Alive && FloorOf(k.Who.Y) == floor && FloorNumber(floor) > 1);

    private bool ClosedFor(int floor) => Town!.Closed.Exists(k => k.Until > TickCount && k.Who.Alive && FloorNumber(FloorOf(k.Who.Y)) is var there && there > 1 && (floor == there || floor > there && !Waystones.Exists(t => FloorNumber(FloorOf(t / W)) > there)));

    /// <summary>When one monster takes too many, the guild stops feeding it. It nails a board over the stairs and waits for somebody better.</summary>
    private void ClosureDay(Town t)
    {
        foreach (var k in t.Closed.ToList())
        {
            if (k.Who.Alive && TickCount < k.Until) continue;
            if (!k.Who.Alive) { t.Closed.Remove(k); if (k.Until > TickCount) Record(News("floor open", 2), $"{k.Who.FullName} is dead, and the board at the stairs to floor {k.Floor} has come down. Somebody has made a table out of it"); continue; }
            if (k.Open) continue;
            k.Open = true;
            Record(Importance.Normal, $"The guild of {t.Name} has taken the board off the stairs to floor {k.Floor}. Nobody has asked {k.Who.Name}");
        }
        foreach (int id in t.Tolls.Keys.ToList())
        {
            if (t.Tolls[id] >= LossesUntilClosed && Creatures.Find(c => c.Id == id) is { Alive: true } who && FloorNumber(FloorOf(who.Y)) > 1)
            {
                var k = t.Closed.Find(k => k.Who == who);
                bool again = k != null;
                if (k == null) t.Closed.Add(k = new ClosedFloor { Who = who });
                if (again && !k.Open) continue;
                k.Times++;
                k.Open = false;
                k.Floor = FloorNumber(FloorOf(who.Y));
                k.Until = TickCount + (long)(ClosedDays * k.Times * Def.TicksPerDay);
                t.Tolls[id] = 0;
                string what = who.VictimsOfGuild == 0 ? "has sent home everybody who went to look" : $"has killed {who.VictimsOfGuild} of its members";
                Record(News("floor closed", 3, Importance.Historic, Importance.Major), again
                    ? $"Floor {k.Floor} is closed again. {who.FullName} is still there, and the guild of {t.Name} has bought longer nails"
                    : $"The guild of {t.Name} has closed floor {k.Floor}. {who.FullName}, {A(who.Kind.ToLowerInvariant())}, {what}, and there is a board across the stairs now. It says: not today", who);
                continue;
            }
            if ((t.Tolls[id] *= 0.98) < 0.1) t.Tolls.Remove(id);
        }
    }

    /// <summary>Somebody good enough has read the bounty and not laughed.</summary>
    private void SetOutForTheFeared(Party party)
    {
        if (party.Quest is not { Kind: QuestKind.Bounty, Wanted: { VictimsOfGuild: >= Feared } w }) return;
        if (News("feared hunt", 3) == Importance.Major) Record(Importance.Major, $"{party.Leader.FullName} and {party.Members.Count - 1} others go down together for {w.FullName}. They have slept well, paid their bills and sharpened everything twice", party.Leader);
    }

    // ---- In the fight ----

    /// <summary>What a blow does at least. Masters know where to put the blade, however thick the hide and however large the beast is.</summary>
    private static double Least(Creature a, Creature v, double blow) => a.Person?.Class is not { } k ? 1
        : Math.Max(1, Math.Max(blow * (0.05 + 0.07 * k.Tier), k.Tier >= 3 && v.Person == null ? v.MaxHp * (0.055 + 0.006 * k.Tier) : 0));

    /// <summary>What a blow does at most. Who has mastered several classes does not fall to a single one: there is time to step back.</summary>
    private static double Most(Creature a, Creature v, double damage) => a.Person == null && v.Person?.Class is { Tier: >= 2 and var tier } ? Math.Min(damage, v.MaxHp * (tier == 2 ? 0.5 : tier == 3 ? 0.22 : 0.18)) : damage;

    /// <summary>What somebody adds to a party. A master is worth more than the numbers say.</summary>
    private static double Skill(Creature m) => 0.7 + 0.2 * (m.Person?.Class?.Tier ?? 1);

    /// <summary>True for a party that has come for exactly this enemy, and knew what it was doing.</summary>
    private static bool CameFor(Party party, Creature? enemy) => enemy != null && party.Quest is { Kind: QuestKind.Bounty, Complete: false } q && q.Wanted == enemy;

    /// <summary>The share of its own life at which somebody leaves a fight. Nobody who has come so far goes home when it is almost over.</summary>
    private static double StepsBackAt(Party party, Creature enemy) => !CameFor(party, enemy) ? 0.45 : enemy.Hp > enemy.MaxHp * 0.35 ? 0.35 : 0.1;

    /// <summary>True if an enemy is too much for somebody and those who stand by them.</summary>
    private static bool TooStrong(Creature c, Party party, Creature enemy)
    {
        double sum = 0;
        int n = 0;
        foreach (var m in party.Members)
            if (m.Alive && m.Floor == c.Floor && m.Person is { Wounded: false } && Math.Max(Math.Abs(m.X - c.X), Math.Abs(m.Y - c.Y)) <= 9) { sum += m.Threat * Skill(m); n++; }
        // A pack counts, not only the one in front. Colonies have that in their numbers already.
        double pack = enemy.Colony != null ? 1 : 1 + 0.35 * Math.Min(enemy.NearKin, 6);
        return enemy.Threat * pack > sum * (CameFor(party, enemy) ? 1.8 : 1) * (0.7 + 0.06 * n) * (0.8 + 0.5 * c.Personality.Bravery);
    }
}
