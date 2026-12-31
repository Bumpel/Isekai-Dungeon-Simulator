namespace IsekaiSim;

public sealed class SchoolMember
{
    public required int Id { get; init; }
    public string Name { get; internal set; } = "";
    /// <summary>Who has taught them. 0 for the founder, -1 for those who have it out of the notebook.</summary>
    public int Teacher { get; init; }
    public long Since { get; init; }
    /// <summary>1 pupil, 2 may teach, 3 master.</summary>
    public int Grade { get; internal set; } = 1;
    /// <summary>When they died or went away. 0 while they are here.</summary>
    public long Left { get; internal set; }
    public bool Fell { get; internal set; }
}

/// <summary>A small change to an ordinary skill, with a name of its own, and everybody who has ever known it.</summary>
public sealed class Dojo
{
    public required int Id { get; init; }
    /// <summary>For example "Quiet Elbow".</summary>
    public string Name { get; init; } = "";
    public required SkillDef Skill { get; init; }
    public Stat Stat { get; init; }
    public double Value { get; init; }
    /// <summary>What is different, as the pupils are told on the first day.</summary>
    public string Secret { get; init; } = "";
    public string Founder { get; init; } = "";
    public int FounderId { get; init; }
    public long Since { get; init; }
    /// <summary>The school it has left, and the one with which it does not share a table. 0 for none.</summary>
    public int Parent { get; init; }
    public int Enemy { get; internal set; }
    public int Won { get; internal set; }
    public List<SchoolMember> Members { get; } = [];
    /// <summary>There is a notebook: who has it. 0 if nobody does.</summary>
    public int Keeper { get; internal set; }
    public bool Notebook { get; internal set; }
    /// <summary>When the last one was gone. 0 while somebody still knows it.</summary>
    public long Lost { get; internal set; }
    /// <summary>Where the notebook lies, if it lies in the dungeon.</summary>
    internal int Tile = -1;
    /// <summary>Otherwise: when somebody will clear the attic.</summary>
    internal long FoundAt;
    public int Revived { get; internal set; }
    public int Living => Members.Count(m => m.Left == 0);
}

/// <summary>
/// Schools with a secret. A master changes a skill a little and gives it a name. Pupils pass it on, pupils of pupils know it better, and then
/// there are two schools. When the last one is gone the technique is lost, until somebody finds the notebook and can read the handwriting.
/// </summary>
public sealed partial class World
{
    public List<Dojo> Dojos { get; } = [];
    private int _nextSchoolId = 1;
    private long _restSchool;
    private const int MostPupils = 8;

    public Dojo? SchoolOf(int id) => Dojos.Find(s => s.Id == id);
    public SchoolMember? MemberOf(Creature c) => c.Art?.Members.Find(m => m.Id == c.Id && m.Left == 0);

    private static readonly string[] ArtFirst = ["Quiet", "Late", "Crooked", "Patient", "Borrowed", "Cold", "Polite", "Sleeping", "Left", "Slow", "Second", "Empty", "Careful", "Unfinished", "Honest", "Seventh"];
    private static readonly string[] ArtLast = ["Wrist", "Step", "Elbow", "Sleeve", "Breath", "Door", "Thumb", "Candle", "Cup", "Heel", "Spoon", "Knee", "Window", "Coat", "Chair", "Bell"];
    private static readonly (Stat Stat, double Value, string Secret)[] Twists =
    [
        (Stat.Damage, 0.12, "one breathes out a moment later than everybody else"), (Stat.Dodge, 0.07, "one looks at the feet, and never at the face"), (Stat.Armor, 2, "the shoulder goes first, and does not ask why"),
        (Stat.Speed, 0.1, "the first step is left out"), (Stat.MaxHp, 0.12, "one counts to four before one feels it"), (Stat.TrapSense, 0.3, "the heel comes down last, and only if it has to"), (Stat.Regeneration, 0.4, "one sits down between two blows, on the inside"),
        (Stat.Sight, 2, "one eye stays with the door"), (Stat.SpellPower, 0.12, "the last word is only thought"), (Stat.Fear, 0.12, "one smiles, and not at the right moment"),
    ];

    /// <summary>"the Quiet Elbow".</summary>
    public static string ArtName(Dojo s) => $"the {s.Name}";
    /// <summary>What it is worth to somebody of this grade.</summary>
    public static double ArtValue(Dojo s, int grade) => s.Value * (0.25 + 0.25 * Math.Clamp(grade, 1, 3));

    // ---- Founding ----

    private static bool Teachable(Skill s) => s.Def.Rule == SkillRule.None && s.Level >= 5 && s.Def.Rarity <= Rarity.Epic && s.Source is not (SkillSource.Species or SkillSource.Blood or SkillSource.Attuned or SkillSource.Lent or SkillSource.Granted);

    /// <summary>For tests and for the daily chance: this one has noticed that it can be done in another way. Null if there is nothing to change.</summary>
    public Dojo? Found(Creature c, Dojo? parent = null)
    {
        var skill = parent != null ? parent.Skill : c.Skills.Where(Teachable).OrderByDescending(s => s.Level).ThenBy(s => s.Def.Id, StringComparer.Ordinal).FirstOrDefault()?.Def;
        if (skill == null) return null;
        string name = "";
        for (int i = 0; i < 30; i++) { name = $"{Rng.Pick(ArtFirst)} {Rng.Pick(ArtLast)}"; if (!Dojos.Exists(s => s.Name == name)) break; }
        var twist = Rng.Pick(Twists.Where(x => !skill.Effects.ContainsKey(x.Stat) && x.Stat != parent?.Stat && (x.Stat != Stat.SpellPower || c.HasBolt || c.KnowsHealing)).ToList());
        var s = new Dojo { Id = _nextSchoolId++, Name = name, Skill = skill, Stat = twist.Stat, Value = twist.Value, Secret = twist.Secret, Founder = c.Name, FounderId = c.Id, Since = TickCount, Parent = parent?.Id ?? 0, Enemy = parent?.Id ?? 0, Notebook = Rng.Chance(0.8) };
        if (s.Notebook) s.Keeper = c.Id;
        if (parent != null) { parent.Enemy = s.Id; if (parent.Members.Find(m => m.Id == c.Id) is { } old) old.Left = TickCount; }
        Dojos.Add(s);
        if (Dojos.Count > 40) Dojos.Remove(Dojos.Find(x => x.Lost > 0 && !x.Notebook) ?? Dojos[0]);
        _restSchool = TickCount + 70L * Def.TicksPerDay;
        Join(s, c, 0, 3);
        return s;
    }

    private void Join(Dojo s, Creature c, int teacher, int grade)
    {
        s.Members.Add(new SchoolMember { Id = c.Id, Name = c.Name, Teacher = teacher, Since = TickCount, Grade = grade });
        SetArt(c, s, grade);
    }

    private static void SetArt(Creature c, Dojo? s, int grade)
    {
        double hurt = c.MaxHp - c.Hp;
        (c.Art, c.ArtGrade) = (s, grade);
        c.SkillsChanged();
        c.Hp = Math.Clamp(c.MaxHp - hurt, 0.1, c.MaxHp);
    }

    // ---- Every day ----

    private void SchoolDay()
    {
        if (Town is not { Plan: not null } t) return;
        foreach (var s in Dojos.ToList())
        {
            if (s.Lost > 0) { if (s.FoundAt > 0 && TickCount >= s.FoundAt) FoundInAttic(t, s); continue; }
            foreach (var m in s.Members)
            {
                if (m.Left > 0) continue;
                if (FindCreature(m.Id) is { Alive: true } c)
                {
                    m.Name = c.Name;
                    // One day one stops thinking about it, and then one knows it.
                    if (m.Grade < 3 && DaysSince(m.Since) > (m.Grade == 1 ? 12 : 40) && Rng.Chance(0.15))
                    {
                        m.Grade++;
                        SetArt(c, s, m.Grade);
                        if (c.Person == null) c.Log(TickCount, m.Grade == 2 ? $"Can do {ArtName(s)} in the dark now, which is where it lives" : $"Does {ArtName(s)} like breathing");
                        else Live(c, m.Grade == 2
                            ? ["May teach {0} now. Was told so in half a sentence, while sweeping the yard", "Has been handed the broom by the other end. It means that one may teach {0}", "Has shown {0}, and nobody has corrected anything. Waited for it for a while, to be sure", "Has understood {0}, on a Tuesday, while peeling turnips. Has cut the turnip in two very equal halves", "Was asked by a pupil how {0} goes, and knew it"]
                            : ["Has done {0} without thinking about it, for the first time. Has thought about it ever since", "Is called a master of {0} now, by three people, and one of them means it", "Does not remember any more how it was done before {0}", "Has forgotten half of what was said about {0}. It was the half that was in the way"], ArtName(s));
                    }
                    if (m.Grade >= 2 && s.Living < MostPupils && s.Lost == 0 && Rng.Chance(0.08) && Teach(t, s, c, m)) break;
                }
                else if (!_elsewhere.Exists(e => e.Who.Id == m.Id)) { m.Left = TickCount; if (s.Living == 0) { LastOne(s, null, m.Name); break; } }
            }
        }
        SplitDay();
        FeudOfSchools(t);
        if (TickCount < _restSchool || Dojos.Count(s => s.Lost == 0) >= 3 || !Rng.Chance(0.05)) return;
        var able = Creatures.Where(c => c.Alive && InTown(c) && c.Art == null && c.Mask == null && c.Person is { Job: "", Wounded: false, Party: null } p && (p.Rank >= 2 || c.TotalLevel >= 16) && c.Mind >= 9 && c.Skills.Exists(Teachable)).ToList();
        if (able.Count == 0) return;
        var master = Rng.Pick(able);
        if (Found(master) is not { } fresh) return;
        Record(News("school", 4), Vary([
            $"{master.FullName} does {fresh.Skill.Name} in another way than everybody else, and has given it a name: {ArtName(fresh)}. How it goes is told only to pupils. So far there are none",
            $"For three evenings {master.FullName} has stood alone in the yard and has done {fresh.Skill.Name} wrong, always in the same way. Since today it is not wrong any more. It is called {ArtName(fresh)}",
            $"{master.FullName} has made a mistake with {fresh.Skill.Name} and has survived it. {master.Name} has thought about it for a week, and calls it {ArtName(fresh)} now, and takes pupils"]), master);
    }

    private bool Teach(Town t, Dojo s, Creature c, SchoolMember m)
    {
        bool Fits(Creature o) => o.Alive && o != c && o.Art == null && o.Adult && o.TotalLevel < c.TotalLevel + 6 && FeelingFor(o, c) > -0.3 && FeelingFor(c, o) > -0.3 && s.Skill.Allowed[o.Species.Index] && !s.Members.Exists(x => x.Id == o.Id);
        List<Creature> pupils;
        if (c.Person != null)
        {
            if (!InTown(c) || c.Person.Party != null) return false;
            // Members of the guild, and now and then a guard or a baker who has always wanted to know how it is done.
            bool guild = Rng.Chance(0.75);
            pupils = Creatures.Concat(t.Folk).Where(o => (guild ? o.Person is { Job: "", Party: null, Wounded: false } : o.Person is { Resident: true, Leaves: false, Job: not "elder" } && o.Personality.Bravery > 0.45) && InTown(o) && o.Mask == null && Fits(o)).ToList();
            // Whoever already does it in the ordinary way is easier to spoil.
            if (pupils.Where(o => o.Knows(s.Skill.Id)).ToList() is { Count: > 0 } knowing) pupils = knowing;
        }
        else pupils = Creatures.Where(o => o.Person == null && o.Species.LineageIndex == c.Species.LineageIndex && o.Mind >= 7 && Dist(o, c) <= 10 && Fits(o)).ToList();
        if (pupils.Count == 0) return false;
        var pupil = Rng.Pick(pupils);
        if (!pupil.Knows(s.Skill.Id)) Give(pupil, s.Skill, SkillSource.Taught, 1);
        Join(s, pupil, c.Id, 1);
        Remember(pupil, c, 0.4, Cause.Taught);
        int there = s.Members.Count - 1;
        if (pupil.Person == null) { pupil.Log(TickCount, $"Has watched {c.Name} for so long that it can do {ArtName(s)} now, more or less"); c.Log(TickCount, $"Showed {pupil.Name} {ArtName(s)}. It was the wrong foot at first"); }
        else
        {
            Live(pupil, ["Learns {0} from {1} now. Has sworn not to tell anybody, and has told only one", "{1} teaches {0}. On the first day one sweeps the yard. On the second one is told why", "Has asked {1} about {0}, eleven times. On the twelfth evening the door was open", "Is a pupil of {1}. From outside {0} looks like nothing at all, and that is the point", "Wants to learn {0}. {1} has asked for the reason, and has liked that there was none", "Carries the water for {1} at the moment, up the hill and down again. It has to do with {0}, says {1}", "Has stood on one leg in the yard for an evening, because {1} said so. It is not even a part of {0}. {1} only wanted to see it"], ArtName(s), First(c));
            if (there <= 3 || there % 4 == 0) Live(c, ["Has taken {0} as a pupil. {0} holds everything the wrong way round, which is a good beginning for {1}", "Teaches {0} now. Has said everything once. It will not be said twice", "Has shown {1} to {0}, slowly. Has noticed only then how it goes", "Has a new pupil, {0}, who asks questions. Has forgotten that one could", "Has told {0} that {1} cannot be explained, and has then explained it for three hours"], First(pupil), ArtName(s));
        }
        if (there == 1 || there == 5) Record(News("pupil", 2, Importance.Normal, Importance.Minor), there == 1 ? $"{pupil.FullName} is the first pupil of {c.FullName}, and learns {ArtName(s)}" : $"{Number(s.Living).Capital()} people know {ArtName(s)} now. {c.FullName} has begun to look at the pupils of the pupils, and to shake the head", c);
        return true;
    }

    /// <summary>Pupils of pupils know it better.</summary>
    private void SplitDay()
    {
        foreach (var s in Dojos.ToList())
        {
            if (s.Lost > 0 || s.Living < 3 || Dojos.Exists(x => x.Id == s.Enemy && x.Lost == 0) || DaysSince(s.Since) < 50) continue;
            foreach (var m in s.Members)
            {
                if (m.Left > 0 || m.Grade < 2 || m.Teacher == 0 || FindCreature(m.Id) is not { Alive: true } c || c.Mind < 8 || !Rng.Chance(s.Members.Find(x => x.Id == m.Teacher)?.Teacher > 0 ? 0.015 : 0.004)) continue;
                var fresh = Found(c, s)!;
                // Whom they have taught comes along, and nobody asks them.
                foreach (var pupil in s.Members.Where(x => x.Teacher == c.Id && x.Left == 0).ToList())
                    if (FindCreature(pupil.Id) is { Alive: true } o) { pupil.Left = TickCount; Join(fresh, o, c.Id, pupil.Grade); }
                string teacher = s.Members.Find(x => x.Id == m.Teacher)?.Name ?? "";
                Record(News("school split", 3), $"{c.FullName} has changed {ArtName(s)} once more and calls it {ArtName(fresh)}. {(teacher != "" ? $"{teacher}, who had taught it to {c.Name}," : "The others")} {(teacher != "" ? "has" : "have")} said that this is not the same any more. It was half an inch. The two schools do not sit at the same table now", c);
                foreach (var a in s.Members.Where(x => x.Left == 0)) foreach (var b in fresh.Members) if (FindCreature(a.Id) is { } x && FindCreature(b.Id) is { } y) { Remember(x, y, -0.35, Cause.Taught); Remember(y, x, -0.35, Cause.Taught); }
                return;
            }
        }
    }

    /// <summary>Now and then two of them meet in the yard, with wooden swords, and it is not an exercise.</summary>
    private void FeudOfSchools(Town t)
    {
        foreach (var s in Dojos)
        {
            if (s.Lost > 0 || SchoolOf(s.Enemy) is not { Lost: 0 } other || other.Id < s.Id && other.Enemy == s.Id || !Rng.Chance(0.05)) continue;
            Creature? Someone(Dojo x) => Creatures.Concat(t.Folk).Where(c => c.Alive && c.Adult && c.Art == x && InTown(c) && c.Person is { Party: null, Wounded: false } && c.Hp > c.MaxHp * 0.6).MaxBy(c => c.Personality.Bravery);
            if (Someone(s) is not { } a || Someone(other) is not { } b) continue;
            bool first = Rng.Chance(Math.Clamp(a.Threat0 / Math.Max(0.1, a.Threat0 + b.Threat0), 0.15, 0.85));
            var (w, l) = first ? (a, b) : (b, a);
            w.Art!.Won++;
            if (!l.Person!.Resident) l.Hp = Math.Max(l.MaxHp * 0.3, l.Hp - l.MaxHp * 0.25);
            if (w.Person!.Job == "") GainFame(w, 1.5);
            GainXp(w, 6);
            GainXp(l, 6);
            Remember(l, w, -0.15, Cause.Taught);
            string score = $"{w.Art.Won} to {l.Art!.Won}";
            Record(News("schools meet", 3), Vary([
                $"{w.FullName} of {ArtName(w.Art)} and {l.FullName} of {ArtName(l.Art)} have met in the yard, with wooden swords. {w.Name} has won. It is {score} between the two schools, and both of them do {s.Skill.Name}",
                $"In the yard {w.FullName} has shown {l.FullName} the difference between {ArtName(w.Art)} and {ArtName(l.Art)}. It is half an inch, and it is blue now. The schools stand at {score}"]), w);
            return;
        }
    }

    // ---- How it gets lost, and found ----

    /// <summary>Somebody waits for them on a certain day, or they have a school to look after, so they do not move on to another dungeon. Pupils do as they like.</summary>
    private bool StaysFor(Creature c) => c.Art is { Living: > 1 } s && (s.FounderId == c.Id || s.Keeper == c.Id) || FixedFightOf(c) != null;

    /// <summary>One of those who know it has died.</summary>
    private void PupilFell(Creature c)
    {
        if (c.Art is not { } s) return;
        var m = s.Members.Find(x => x.Id == c.Id && x.Left == 0);
        c.Art = null;
        if (m == null) return;
        (m.Left, m.Fell) = (TickCount, true);
        if (s.Living == 0) { LastOne(s, c, c.FullName); return; }
        if (s.Keeper != c.Id) return;
        // The notebook goes to whoever has been there longest.
        var heir = s.Members.Where(x => x.Left == 0).OrderByDescending(x => x.Grade).ThenBy(x => x.Since).First();
        s.Keeper = heir.Id;
        if (FindCreature(heir.Id) is { } next) next.Log(TickCount, $"Has the notebook of {c.Name} now. Half of it is about {ArtName(s)}, the other half is about soup");
    }

    private void LastOne(Dojo s, Creature? c, string name)
    {
        s.Lost = TickCount;
        s.Keeper = 0;
        bool below = c != null && !InTown(c);
        if (s.Notebook) { if (below) s.Tile = c!.Y * W + c.X; else s.FoundAt = TickCount + Rng.Between(Def.DaysPerYear * 3 / 2, 5 * Def.DaysPerYear) * (long)Def.TicksPerDay; }
        int knew = s.Members.Count;
        string where = !s.Notebook ? "Nothing about it was ever written down" : below ? $"There was a notebook. It lies somewhere on {FloorText(FloorOf(c!.Y))}" : "There was a notebook. Nobody knows in which box it is";
        Record(News("art lost", 4), c != null
            ? $"With {name} {(knew == 1 ? $"{ArtName(s)} is gone, which nobody else had learned" : $"the last one has died who knew {ArtName(s)}. {Number(knew).Capital()} had learned it")}. {where}"
            : Dead.ContainsKey(s.Members[^1].Id) ? $"{name} is gone, and nobody here knows {ArtName(s)} any more. {where}"
            : $"{name} has left {Town?.Name}, and nobody here knows {ArtName(s)} any more. {where}", c);
    }

    /// <summary>A few times a day: does somebody stand where a notebook lies?</summary>
    private void SchoolTurn()
    {
        foreach (var s in Dojos)
        {
            if (s.Lost == 0 || s.Tile < 0 || DaysSince(s.Lost) < 30) continue;
            int x = s.Tile % W, y = s.Tile / W;
            Creature? finder = null;
            foreach (var c in Creatures)
                if (c.Alive && !c.Hidden && c.Adult && c.Art == null && c.Mask == null && Dist(c.X, c.Y, x, y) <= (c.Person != null ? 6 : 2) && (c.Person is { Job: "", Wounded: false } || c.Person == null && c.Mind >= 11 && c.Species.UsesItems && c.Colony == null) && Rng.Chance(c.Person != null ? 0.04 : 0.02)) { finder = c; break; }
            if (finder != null) { ReadsNotebook(s, finder, $"on {FloorText(FloorOf(y))}, under a stone"); return; }
        }
    }

    private void FoundInAttic(Town t, Dojo s)
    {
        if (Creatures.Where(c => c.Alive && InTown(c) && c.Art == null && c.Mask == null && c.Person is { Job: "", Wounded: false }).OrderByDescending(c => c.Knows(s.Skill.Id)).ThenByDescending(c => c.Mind).FirstOrDefault() is not { } c) return;
        ReadsNotebook(s, c, "at the inn, in a box that nobody had fetched");
    }

    private void ReadsNotebook(Dojo s, Creature c, string where)
    {
        int years = YearsSince(s.Lost);
        string after = years < 1 ? $"{TextTools.Counted(Math.Max(1, (int)DaysSince(s.Lost)), "day")}" : Years(years);
        (s.Lost, s.Tile, s.FoundAt, s.Keeper) = (0, -1, 0, c.Id);
        s.Revived++;
        if (!c.Knows(s.Skill.Id)) Give(c, s.Skill, SkillSource.Taught, 1);
        Join(s, c, -1, 1);
        MakeNotable(c, $"has found the notebook of {s.Founder}", quiet: true);
        Record(News("notebook", 4), c.Person != null
            ? Vary([$"{c.FullName} has found a notebook {where}. It is by {s.Founder}, and it says how {ArtName(s)} goes, which nobody has known for {after}. Page nine has been eaten by something. {c.Name} will have to invent page nine",
                $"For {after} nobody has known how {ArtName(s)} goes. {c.FullName} has found the notebook of {s.Founder} {where}, and has practised until the neighbours complained",
                $"A notebook has turned up {where}. On the first page it says \"not for you\". {c.FullName} has read on, and is the only one now who knows {ArtName(s)}"])
            : $"{c.FullName}, {A(c.Kind.ToLowerInvariant())}, has found the notebook of {s.Founder} {where}, and has looked at the drawings for {(DaysSince(s.Since) > 200 ? "several nights" : "a night")}. {ArtName(s).Capital()}, which nobody has known for {after}, is practised in the dungeon now", c);
        if (c.Person == null) { c.Log(TickCount, $"Learns {ArtName(s)} from the drawings in a notebook. The one in the drawings has fewer legs, or more"); return; }
        Live(c, ["Learns {0} from a notebook. The handwriting is terrible, and very sure of itself", "Talks to a notebook in the evening. It knows {0}, and it does not answer, like all good teachers", "Has {0} out of a book, and has already found two mistakes in it, or in the own feet"], ArtName(s));
    }
}
