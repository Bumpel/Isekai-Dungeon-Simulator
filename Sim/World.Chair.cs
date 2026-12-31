namespace IsekaiSim;

/// <summary>One rule that can be changed from the empty chair. See data/decrees. The factors are the same as in a <see cref="LawDef"/>.</summary>
public sealed class DecreeDef
{
    public required string Id { get; init; }
    public string Name { get; init; } = "";
    /// <summary>What was said.</summary>
    public string Text { get; init; } = "";
    /// <summary>What it means, for the window with the rules.</summary>
    public string Note { get; init; } = "";
    /// <summary>A later one of the same group takes its place.</summary>
    public string Group { get; init; } = "";
    /// <summary>Only possible if the player has allowed it.</summary>
    public bool Risky { get; init; }
    public Dictionary<Stat, double> Effects { get; init; } = [];
    public double Lifespan { get; init; } = 1;
    public double Breeding { get; init; } = 1;
    public double Undead { get; init; } = 1;
    public double Grudges { get; init; } = 1;
    public double Guests { get; init; } = 1;
    public double Chests { get; init; } = 1;
    public double Moss { get; init; } = 1;
    public double Moods { get; init; } = 1;
    public double Souls { get; init; } = 1;
    public double Hearts { get; init; } = 1;
    /// <summary>Skills of this element can no longer be learned.</summary>
    public Element NoElement { get; init; }
    public bool Heirlooms { get; init; }
    /// <summary>Changes the rule about waves of mana, or about the corrections of the System.</summary>
    public WaveRate? Waves { get; init; }
    public int? Balance { get; init; }
    /// <summary>Who would want it, and why.</summary>
    public Dictionary<string, string> Reasons { get; init; } = [];
}

/// <summary>Something that was said on the chair, and has been true since.</summary>
public sealed class Decree
{
    public required string Id { get; init; }
    public string Text { get; init; } = "";
    public string Reason { get; init; } = "";
    public int Who { get; init; }
    public string WhoName { get; init; } = "";
    /// <summary>"goblin king", "elf archmage of rank A".</summary>
    public string What { get; init; } = "";
    public long Tick { get; init; }
    /// <summary>Somebody else has said otherwise later.</summary>
    public long Replaced { get; internal set; }
}

/// <summary>
/// Below the deepest floor stands an empty chair. Hardly anybody ever gets there, and whoever does may change one rule for the whole world, for ever.
/// Which rules, and whether at all, is decided by the player (see <see cref="WorldRules"/>).
/// </summary>
public sealed partial class World
{
    public List<Decree> Decrees { get; } = [];
    /// <summary>Who has seen the stairs and has not come back from them yet. 0 for nobody.</summary>
    public int Climber { get; private set; }
    private long _climbSince, _chairNext;
    private bool _stairsOpen;
    /// <summary>How many have stood before the chair and have turned round again.</summary>
    public int TurnedBack { get; private set; }
    public const string StairsId = "last_stairs";
    /// <summary>The stairs on the last floor. Those on floors that were the last one once end at a wall.</summary>
    public Place? LastStairs => Places.FindLast(p => p.Def.Id == StairsId && FloorOf(p.Y) == Floors.Count - 1);

    /// <summary>What counts since somebody has said so: the law of the world with everything that came later.</summary>
    private LawDef WithDecrees(LawDef law)
    {
        if (Decrees.Count == 0) return law;
        var said = Said().ToList();
        double All(Func<DecreeDef, double> of, double start) => said.Aggregate(start, (a, d) => a * of(d));
        var effects = new Dictionary<Stat, double>(law.Effects);
        foreach (var d in said) foreach (var (stat, by) in d.Effects) effects[stat] = effects.GetValueOrDefault(stat) + by;
        return new LawDef
        {
            Id = law.Id, Name = law.Name, Text = law.Text, Weight = law.Weight, Effects = effects,
            Lifespan = All(d => d.Lifespan, law.Lifespan), Breeding = All(d => d.Breeding, law.Breeding), Undead = All(d => d.Undead, law.Undead), Grudges = All(d => d.Grudges, law.Grudges), Guests = All(d => d.Guests, law.Guests),
            Chests = All(d => d.Chests, law.Chests), Moss = All(d => d.Moss, law.Moss), Moods = All(d => d.Moods, law.Moods), Souls = All(d => d.Souls, law.Souls), Hearts = All(d => d.Hearts, law.Hearts),
        };
    }

    private IEnumerable<DecreeDef> Said() => Decrees.Where(d => d.Replaced == 0).Select(d => Content.Decrees.Find(x => x.Id == d.Id)).OfType<DecreeDef>();

    /// <summary>True if nobody can learn this any more. What somebody already knows, and what a body is born to do, stays.</summary>
    private bool Unlearnable(SkillDef def, SkillSource source) => def.Active is { } a && a.Element != Element.None && source is SkillSource.Learned or SkillSource.Taught or SkillSource.Gift or SkillSource.Merged or SkillSource.Inherited or SkillSource.Remembered && def.Active is { } b && Said().Any(d => d.NoElement == b.Element);

    /// <summary>Everything the parents have learned, as far as there is room for it in such a small head.</summary>
    private void Heirlooms(Creature c, Creature mother, Creature father)
    {
        if (Decrees.Count == 0 || !Said().Any(d => d.Heirlooms)) return;
        foreach (var s in mother.Skills.Concat(father.Skills).Where(s => s.Source is SkillSource.Learned or SkillSource.Taught or SkillSource.Merged or SkillSource.Inherited && s.Def.Rarity < Rarity.Unique && s.Def.Rule == SkillRule.None).OrderByDescending(s => s.Level).ThenBy(s => s.Def.Id, StringComparer.Ordinal).ToList())
            if (c.SlotsUsed < c.Slots && !KnowsOrOutgrew(c, s.Def)) Give(c, s.Def, SkillSource.Inherited);
    }

    // ---- The way down ----

    /// <summary>The chair stands below the last floor, whichever that is at the moment. A dungeon that has hardly begun to dig has none.</summary>
    private bool ChairStands => !Rules.ChairOff && Def.Core != null && Floors.Count >= Math.Min(FirstDungeonFloor + 8, Def.Floors.Count + Def.DeeperFloors.Count) && Content.Places.Exists(p => p.Id == StairsId);

    /// <summary>What can still be said. Nothing twice, nothing that changes nothing, and nothing the player does not want.</summary>
    public IEnumerable<DecreeDef> CanBeSaid => Content.Decrees.Where(d => (d.Risky ? Rules.ChairDared.Contains(d.Id) : !Rules.ChairForbidden.Contains(d.Id)) && !Decrees.Exists(x => x.Id == d.Id && x.Replaced == 0)
        && !(d.Undead == 0 && Def.Undead.DungeonWill > 0) && !(d.Waves is { } w && Rules.Waves == w) && !(d.Balance is { } b && Rules.SystemBalance == b));

    /// <summary>Only the greatest of all find the stairs, and only if they stand where the others turn round.</summary>
    private bool CouldFindIt(Creature c) => c.Alive && c.Adult && c.Rung >= 4 && FloorOf(c.Y) == Floors.Count - 1 && !c.IsGuardian && c.Master == null && !c.Species.Untouchable && !c.Species.Rooted && c.Colony == null && c.EvolvingTo == null && c.SealedUntil == 0 && c.Captor == null
        && c.Mask == null && c.Person?.Job is null or "" && c.Species.Lineage is not ("hollow" or "collector" or "thread") && !Decrees.Exists(d => d.Who == c.Id);

    private void ChairDay()
    {
        foreach (var p in Places)
            if (p.Def.Id == StairsId && FloorOf(p.Y) < Floors.Count - 1 && !p.Story.Exists(s => s.Text.EndsWith("end at a wall", StringComparison.Ordinal))) p.Tell(TickCount, "The dungeon has dug deeper. The chair has moved down with it, and the stairs end at a wall");
        if (Climber != 0) { OnTheStairs(); return; }
        if (!ChairStands || YearNow < 10 || TickCount < _chairNext) return;
        var dice = DiceFor(0, 104);
        // On most days it hides. Once it has shown itself, it waits until somebody comes who could find it.
        _stairsOpen |= dice.Chance(ChairChance / Def.DaysPerYear);
        if (!_stairsOpen || !CanBeSaid.Any()) return;
        var great = Creatures.Where(CouldFindIt).OrderByDescending(c => c.TotalLevel).ThenBy(c => c.Id).ToList();
        // People come in parties. Without this it would always be one of them.
        var (people, others) = (great.Where(c => c.Person != null).Take(3).ToList(), great.Where(c => c.Person == null).Take(3).ToList());
        if (great.Count > 0) FindTheStairs(dice.Pick(people.Count == 0 || others.Count > 0 && dice.Chance(0.6) ? others : people));
    }
    /// <summary>How often in a year the stairs show themselves.</summary>
    private const double ChairChance = 0.14;

    /// <summary>Somebody stands before stairs that were not there yesterday.</summary>
    public bool FindTheStairs(Creature c)
    {
        if (Climber != 0 || !c.Alive) return false;
        bool first = !Places.Exists(p => p.Def.Id == StairsId);
        if (LastStairs == null && !OpenStairs(c)) return false;
        (Climber, _climbSince, _stairsOpen) = (c.Id, TickCount, false);
        string last = FloorText(Floors.Count - 1);
        MakeNotable(c, "has found the last stairs", quiet: true);
        LastStairs?.Tell(TickCount, $"{c.FullName} stood here and looked down");
        Record(Importance.Historic, first ? $"{c.FullName}, {A(Describe(c))}, has found stairs on {last} that lead further down. There is nothing below {last}. Everybody knows that"
            : $"{c.FullName}, {A(Describe(c))}, stands before the stairs that lead down from {last}. For a long time nobody had found them", c);
        return true;
    }

    private bool OpenStairs(Creature c)
    {
        if (Content.Places.Find(p => p.Id == StairsId) is not { } def) return false;
        int last = Floors.Count - 1;
        var dice = DiceFor(c.Id, 105);
        for (int i = 0; i < 400; i++)
        {
            int x = dice.Between(6, W - 7), y = last * FloorHeight + dice.Between(6, FloorHeight - 7);
            if (Rock[y * W + x] || i < 200 && Dist(x, y, c.X, c.Y) > 40 || Core != null && FloorOf(Core.Y) == last && Dist(x, y, Core.X, Core.Y) < 14 || Colonies.Exists(k => !k.Ended && Dist(k.NestX, k.NestY, x, y) < 12) || BuildPlace(def, x, y, "") is not { } p) continue;
            p.Tell(TickCount, "Was not there yesterday");
            return true;
        }
        return false;
    }

    private void OnTheStairs()
    {
        long year = (long)Def.DaysPerYear * Def.TicksPerDay;
        var c = Creatures.Find(o => o.Id == Climber && o.Alive);
        if (c == null)
        {
            string name = Dead.TryGetValue(Climber, out var gone) ? gone.FullName : "Whoever had found the stairs";
            Record(Importance.Major, $"{name} has not lived long enough for the last stairs. They are still there, and nobody else has seen them");
            (Climber, _chairNext) = (0, TickCount + year);
            return;
        }
        if (LastStairs is { } p && FloorOf(c.Y) == FloorOf(p.Y) && PlaceAt(c.Y * W + c.X) != p && DaysSince(_climbSince) < 5) { if (c.Hidden) LeaveBurrow(c); TravelTo(c, p.X, p.Y, 60000); return; }
        Climber = 0;
        var dice = DiceFor(c.Id, 106);
        var able = CanBeSaid.ToList();
        if (able.Count > 0 && dice.Chance(0.65)) { SitDown(c, Wish(c, able, dice, out string reason), reason); _chairNext = TickCount + 12 * year; return; }
        TurnedBack++;
        _chairNext = TickCount + 2 * year;
        string way = dice.Pick(new[]
        {
            "It is not my size, was all that was said about it", "There had been a chair, and a question, and no answer that would have been good for everybody", "Halfway down it had become clear that one would have to live with the answer", "Whoever asks gets the same reply each time: there was nothing down there. It takes a little too long to come",
        });
        LastStairs?.Tell(TickCount, $"{c.FullName} came back up without having said anything");
        Record(Importance.Major, $"{c.FullName} has stood before the empty chair below the last floor, and has turned round again. {way}", c);
    }

    // ---- What is said on it ----

    /// <summary>Who would want that. "any" fits everybody, but only if nothing else does.</summary>
    private bool Fits(Creature c, string who) => who switch
    {
        "person" => c.Person != null, "monster" => c.Person == null && !c.Species.Undead, "undead" => c.Species.Undead, "grieving" => c.Memories.Exists(m => m.Cause == Cause.KilledKin), "burnt" => c.Deeds[(int)Deed.Burned] >= 3,
        "parent" => c.Children > 0, "hated" => c.Memories.Exists(m => m.Feeling <= Hatred), "learned" => c.Mind >= 40 || c.Skills.Count(s => s.Source == SkillSource.Learned) >= 6, "wounded" => c.Deeds[(int)Deed.NearDeath] >= 5, "hungry" => c.Deeds[(int)Deed.Starved] >= 1,
        "born_elsewhere" => IsReborn(c) || c.Species.Lineage is "demon" or "angel" or "elemental", "old" => TickCount - c.BirthTick > c.LifespanTicks * 0.6, _ => false,
    };

    private DecreeDef Wish(Creature c, List<DecreeDef> able, Rng dice, out string reason)
    {
        DecreeDef chosen = able[0];
        double total = 0;
        string Why(DecreeDef d) => d.Reasons.Where(r => Fits(c, r.Key)).Select(r => r.Value).ToList() is { Count: > 0 } own ? own[(c.Id & 0x7fff) % own.Count] : d.Reasons.GetValueOrDefault("any", "");
        foreach (var d in able)
        {
            double weight = d.Reasons.Keys.Any(k => Fits(c, k)) ? 4 : d.Reasons.ContainsKey("any") ? 1 : 0.05;
            total += weight;
            if (dice.Chance(weight / total)) chosen = d;
        }
        reason = Why(chosen);
        return chosen;
    }

    /// <summary>The great moment. From now on it is so.</summary>
    public void SitDown(Creature c, DecreeDef d, string reason = "")
    {
        var before = Decrees.Find(o => o.Replaced == 0 && d.Group != "" && Content.Decrees.Find(x => x.Id == o.Id)?.Group == d.Group);
        if (before != null) before.Replaced = TickCount;
        string name = c.FullName, what = Describe(c);
        Decrees.Add(new Decree { Id = d.Id, Text = d.Text, Reason = reason, Who = c.Id, WhoName = name, What = what, Tick = TickCount });
        Show("levelup", c.X, c.Y);
        MakeNotable(c, "has sat on the empty chair", quiet: true);
        string they = c.Person != null ? "They" : "It";
        Record(Importance.Historic, $"{name}, {A(what)}, has sat down on the empty chair below the last floor. For one breath nobody in the world had a level. Then the System asked what should be different, and {c.Name} said: \"{d.Text}\"", c);
        Tell(Importance.Historic, $"Since this morning it has been so, in the whole world{(before != null ? $", and what {before.WhoName} once said on the same chair is over" : "")}.{(reason != "" ? $" {reason}" : $" {they} never said why")}", c);
        if (ChairClue(c) is { Length: > 0 } seen) c.Log(TickCount, $"Will never tell anybody what the chair looked like. {seen}");
        c.Title = "One Who Was Asked";
        LastStairs?.Tell(TickCount, $"{name} went down, sat on the chair, and said: \"{d.Text}\"");
        var old = Law;
        _lawDef = null;
        var now = Law;
        foreach (var o in Creatures.Concat(_newborn).Concat(Town?.Folk ?? []).Concat(Away()).ToList())
        {
            o.Law = now;
            if (now.Lifespan != old.Lifespan) o.LifespanTicks = (long)(o.LifespanTicks * now.Lifespan / old.Lifespan);
            if (d.Effects.Count > 0 || before != null) Renew(o);
        }
        if (Town is { } t)
        {
            var dice = DiceFor(c.Id, 107);
            foreach (var o in Townspeople(t).Where(o => YearsOld(o) >= 6).OrderBy(o => o.Id).ToList())
                if (dice.Chance(0.08)) Live(o, ["Woke up in the night and knew that something had been decided. Went back to sleep, because it was too late to say anything", "Stood at the window in the morning. Everything looked as always, and one thing was different, and it was not in the street", "Has felt it, in the middle of peeling an onion. For one breath there was no number anywhere"]);
        }
        if (d.Waves is { } waves) Rules.Waves = waves;
        if (d.Balance is { } balance) Rules.SystemBalance = balance;
    }

    /// <summary>For the paper: what people say about things that are larger than the town.</summary>
    private IEnumerable<string> TalkOfTheTown()
    {
        if (Decrees.FindLast(d => d.Replaced == 0) is { } d) yield return $"\"{d.Text}\", they say at the well, as if it had always been like that. The oldest ones remember that it has not.";
        if (Clues.Count >= 2 && CollectorName != "") yield return $"{CollectorName} asks everybody who has heard the System say something strange to come by. There is tea. The book has {TextTools.Counted(Clues.Count, "line")} now.";
        if (TruthTick > 0 && DaysSince(TruthTick) < Def.DaysPerYear) yield return "Something has happened that everybody noticed and nobody can describe. We have left this line empty for it, and have then written this into it.";
        if (Schools.Count(s => !s.Ended) == 2 && Discord > 0.5) yield return "The baker has two kinds of bread now, so that nobody has to stand in a queue with the wrong people. It is the same bread.";
        if (Ruling?.Teachings.Find(x => x.Spared) is { } spared) yield return $"The temple reminds everybody that {KindName(spared.Lineage).Plural()} are to be let through. They have right of way, and they do not know it.";
        if (Ruling?.Teachings.Find(x => !x.Spared) is { } hunted) yield return $"The temple still pays for {KindName(hunted.Lineage).Plural()}. The guild asks people to stop bringing in dogs with a mask on.";
    }

    /// <summary>"The dead do not rise, since year 31, because Grix has said so."</summary>
    private string DecreesInShort() => string.Concat(Decrees.Where(d => d.Replaced == 0).Select(d => $" {d.Text}, since year {d.Tick / Def.TicksPerDay / Def.DaysPerYear + 1}, because {d.WhoName} has said so."));
}
