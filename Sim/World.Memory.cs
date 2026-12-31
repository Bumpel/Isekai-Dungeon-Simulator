namespace IsekaiSim;

public enum Cause { NearlyKilled, KilledKin, Healed, Saved, Comrade, Told, Tamed, Raised, Robbed, Traded, Talked, Shared, Peace, GotAway, Called, PointedAt, Bread, Cheated, Betted, Staged, Taught }

/// <summary>What somebody remembers about somebody else.</summary>
public sealed class Memory
{
    public required int Id { get; set; }
    /// <summary>The name it had back then.</summary>
    public string Name { get; internal set; } = "";
    /// <summary>-1 is hatred, 1 is deep trust.</summary>
    public double Feeling { get; internal set; }
    public Cause Cause { get; internal set; }
    /// <summary>Whom it is about, for example "mother Grix".</summary>
    public string About { get; internal set; } = "";
    /// <summary>How many lives the feud behind it has cost. 0 if it is none.</summary>
    public int Feud { get; internal set; }
    /// <summary>Which story of the world it belongs to, 0 for none.</summary>
    public int FeudId { get; internal set; }
    /// <summary>How often it has got away.</summary>
    public int Escapes { get; internal set; }
    internal long EscapeTick = -10000;
    public long Tick { get; internal set; }

    /// <summary>The second half of a sentence, for example "killed its mother Grix".</summary>
    public string Why => Cause switch
    {
        Cause.NearlyKilled => "nearly killed it", Cause.KilledKin => $"killed its {About}", Cause.Healed => "healed it", Cause.Saved => $"saved it from {About}",
        Cause.Comrade => "fought at its side", Cause.Told => $"killed {About}, as its parents told it", Cause.Raised => "raised it", Cause.Robbed => $"sells what belonged to {About}", Cause.Traded => "gave a fair price", Cause.Peace => "ended the feud with it", Cause.Shared => "sat beside it in the night without hunger", Cause.Talked => "talked with it through many nights", Cause.GotAway => "got away from it", Cause.Called => "called it away from its dinner", Cause.PointedAt => "pointed at it", Cause.Taught => Feeling < 0 ? "does it half an inch differently" : "taught it everything important", Cause.Staged => "knows how to fall with it", Cause.Betted => "had money on its misfortune", Cause.Cheated => "sold it a map of somewhere else", Cause.Bread => "shared a sandwich with it", _ => "offered an open hand",
    };
}

/// <summary>Creatures remember single others: who hurt them, who helped them, and who killed their mother.</summary>
public sealed partial class World
{
    private const int MostMemories = 6;
    /// <summary>From here on it is hatred or trust, and changes what somebody does.</summary>
    public const double Hatred = -0.5, Trust = 0.35;

    public int Avenged { get; private set; }
    public int LongestFeud { get; private set; }
    public int LivesSaved { get; private set; }

    /// <summary>A rat does not wonder who bit it. It takes some mind to hold a grudge.</summary>
    private static bool Remembers(Creature c) => c.Person != null || c.Mind >= 9 || c.Notable && c.Mind >= 5;

    private Memory? Remember(Creature c, Creature o, double feeling, Cause cause, string about = "", int feud = 0)
    {
        if (c == o || !c.Alive || !Remembers(c)) return null;
        if (feeling < 0) feeling *= Law.Grudges;
        var m = c.Memories.Find(m => m.Id == o.Id);
        if (m == null)
        {
            if (c.Memories.Count >= MostMemories)
            {
                var weakest = c.Memories.MinBy(x => Math.Abs(x.Feeling))!;
                if (Math.Abs(weakest.Feeling) > Math.Abs(feeling)) return null;
                c.Memories.Remove(weakest);
            }
            c.Memories.Add(m = new Memory { Id = o.Id, Cause = cause, About = about });
        }
        // The strongest reason is the one that stays.
        if (Math.Abs(feeling) >= Math.Abs(m.Feeling) || feeling < 0 && cause == Cause.KilledKin) (m.Cause, m.About) = (cause, about);
        m.Name = o.FullName;
        m.Tick = TickCount;
        m.Feud = Math.Max(m.Feud, feud);
        bool hated = m.Feeling <= Hatred;
        m.Feeling = Math.Clamp(m.Feeling + feeling, -1, 1);
        if (!hated && m.Feeling <= Hatred) c.Log(TickCount, $"Will not forget {o.FullName}, who {WhyTo(c, m)}");
        return m;
    }

    /// <summary>"killed its mother", or "killed their mother" if it is one of the people who remembers.</summary>
    private static string WhyTo(Creature c, Memory m) => c.Person == null ? m.Why : $"{m.Why} ".Replace(" its ", " their ").Replace(" it ", " them ").TrimEnd();

    private static double FeelingFor(Creature c, Creature o) => FeelingFor(c, o.Id);
    private static double FeelingFor(Creature c, int id)
    {
        foreach (var m in c.Memories) if (m.Id == id) return m.Feeling;
        return 0;
    }

    /// <summary>What the dead was to somebody, or empty.</summary>
    private static string Relation(Creature c, Creature dead) =>
        c.MotherId == dead.Id ? "mother" : c.FatherId == dead.Id ? "father"
        : dead.MotherId == c.Id || dead.FatherId == c.Id ? "child"
        : dead.MotherId >= 0 && dead.MotherId == c.MotherId ? "sibling"
        : dead.Master == c || c.Master == dead ? "companion"
        : c.Person?.Party != null && c.Person.Party == dead.Person?.Party ? "comrade" : "";

    /// <summary>Those who saw it, and those who belonged to the dead, know who did it. Called before the dead leaves its party.</summary>
    private void Mourn(Creature dead, Creature? killer)
    {
        if (killer is not { Alive: true } || killer == dead) return;
        var grudge = killer.Memories.Find(m => m.Id == dead.Id && m.Feeling <= Hatred);
        int feud = grudge is { Cause: Cause.KilledKin or Cause.Told } ? grudge.Feud + 1 : 1;
        int story = 0;
        foreach (var c in Creatures)
        {
            if (c == dead || c == killer || !c.Alive) continue;
            string who = Relation(c, dead);
            // Among people news travels home. In the wild one has to see it.
            if (who == "" || c.Person == null && Dist(c, dead) > 18) continue;
            // Whoever has a hundred young does not mourn each of them, only those who had made a name.
            if (who is "child" or "sibling" or "companion" && !dead.Notable && dead.Person == null) continue;
            if (Remember(c, killer, who is "comrade" or "sibling" ? -0.7 : -0.9, Cause.KilledKin, $"{who} {dead.Name}", feud) is not { } m) continue;
            if (story == 0) story = FeudOf(killer, dead, feud, grudge?.FeudId ?? 0);
            m.FeudId = story;
        }
    }

    /// <summary>Settles old scores after a kill, and wins friends.</summary>
    private void SettleScores(Creature killer, Creature victim)
    {
        if (killer.Memories.Find(m => m.Id == victim.Id) is { Feeling: <= Hatred } old)
        {
            killer.Memories.Remove(old);
            Avenged++;
            GainXp(killer, 10 + victim.TotalLevel * 2);
            if (old.Cause is Cause.KilledKin or Cause.Told)
            {
                LongestFeud = Math.Max(LongestFeud, old.Feud + 1);
                string more = old.Feud >= 2 ? $". The feud has now taken {old.Feud + 1} lives" : "";
                // Great news only if it was somebody of whom people have heard. A rat for a rat is noted, not sung about.
                Record(killer.Notable && victim.Notable && victim.TotalLevel >= Math.Max(8, _fame * 0.8) || old.Feud >= 3 ? News("revenge", 12) : killer.Notable && victim.Notable ? Importance.Normal : Importance.Minor,
                    $"{killer.FullName} has taken revenge on {victim.FullName}, who {old.Why.Replace("its ", killer.Person != null ? "their " : "its ")}{more}", killer);
                FirstEver(killer, "avenge");
            }
            else killer.Log(TickCount, $"Paid back {victim.FullName}, who once {WhyTo(killer, old)}");
        }
        TaleEnds(victim, killer);
        // Whoever ends a hunt makes a friend, sometimes a strange one.
        if (victim.Target is { Alive: true } saved && saved != killer && saved.Hp < saved.MaxHp * 0.6 && victim.Goal is Goal.Hunt or Goal.Fight && Dist(saved, killer) <= 8 && Remembers(saved))
        {
            LivesSaved++;
            if (saved.Person != null && killer.Person == null) killer.PeopleSaved++;
            bool strange = saved.Species.LineageIndex != killer.Species.LineageIndex;
            var m = Remember(saved, killer, strange ? 0.45 : 0.3, Cause.Saved, victim.Name);
            if (m is { Feeling: >= Trust } && strange && saved.Species.Hunts[killer.Species.Index]) saved.Log(TickCount, $"Was saved by {killer.FullName}, of all creatures");
        }
    }

    public int FriendsHelped { get; private set; }

    /// <summary>Whoever trusts somebody does not stand by when they are attacked. True if it joins the fight.</summary>
    private bool DefendFriend(Creature c)
    {
        if (!c.Adult || c.Hp < c.MaxHp * 0.35 || c.Hidden || c.Species.Rooted || c.Captor != null) return false;
        foreach (var m in c.Memories)
        {
            if (m.Feeling < Trust) continue;
            Creature? friend = null;
            foreach (var o in Creatures) if (o.Id == m.Id) { friend = o; break; }
            if (friend is not { Alive: true } || TickCount - friend.LastHurt > 40 || friend.LastAttacker is not { Alive: true } foe || foe == c || foe.Hidden || Dist(c, friend) > c.Sight || Dist(c, foe) > c.Sight) continue;
            // Not against the own kin, and not against another friend. For the rest courage decides.
            if (foe.Species.LineageIndex == c.Species.LineageIndex || foe.Person != null && c.Person != null || FeelingFor(c, foe) >= Trust || foe.Threat > c.Threat * (0.8 + c.Personality.Bravery) || !CanSee(c.X, c.Y, foe.X, foe.Y)) continue;
            if (c.Goal != Goal.Fight || c.Target != foe) { FriendsHelped++; if (friend.Person != null && c.Person == null && friend.Hp < friend.MaxHp * 0.7) c.PeopleSaved++; c.Log(TickCount, $"Could not watch, and helped {friend.Name} against {foe.Name}"); }
            SetGoal(c, Goal.Fight);
            c.Target = foe;
            return true;
        }
        return false;
    }

    /// <summary>Parents tell their young whom to hate. This is how feuds outlive those who began them.</summary>
    private void TellGrudges(Creature child, Creature parent)
    {
        foreach (var m in parent.Memories)
            if (m.Feeling <= -0.7 && m.Cause is Cause.KilledKin or Cause.Told && Creatures.Find(c => c.Id == m.Id) is { Alive: true } enemy)
            {
                if (Remember(child, enemy, -0.6, Cause.Told, m.Cause == Cause.Told ? m.About : $"{parent.Name}'s {m.About}", m.Feud) is { } told) told.FeudId = m.FeudId;
            }
    }

    /// <summary>Ends a life as if in a fight. For tests and for the hand of a god.</summary>
    public void Slay(Creature victim, Creature killer)
    {
        Die(victim, $"being killed by {A(killer.Species.Name.ToLowerInvariant())}", killer);
        CreditKill(killer, victim);
    }

    private void MemoryDay()
    {
        HashSet<int>? living = null;
        foreach (var c in Creatures)
        {
            if (c.Memories.Count == 0) continue;
            living ??= [.. Creatures.Select(x => x.Id)];
            foreach (var m in c.Memories) m.Feeling *= m.Cause is Cause.KilledKin or Cause.Told ? 0.999 : 0.99;
            foreach (var m in c.Memories.Where(m => !living.Contains(m.Id)).ToList())
            {
                c.Memories.Remove(m);
                if (m.Feeling <= Hatred) c.Log(TickCount, $"{m.Name} is dead, but by another hand");
                else if (m.Feeling >= Trust) c.Log(TickCount, $"Has lost {m.Name}, who {WhyTo(c, m)}");
            }
            c.Memories.RemoveAll(m => Math.Abs(m.Feeling) < 0.1);
        }
    }

    /// <summary>Somebody who feels strong enough sets out to find an old enemy.</summary>
    private bool SeekRevenge(Creature c)
    {
        if (!c.Adult || c.Pregnant || c.IsGuardian || c.IsKeeper || c.Colony != null || c.Species.BoundToMana > 0 || c.Species.Rooted) return false;
        foreach (var m in c.Memories)
        {
            if (m.Feeling > -0.7 || Creatures.Find(o => o.Id == m.Id) is not { Alive: true, Hidden: false } enemy) continue;
            if (enemy.Threat0 > c.Threat0 * (0.7 + 0.6 * c.Personality.Bravery) || InTown(enemy) || Math.Abs(FloorOf(enemy.Y) - FloorOf(c.Y)) > 1) continue;
            if (!TravelTo(c, enemy.X, enemy.Y, 16000)) continue;
            if (c.Hidden) LeaveBurrow(c);
            c.Log(TickCount, $"Set out to find {enemy.FullName}, who {WhyTo(c, m)}");
            return true;
        }
        return false;
    }
}
