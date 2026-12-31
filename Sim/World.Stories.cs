namespace IsekaiSim;

/// <summary>A tale the town tells about one creature.</summary>
public sealed class Rumour
{
    public required Creature About { get; init; }
    /// <summary>How firmly the town believes it. From 3 on it begins to come true.</summary>
    public double Belief { get; internal set; }
    /// <summary>What people call it, once enough of them do.</summary>
    public string Tale { get; internal set; } = "";
}

/// <summary>Stories that begin with one small thing: a rumour, an orphan, a promise, a hand held open at the stairs.</summary>
public sealed partial class World
{
    // ---- What people say comes true ----

    private const string TaleSkill = "as_they_say";

    /// <summary>Makes the town talk about a monster.</summary>
    public void Gossip(Creature about, double belief)
    {
        if (Town == null || !about.Alive || about.Person != null || !IsNative(about.Species) || about.Species.Undead && about.Oath != null) return;
        var r = Town.Rumours.Find(r => r.About == about);
        if (r == null)
        {
            // The inn can only talk about a few things at once.
            if (Town.Rumours.Count >= 5) return;
            Town.Rumours.Add(r = new Rumour { About = about });
        }
        r.Belief = Math.Min(10, r.Belief + belief);
    }

    /// <summary>Whoever comes home tells what they have seen, and a little more.</summary>
    private void TellTales(Creature c, Party party)
    {
        foreach (var m in c.Memories)
            if (m.Cause is Cause.NearlyKilled or Cause.KilledKin && TickCount - m.Tick < 5L * Def.TicksPerDay && Creatures.Find(o => o.Id == m.Id) is { } beast)
            { Gossip(beast, (m.Cause == Cause.KilledKin ? 1.2 : 0.6) * (1.3 - c.Personality.Bravery * 0.6)); break; }
    }

    private void RumourDay()
    {
        if (Town == null || Content.Skills.Find(s => s.Id == TaleSkill) is not { } def) return;
        foreach (var r in Town.Rumours.ToList())
        {
            var c = r.About;
            r.Belief *= 0.97;
            if (!c.Alive || r.Belief < 0.4)
            {
                Town.Rumours.Remove(r);
                if (c.Alive) SetTale(c, def, 0);
                continue;
            }
            int truth = r.Belief < 3 ? 0 : (int)r.Belief - 2;
            if (truth > 0 && r.Tale == "")
            {
                int z = FloorOf(c.Y);
                string place = Rng.Chance(0.5) || Floors[z].Name == "" ? $"Floor {FloorNumber(z)}" : Floors[z].Name.StartsWith("The ") ? $"the {Floors[z].Name[4..]}" : NeedsNoArticle(Floors[z].Name) ? Floors[z].Name : $"the {Floors[z].Name}";
                r.Tale = $"the {Rng.Pick(["Demon", "Horror", "Nightmare", "Shadow", "Devourer", "Old One"])} of {place}";
                MakeNotable(c, "is on everybody's lips");
                Record(Importance.Major, $"In {Town.Name} they tell of {r.Tale}. It is only {c.FullName}, {A(c.Kind.ToLowerInvariant())}, but it has begun to feel larger", c);
                c.Title = r.Tale[4..]; // the name puts its own "the" in front
            }
            SetTale(c, def, truth);
        }
    }

    /// <summary>"The Horror of Under the Orchard", but "the Horror of the Moss Caves".</summary>
    private static bool NeedsNoArticle(string name) => name.Contains("'s ") || name.Split(' ')[0] is "Under" or "Below" or "Where" or "What" or "Never" or "Next" or "Halfway" or "First" or "Second" or "Third" or "Six" or "Nobody" or "Behind" or "Almost" or "Not";

    private void SetTale(Creature c, SkillDef def, int level)
    {
        var s = c.Find(def.Id);
        if (level == (s?.Level ?? 0)) return;
        if (level == 0) { c.Skills.Remove(s!); c.Log(TickCount, "Feels smaller. Nobody talks about it any more"); }
        else if (s == null) { if (!Give(c, def, SkillSource.Granted, level)) return; c.Log(TickCount, "Feels strange, as if it were being thought about"); }
        else
        {
            if (level == 5 && s.Level < 5 && Once(c, 5)) Record(Importance.Major, $"{c.FullName} has become what people say. Nobody in town understands how", c);
            s.Level = level;
        }
        Renew(c);
    }

    private void TaleEnds(Creature dead, Creature killer)
    {
        if (Town?.Rumours.Find(r => r.About == dead && r.Tale != "") is not { } r) return;
        Record(Importance.Major, $"{killer.FullName} has slain {r.Tale}. Looked at closely, it was {A(dead.Kind.ToLowerInvariant())}", killer);
    }

    // ---- Raised by the wrong family ----

    public int Adopted { get; private set; }

    private void OrphanDay()
    {
        if (!Rng.Chance(0.1)) return;
        HashSet<int>? living = null;
        foreach (var child in Creatures)
        {
            if (child.Adult || child.Maturity > 0.72 || child.FosterId > 0 || child.MotherId < 0 || child.Person != null || child.Colony != null || child.Species.Undead || child.Species.Reproduction.Mode != "birth" || !child.Alive) continue;
            living ??= [.. Creatures.Select(c => c.Id)];
            if (living.Contains(child.MotherId)) continue;
            Creature? mother = null;
            foreach (var o in Creatures)
                if (o.Alive && o.Female && o.Adult && o.Children > 0 && o.Species.LineageIndex != child.Species.LineageIndex && !o.Species.Undead && o.Colony == null && !o.Hidden && !o.IsGuardian
                    && Dist(o, child) <= 9 && o.Personality.Sociability > 0.55 && o.Energy > o.MaxEnergy * 0.5 && (o.Mind >= 6 || o.Person != null) && (mother == null || o.Personality.Sociability > mother.Personality.Sociability)) mother = o;
            if (mother == null || !CanSee(mother.X, mother.Y, child.X, child.Y)) continue;
            (child.FosterId, child.FosterLineage, child.FosterName) = (mother.Id, mother.Species.LineageIndex + 1, mother.FullName);
            Adopted++;
            mother.Children++;
            MakeNotable(mother, $"took in an orphaned {child.Species.Name.ToLowerInvariant()}");
            MakeNotable(child, $"was raised by {A(mother.Species.Name.ToLowerInvariant())}");
            child.Title = "Foundling";
            Record(News("foundling", 2), $"{mother.FullName}, {A(mother.Kind.ToLowerInvariant())}, has found {child.Name}, an orphaned {child.Kind.ToLowerInvariant()}, and does not eat it. It stays", child);
            return;
        }
    }

    /// <summary>Stays close to the one who took it in, and learns what that family knows. True if it is busy with that.</summary>
    private bool ThinkFoundling(Creature c)
    {
        var mother = Creatures.Find(o => o.Id == c.FosterId);
        if (mother is not { Alive: true } || c.Adult)
        {
            if (c.Adult && !c.Settled) ComeOfAge(c, mother);
            return false;
        }
        c.Energy = Math.Max(c.Energy, c.MaxEnergy * 0.5); // she shares what she has
        int d = Dist(c, mother);
        if (d <= 3) return false;
        if (d <= c.Sight && CanSee(c.X, c.Y, mother.X, mother.Y)) { if (c.Hidden) LeaveBurrow(c); SetGoal(c, Goal.Wander); (c.GoalX, c.GoalY) = (mother.X, mother.Y); return true; }
        if (!Rng.Chance(0.1) || !TravelTo(c, mother.X, mother.Y, 12000)) return false;
        if (c.Hidden) LeaveBurrow(c);
        return true;
    }

    private void ComeOfAge(Creature c, Creature? mother)
    {
        c.Settled = true;
        // It learned by watching.
        var lessons = (mother?.Skills ?? []).Where(s => s.Def.Allowed[c.Species.Index] && s.Def.Rarity < Rarity.Unique && s.Source != SkillSource.Species && !KnowsOrOutgrew(c, s.Def)).ToList();
        Skill? lesson = lessons.Count > 0 ? Rng.Pick(lessons) : null;
        if (lesson != null) Give(c, lesson.Def, SkillSource.Taught, Math.Max(1, lesson.Level / 2));
        if (mother != null) Remember(c, mother, 0.8, Cause.Raised);
        string knows = lesson != null ? $" It knows {lesson.Def.Name}, as they do." : "";
        if (Rng.Chance(0.35 + 0.3 * c.Personality.Curiosity))
        {
            c.FosterLineage = 0;
            Record(Importance.Major, $"{c.FullName}, raised by {c.FosterName}, has gone back to its own kind.{knows} They do not quite trust the way it smells".Replace("..", "."), c);
        }
        else Record(Importance.Major, $"{c.FullName} is grown, and stays with the family of {c.FosterName}.{knows} It does not know that it is different".Replace("..", "."), c);
        Renew(c);
    }

    /// <summary>Between a foundling and the kind that raised it there is peace, on both sides.</summary>
    private static bool FosterPeace(Creature a, Creature b) => a.FosterLineage == b.Species.LineageIndex + 1 || b.FosterLineage == a.Species.LineageIndex + 1;

    // ---- The dead finish their work ----

    public int OathsKept { get; private set; }

    private void SwearOath(Creature risen, Creature was)
    {
        if (Town == null || was.Person?.Unfinished is not { } q) return;
        risen.Oath = q;
        risen.OathUntil = TickCount + (long)(1.6 * Def.TicksPerDay);
        risen.Comrades.AddRange(was.Person.Comrades);
        Record(Importance.Major, $"{was.FullName} is dead and does not care. There is still a quest to finish: {q.Text}", risen);
    }

    private void ThinkOath(Creature c)
    {
        c.Energy = c.MaxEnergy;
        c.Poison = 0;
        var guild = Town?.Buildings.Find(b => b.Kind == "guild");
        if (TickCount > c.OathUntil || guild == null)
        {
            c.Log(TickCount, "Fell apart on the way, with the quest still in its hand");
            Record(Importance.Normal, $"{c.FullName} fell apart before reaching {Town?.Name}", c);
            Die(c, "crumbling to dust");
            return;
        }
        if (Dist(c.X, c.Y, guild.DoorX, guild.DoorY) <= 2)
        {
            var q = c.Oath!;
            OathsKept++;
            if (q.Wanted is { Alive: true } wanted)
            {
                // The one it went out for is still down there. What it can still do is say where.
                q.TakenBy = null;
                q.Reward *= 1.5;
                q.Floor = FloorNumber(FloorOf(wanted.Y));
                if (!Town!.Quests.Contains(q)) Town.Quests.Add(q);
                foreach (var o in Creatures.Where(o => o.Alive && o.Person != null && c.Comrades.Contains(o.Id))) { o.Log(TickCount, $"Saw {c.Name} once more. It had drawn a map"); Remember(o, wanted, -0.7, Cause.KilledKin, $"comrade {c.Name}"); }
                Record(News("last map", 1, Importance.Historic, Importance.Major), $"{c.FullName} has walked into the guild of {Town.Name} and put an unfinished quest back on the table. On the back it has drawn where {wanted.FullName} sleeps. Then there was only dust", c);
                Die(c, "having nothing left to do");
                return;
            }
            Town!.QuestsDone++;
            Town.Quests.Remove(q);
            var friends = Creatures.Where(o => o.Alive && o.Person != null && c.Comrades.Contains(o.Id)).ToList();
            foreach (var o in friends)
            {
                Earned(o, q.Reward / friends.Count);
                o.Log(TickCount, $"Saw {c.Name} once more. It put the quest on the table and was gone");
            }
            Record(News("last quest", 1, Importance.Historic, Importance.Major), $"{c.FullName} has walked into the guild of {Town.Name} and put a finished quest on the table: {q.Text}.{(friends.Count > 0 ? $" {friends[0].Name} knew the face." : "")} Then there was only dust", c);
            Die(c, "having nothing left to do");
            return;
        }
        if (c.Hidden) LeaveBurrow(c);
        if (c.Goal == Goal.Travel && c.Path is { Count: > 0 }) return;
        if (!TravelTo(c, guild.DoorX, guild.DoorY, 60000)) Wander(c);
    }

    // ---- The Toll Troll ----

    /// <summary>How often each stair was used. Where many pass, something begins to sit.</summary>
    private Dictionary<int, double> StairUse { get; } = [];
    public double TollsPaid { get; private set; }

    private int? BusyStairs()
    {
        var busy = StairUse.Where(s => s.Value > 60 && FloorOf(s.Key / W) >= FirstDungeonFloor && !Creatures.Exists(c => c.Species.TakesToll && Dist(c.X, c.Y, s.Key % W, s.Key / W) <= 3)).OrderByDescending(s => s.Value).Take(4).ToList();
        if (busy.Count == 0) return null;
        int stairs = Rng.Pick(busy).Key;
        foreach (var (dx, dy) in Dirs)
        {
            int x = stairs % W + dx, y = stairs / W + dy;
            if (Open(x, y) && FloorOf(y) == FloorOf(stairs / W) && _link[y * W + x] == 0) return y * W + x;
        }
        return null;
    }

    /// <summary>It sits, it waits, and it only gets up when somebody is rude.</summary>
    private void ThinkToll(Creature c)
    {
        if (c.LastAttacker is { Alive: true } rude && TickCount - c.LastHurt < 80 && Dist(c, rude) <= 6) { SetGoal(c, Goal.Fight); c.Target = rude; return; }
        if (c.PostTile > 0 && Dist(c.X, c.Y, c.PostTile % W, c.PostTile / W) > 0)
        { if (c.Goal != Goal.Travel && !TravelTo(c, c.PostTile % W, c.PostTile / W, 20000)) c.PostTile = c.Y * W + c.X; return; }
        if (c.PostTile == 0) c.PostTile = c.Y * W + c.X;
        if (c.Goal != Goal.Rest) SetGoal(c, Goal.Rest);
    }

    /// <summary>Called when somebody takes the stairs.</summary>
    private void PassStairs(Creature c, int from, int to)
    {
        StairUse[from] = StairUse.GetValueOrDefault(from) + 1;
        foreach (var troll in _tollTakers)
        {
            if (troll == c || !troll.Alive || troll.EvolvingTo != null || Dist(troll.X, troll.Y, from % W, from / W) > 2 && Dist(troll.X, troll.Y, to % W, to / W) > 2 || c.Species.TakesToll || c.Species.Untouchable || c.Oath != null || c.Master is { Alive: true }) continue;
            string kind;
            double worth;
            if (c.Person is { Gold: >= 4 } p)
            {
                worth = Math.Min(p.Gold, 3 + 2 * p.Rank);
                p.Gold -= worth;
                kind = "gold";
            }
            else if (c.Mind >= 18 && Rng.Chance(0.7)) { (kind, worth) = ("stories", 1 + c.LifeLog.Count / 10.0); GainXp(troll, 2); }
            else if (c.Energy > c.MaxEnergy * 0.45) { worth = c.Energy * 0.12; c.Energy -= worth; Eat(troll, worth); kind = "food"; }
            else
            {
                // Nothing to give. It takes something anyway.
                kind = "blood";
                worth = 3;
                Harm(troll, c, Math.Min(c.Hp * 0.4, troll.Strength * 0.5));
            }
            troll.Tolls[kind] = troll.Tolls.GetValueOrDefault(kind) + worth;
            TollsPaid += worth;
            GainXp(troll, 1.5);
            if (c.Alive && c.Notable && Rng.Chance(0.1)) c.Log(TickCount, kind switch { "gold" => $"Paid {worth:0} gold to {troll.Name} for the stairs", "stories" => $"Told {troll.Name} a story instead of paying", "food" => $"Shared its food with {troll.Name} to pass", _ => $"Could not pay {troll.Name}, and bled for it" });
            if (kind is "gold" or "food") Show("toll", troll.X, troll.Y);
            return;
        }
    }

    private void StoryDay()
    {
        foreach (int s in StairUse.Keys.ToList()) StairUse[s] *= 0.9;
        RumourDay();
        OrphanDay();
    }
}
