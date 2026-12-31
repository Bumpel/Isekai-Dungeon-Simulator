namespace IsekaiSim;

public enum Goal { Idle, Rest, Wander, Graze, Scavenge, Hunt, Flee, Hide, Fight, SeekMate, Evolve, Travel, Dig, Haul, TakeCore, Loot, Harvest, Work, StrikeCore }
public enum SkillSource { Species, Learned, Inherited, Gift, Evolution, Blood, Absorbed, Merged, Remembered, Attuned, Taught, Granted, Lent }

/// <summary>Inherited multipliers around 1.0. Children mix both parents, with small mutations.</summary>
public struct Genes
{
    public double Size, Strength, Endurance, Agility, Growth;
    /// <summary>Only looks, from 0 to 1.</summary>
    public double Shade, Hue;

    public static Genes Random(Rng r) => new()
    {
        Size = 1 + r.Bell() * 0.15, Strength = 1 + r.Bell() * 0.15, Endurance = 1 + r.Bell() * 0.15,
        Agility = 1 + r.Bell() * 0.15, Growth = 1 + r.Bell() * 0.2,
        Shade = r.NextDouble(), Hue = r.NextDouble(),
    };

    public static Genes Mix(in Genes a, in Genes b, Rng r)
    {
        double M(double x, double y) => Math.Clamp((r.Chance(0.5) ? x : y) * 0.7 + (x + y) * 0.15 + r.Bell() * 0.06, 0.6, 1.6);
        return new Genes
        {
            Size = M(a.Size, b.Size), Strength = M(a.Strength, b.Strength), Endurance = M(a.Endurance, b.Endurance),
            Agility = M(a.Agility, b.Agility), Growth = M(a.Growth, b.Growth),
            Shade = Look(a.Shade, b.Shade), Hue = Look(a.Hue, b.Hue),
        };
        double Look(double x, double y) => Math.Clamp(x + (y - x) * r.NextDouble() + r.Bell() * 0.08, 0, 1);
    }
}

/// <summary>Values from 0 to 1.</summary>
public struct Personality
{
    public double Bravery, Curiosity, Sociability;

    public static Personality Random(Rng r) => new()
    { Bravery = r.NextDouble(), Curiosity = r.NextDouble(), Sociability = r.NextDouble() };

    public static Personality Mix(in Personality a, in Personality b, Rng r)
    {
        double M(double x, double y) => Math.Clamp((x + y) / 2 + r.Bell() * 0.35, 0, 1);
        return new Personality
        {
            Bravery = M(a.Bravery, b.Bravery), Curiosity = M(a.Curiosity, b.Curiosity),
            Sociability = M(a.Sociability, b.Sociability),
        };
    }
}

public sealed class Corpse
{
    public int X, Y;
    /// <summary>Who did it, 0 if nobody did.</summary>
    internal int KillerId;
    /// <summary>Somebody has spoken for it. It stays where it is.</summary>
    public bool Rests { get; internal set; }
    public double Energy, FullEnergy;
    public long RotTick;
    /// <summary>Somebody else is wearing it now.</summary>
    internal bool FaceTaken;
    /// <summary>Scavengers notice a body only after this time, so the hunter eats first.</summary>
    public long SmellTick;
    /// <summary>Size of the monster core inside, 0 if there is none.</summary>
    public double Core;
    public bool HasPickaxe;
    public List<Item> Items { get; } = [];
    /// <summary>Materials the dead carried.</summary>
    public Dictionary<string, int> Bag { get; } = [];
    public bool Harvested;
    /// <summary>Who this was. Needed when it rises again, or when its skills are absorbed.</summary>
    public required Creature Body;
}

public sealed class Skill
{
    public required SkillDef Def { get; init; }
    public required SkillSource Source { get; init; }
    public int Level = 1;
    /// <summary>Deed count when the current level was reached.</summary>
    internal double Mark;
    /// <summary>How much of its power the System lets it have. 0 stands for never corrected.</summary>
    public double Worth { get; internal set; }
    public double Power => Worth <= 0 ? 1 : Worth;
    public double Progress(Creature c) => Level >= 10 ? 1
        : Math.Clamp((c.Deeds[(int)Def.Training] - Mark) / (Def.TrainingStep * Level), 0, 1);
}

/// <summary>A family with a power in its blood. Its members stay ordinary members of their species.</summary>
public sealed class Bloodline
{
    public required string Name { get; init; }
    public string Description { get; init; } = "";
    public required IReadOnlyList<BloodStageDef> Stages { get; init; }
    public int Living { get; internal set; }
    /// <summary>Most carriers alive at the same time.</summary>
    public int Peak { get; internal set; }
    public bool Ended { get; internal set; }
}

public sealed class Creature
{
    // Everything that is read in every tick comes first, because fields that are declared together share a cache line.
    public required int Id { get; init; }
    public required SpeciesDef Species { get; set; }
    public Colony? Colony { get; internal set; }
    /// <summary>Only for people with a job or a guild card.</summary>
    public PersonInfo? Person { get; internal set; }
    public EvolutionDef? EvolvingTo { get; internal set; }
    public Creature? Target;
    private double[] _mods = new double[Enum.GetValues<Stat>().Length];
    public double[] Deeds { get; private set; } = new double[Enum.GetValues<Deed>().Length];
    /// <summary>A ward swallows damage until it is used up or fades.</summary>
    public double Ward { get; internal set; }
    internal long WardUntil;

    /// <summary>A save from an older version may know fewer stats and deeds.</summary>
    internal void FitTables()
    {
        if (_mods.Length < Enum.GetValues<Stat>().Length) Array.Resize(ref _mods, Enum.GetValues<Stat>().Length);
        if (Deeds.Length < Enum.GetValues<Deed>().Length) { var d = Deeds; Array.Resize(ref d, Enum.GetValues<Deed>().Length); Deeds = d; }
    }
    public long BirthTick, DeathTick = -1, LifespanTicks;
    /// <summary>Copies of values that are read all the time. SkillsChanged and Refresh keep them up to date.</summary>
    [NotSaved] internal double Leadership, Appetite, Pace, Burn;
    [NotSaved] private double _maxEnergy;
    public double Energy, Hp, Mp;
    public double MaxHp { get; private set; }
    public double MaxMp { get; private set; }
    /// <summary>Poison still in the body.</summary>
    public double Poison { get; internal set; }
    internal double MoveBudget;
    internal long BirthDue = -1, LastHurt = -10000;
    /// <summary>Caught in a snare until this tick.</summary>
    public long StunnedUntil { get; internal set; }
    /// <summary>What its hands have learned, beside everything else. See World.Trades.cs.</summary>
    public Trade? Trade { get; internal set; }
    /// <summary>Bottles, meals and slips of paper that it carries.</summary>
    public List<Provision> Pack { get; } = [];
    /// <summary>What it has taken and still feels.</summary>
    public List<Tonic> Tonics { get; } = [];
    internal long NextCraft, NextSip;
    /// <summary>The one it measures itself against, 0 for nobody, and until when the two leave each other alone.</summary>
    public int RivalId { get; internal set; }
    public long RivalRest { get; internal set; }
    /// <summary>The school whose secret it knows, and how well: 1 pupil, 2 may teach, 3 master.</summary>
    public Dojo? Art { get; internal set; }
    public int ArtGrade { get; internal set; }
    /// <summary>Until then it only pretends to fight, and with whom. See World.FixedFight.cs.</summary>
    internal long StagedUntil;
    internal int StagedWith;
    /// <summary>Not dead, only somewhere else: another town, another world, inside of something.</summary>
    public bool Departed { get; internal set; }
    /// <summary>Somebody has given their word for it.</summary>
    public bool Promised { get; internal set; }
    internal long LastTripHome { get; set; }
    public int X, Y, PrevX, PrevY;
    public int Level = 1;
    public Goal Goal = Goal.Idle;
    public int GoalX, GoalY;
    internal int Crowd;
    /// <summary>Its place in the working memory of the neighbour scan. The name is old, but saves contain it.</summary>
    internal int NextInBucket;

    public string Name = "";
    public string Title = "";
    public string FullName => Title == "" ? Name : $"{Name} the {Title}";
    public bool Female;
    public int MotherId = -1, FatherId = -1;
    public string MotherName = "", FatherName = "";
    public int Generation = 1;
    public Genes Genes;
    public Personality Personality;

    public long LastMoveTick;
    /// <summary>KnowsMagic: has a spell for use outside of a fight.</summary>
    [NotSaved] internal bool KnowsHealing, KnowsMagic;
    /// <summary>Tells the world that its level or leadership is different now. See World.Note.</summary>
    [NotSaved] internal Action<Creature>? Changed;
    [NotSaved] private int _notedLevel;
    public bool Alive => DeathTick < 0;
    public bool Adult;
    public bool Notable;
    /// <summary>0.4 for a newborn up to 1 for an adult.</summary>
    public double Maturity = 1;

    /// <summary>Rises with every evolution.</summary>
    public int LevelCap { get; internal set; } = 10;
    /// <summary>Strength kept from the levels of earlier forms.</summary>
    public double Legacy { get; internal set; }
    /// <summary>The best basic attributes of all its forms so far: strength, endurance, agility, magic, mind, spirit.</summary>
    internal double[] Roots = [];
    /// <summary>For undead: what it was when it was alive.</summary>
    public SpeciesDef? InLife { get; internal set; }
    /// <summary>Levels gained in earlier forms or classes.</summary>
    public int PastLevels { get; internal set; }
    /// <summary>All levels together. The best measure of experience, because the level itself starts again.</summary>
    public int TotalLevel => PastLevels + Level;
    /// <summary>How many times it has evolved.</summary>
    public int Evolved { get; internal set; }
    public double Xp;
    public double XpToNext => (uint)Level < (uint)XpSteps.Length ? XpSteps[Level] : 6 * Math.Pow(Level, 1.5);
    private static readonly double[] XpSteps = Enumerable.Range(0, 200).Select(l => 6 * Math.Pow(l, 1.5)).ToArray();
    public int Children;
    public int Kills;
    public Dictionary<string, int> KillsBySpecies { get; } = [];

    // ---- Skills ----
    public List<Skill> Skills { get; } = [];
    /// <summary>0 to 1 per skill id: how easily it learns what its parents knew.</summary>
    public Dictionary<string, double> Affinity { get; } = [];
    /// <summary>How many generations in a row have mastered a skill.</summary>
    internal Dictionary<string, int> Streak { get; } = [];
    public double Mod(Stat s) => _mods[(int)s];
    public Skill? Find(string id) { foreach (var s in Skills) if (s.Def.Id == id) return s; return null; }
    public bool Knows(string id, int level = 1) => Find(id) is { } s && s.Level >= level;
    /// <summary>Learned skills need a slot. Inborn powers do not, and neither do those that change the rules: of them nobody learns more than two.</summary>
    public int SlotsUsed => Skills.Count(s => s.Source is (SkillSource.Learned or SkillSource.Absorbed or SkillSource.Remembered or SkillSource.Merged) && s.Def.Rule == SkillRule.None);
    public int Slots => 4 + 2 * Math.Max(Person?.Class is { } k ? k.Tier - 1 : 0, Species.Tier) + (int)(Species.Attributes.Mind / 10);
    internal void SkillsChanged()
    {
        Array.Clear(_mods);
        Rules = 0;
        foreach (var s in Skills)
        {
            Rules |= s.Def.RuleBit;
            foreach (var (stat, perLevel) in s.Def.Effects) _mods[(int)stat] += perLevel * s.Level * s.Power;
        }
        (Unseen, OddEyes) = ((Rules & World.UnseenRules) != 0, (Rules & World.SeeingRules) != 0);
        if (RuleState != null) foreach (var m in RuleState.Marks) _mods[(int)m.Stat] += m.Value;
        foreach (var p in Parts)
        {
            foreach (var (stat, perLevel) in p.Def.Effects) _mods[(int)stat] += perLevel * p.Level;
            foreach (var m in p.Chosen)
                foreach (var (stat, value) in m.Effects) _mods[(int)stat] += value;
        }
        foreach (var i in Items)
        {
            double strength = i.Strength;
            if (strength <= 0) continue;
            foreach (var (stat, value) in i.Def.Effects) _mods[(int)stat] += value * i.Quality * (i.Name != "" ? 1.2 : 1) * strength;
            if (i.Grip != null) foreach (var (stat, value) in i.Grip.Effects) _mods[(int)stat] += value * strength;
            if (i.Core != null) foreach (var (stat, value) in i.Core.Effects) _mods[(int)stat] += value * strength * (i.Core.Element != "" && Attunement?.Id == i.Core.Element ? 1.5 : 1);
            foreach (var e in i.Enchantments)
                foreach (var (stat, value) in e.Effects) _mods[(int)stat] += value * strength;
        }
        foreach (var t in Tonics) foreach (var (stat, value) in t.Def.Effects) _mods[(int)stat] += value * t.Quality;
        if (Trade is { Def.Ranks.Count: > 0 } trade) foreach (var (stat, value) in trade.Def.Ranks[trade.Rank].Effects) _mods[(int)stat] += value;
        if (Person?.Class != null)
        {
            foreach (var (stat, value) in Person.Class.Effects) _mods[(int)stat] += value;
            foreach (var old in Person.Mastered)
                foreach (var (stat, value) in old.Effects) _mods[(int)stat] += value * 0.3;
        }
        if (Art is { } art) _mods[(int)art.Stat] += World.ArtValue(art, ArtGrade);
        if (Contract is { } spirit) foreach (var (stat, value) in World.Terms(spirit)) _mods[(int)stat] += value;
        if (Concept != null) foreach (var (stat, value) in Concept.Effects) _mods[(int)stat] += value * (Species.Tier + 1);
        if (ThinAir > 0) { _mods[(int)Stat.Damage] -= 0.25 * ThinAir; _mods[(int)Stat.Regeneration] -= 0.5 * ThinAir; _mods[(int)Stat.Speed] -= 0.1 * ThinAir; }
        if (Biome is { Effects.Count: > 0 } && !Biome.HomeOf[Species.Index])
            foreach (var (stat, value) in Biome.Effects) _mods[(int)stat] += value;
        if (Place is { Def.Effects.Count: > 0 } && (Place.Def.Rule != PlaceRule.Throne || IsKeeper))
            foreach (var (stat, value) in Place.Def.Effects) _mods[(int)stat] += value;
        if (Law is { Effects.Count: > 0 }) foreach (var (stat, value) in Law.Effects) _mods[(int)stat] += value;
        if (Mood != null)
            foreach (var (stat, value) in Mood.Likes[Species.Index] ? Mood.LikedEffects : Mood.Effects) _mods[(int)stat] += value;
        if (Zone != null)
            foreach (var (stat, value) in Species.Undead ? Zone.UndeadEffects : Zone.Effects) _mods[(int)stat] += value;
        if (Attunement != null)
            foreach (var (stat, value) in Attunement.Attuned) _mods[(int)stat] += value * AttunementEffect;
        _hasBolt = KnowsHealing = KnowsMagic = false;
        foreach (var s in Skills)
        {
            if (s.Def.Active is not { } a) continue;
            _hasBolt |= a.Kind == ActiveKind.Bolt;
            KnowsHealing |= a.Kind == ActiveKind.Heal;
            KnowsMagic |= a.Kind != ActiveKind.Bolt;
        }
        Refresh();
    }

    public Bloodline? Blood;
    /// <summary>0 to 1. Fades when carriers have children outside the family.</summary>
    public double BloodStrength;
    /// <summary>0 while the power sleeps.</summary>
    public int BloodStage;
    internal double BloodMark;

    internal long EvolveDue;
    /// <summary>Ticks until its evolution is complete.</summary>
    public long EvolvesIn(World w) => EvolvingTo == null ? long.MaxValue : EvolveDue - w.TickCount;
    /// <summary>Earlier forms, oldest first.</summary>
    public List<string> FormerForms { get; } = [];

    /// <summary>Whoever raised this undead. It does not attack its master's kin.</summary>
    public Creature? Master;
    public Bond Bond { get; internal set; }
    /// <summary>What it remembers about single others. Empty for simple minds.</summary>
    public List<Memory> Memories { get; } = [];
    /// <summary>Who took it in as an orphan. The lineage is stored plus one, 0 means none.</summary>
    public int FosterId { get; internal set; }
    public int FosterLineage { get; internal set; }
    public string FosterName { get; internal set; } = "";
    internal bool Settled;
    /// <summary>A quest that not even death has ended.</summary>
    public Quest? Oath { get; internal set; }
    internal long OathUntil;
    internal List<int> Comrades { get; } = [];
    /// <summary>What it looks like to everybody else, and whose face it is. Null for all who wear their own.</summary>
    public SpeciesDef? Mask { get; internal set; }
    public int MaskId { get; internal set; }
    /// <summary>Came back from the dead by the hand of a god.</summary>
    public bool Returned { get; internal set; }
    /// <summary>How often it was called back in the temple.</summary>
    public int TimesReturned { get; internal set; }
    /// <summary>For books: ids of the skills written in it.</summary>
    public List<string> Pages { get; } = [];
    /// <summary>Something that lives inside, and what it is up to.</summary>
    public Parasite? Guest { get; internal set; }
    /// <summary>Locked behind a seal until this moment. 0 for all who are free.</summary>
    public long SealedUntil { get; internal set; }
    internal bool SealForgotten;
    /// <summary>How many people a monster has saved, and until when the guild does not want to be asked again.</summary>
    public int PeopleSaved { get; internal set; }
    internal long CardRefused;
    /// <summary>On a raid into the dungeon upstairs. While sneaking nobody in town has noticed it.</summary>
    public RaidParty? Raid { get; internal set; }
    public bool Sneaking { get; internal set; }
    public MonsterShop? Shop { get; internal set; }
    /// <summary>Who holds it prisoner, and whom it holds.</summary>
    public Creature? Captor { get; internal set; }
    public Creature? Prisoner { get; internal set; }
    public double Ransom { get; internal set; }
    internal long CaughtTick;
    /// <summary>For those who sit at the stairs.</summary>
    public Dictionary<string, double> Tolls { get; } = [];
    internal int PostTile;
    /// <summary>May be in the town without being an enemy.</summary>
    public bool Welcome => Species.Untouchable || Stray || Oath != null || Sneaking || Species.Vermin || Species.Worm || Bond is Bond.Tamed or Bond.Summoned or Bond.Contracted;
    /// <summary>For cats: whom it has chosen, until when, and how many lives are left.</summary>
    public Creature? Chosen { get; internal set; }
    internal long BoredTick;
    public int Lives { get; internal set; }
    /// <summary>Lost its master in the town and is looking for the way out.</summary>
    public bool Stray { get; internal set; }
    /// <summary>When a summoned being returns to where it came from. 0 for all others.</summary>
    public long LeavesTick { get; internal set; }
    public int Minions { get; internal set; }

    /// <summary>Raw material for a better body, gained by eating.</summary>
    public double Biomass { get; internal set; }
    public List<BodyPart> Parts { get; } = [];
    public BodyPart? Part(string id) { foreach (var p in Parts) if (p.Def.Id == id) return p; return null; }
    /// <summary>Species whose taste is no longer new.</summary>
    public HashSet<string> Tasted { get; } = [];
    internal string TasteOf = "";
    internal double TasteProgress;
    /// <summary>Id of the part it is saving biomass for.</summary>
    public string? NextPart { get; internal set; }

    public List<Item> Items { get; } = [];
    public Item? Equipped(ItemSlot slot) { foreach (var i in Items) if (i.Def.Slot == slot) return i; return null; }
    /// <summary>How many members of the guild it has killed.</summary>
    public int VictimsOfGuild { get; internal set; }
    /// <summary>Materials it carries.</summary>
    public Dictionary<string, int> Bag { get; } = [];

    /// <summary>Kind of mana at the place where it stands.</summary>
    public ManaDef? Zone { get; internal set; }
    /// <summary>0 to 1: how much mana it misses here. Strong monsters are weaker where the mana is thin.</summary>
    public double ThinAir { get; internal set; }
    /// <summary>What a spirit is made of.</summary>
    public ConceptDef? Concept { get; internal set; }
    /// <summary>The spirit it has made a contract with.</summary>
    public Creature? Contract { get; internal set; }
    /// <summary>It has not died, but become part of another spirit.</summary>
    internal bool Rejoined;
    /// <summary>A god has taken it out of the world. Nothing is left behind.</summary>
    internal bool Unmade;
    /// <summary>Days spent in every landscape. Decides into what it can change.</summary>
    public double[] LandDays = [];
    public double DaysIn(BiomeDef b) => b.Number < LandDays.Length ? LandDays[b.Number] : 0;
    /// <summary>The landscape around it.</summary>
    public BiomeDef? Biome { get; internal set; }
    /// <summary>The special place it is in, and what is going on on its floor.</summary>
    public Place? Place { get; internal set; }
    public MoodDef? Mood { get; internal set; }
    [NotSaved] internal LawDef? Law;
    /// <summary>Kind of mana that has become part of it.</summary>
    public ManaDef? Attunement { get; internal set; }
    public double AttunementStrength { get; internal set; }
    /// <summary>The strength in steps, so that the attributes do not have to be recalculated all the time.</summary>
    internal double AttunementEffect => Math.Floor(AttunementStrength * 10 + 1e-9) / 10;
    internal double[] Dwell = [];
    /// <summary>Name of its kind, for example "Fire Slime".</summary>
    public string Kind => Concept != null && Species.ConceptName != "" ? string.Format(Species.ConceptName, Concept.Name) : Species.ElementName != "" && Attunement != null ? string.Format(Species.ElementName, Attunement.Name) : Species.Name;
    /// <summary>Inherited looks, 0 to 1: shade of skin, fur or slime, and its hue.</summary>
    public double Shade => Genes.Shade;
    public double Hue => Genes.Hue;

    /// <summary>The floor it was born on and knows best.</summary>
    public int HomeFloor { get; internal set; }

    /// <summary>Solid mana that strong monsters grow inside. Above 1 it counts as a core.</summary>
    public double CoreSize;
    /// <summary>Rises with every foreign core. Above 3 the own core cracks.</summary>
    public double CoreStrain { get; internal set; }
    /// <summary>0 without a core. Each rank needs four times the size of the one before.</summary>
    public int CoreRank
    {
        get
        {
            if (CoreSize < 1) return 0;
            if (_rankedSize != CoreSize) (_rankedSize, _rank) = (CoreSize, Math.Min(6, 1 + (int)(Math.Log(CoreSize) / Math.Log(4) + 1e-9)));
            return _rank;
        }
    }
    [NotSaved] private double _rankedSize;
    [NotSaved] private int _rank;
    public string CoreName => CoreRank switch { 0 => "none", 1 => "faint", 2 => "dim", 3 => "clear", 4 => "bright", 5 => "radiant", _ => "sovereign" };

    public bool HasPickaxe { get; internal set; }
    public bool IsGuardian { get; internal set; }
    /// <summary>Chosen by the core to rule one floor. Stays on it.</summary>
    public bool IsKeeper { get; internal set; }
    /// <summary>The fight for a post it is part of.</summary>
    public Duel? Duel { get; internal set; }
    /// <summary>1 to 5, for monsters and people alike: how far it has come from where its kind begins.</summary>
    public int Rung => Person?.Class?.Tier ?? Species.Tier + 1;
    /// <summary>Food on the way to the nest.</summary>
    public double Carry { get; internal set; }
    internal (int Middle, int Entrance)? NestSite;
    internal long GoalUntil, LastThink, ThinkSpan;
    internal int DigStep, DigLeft, NearKin;

    /// <summary>
    /// Recalculates the attributes. They are read very often but change rarely, so they are stored.
    /// Needed after changes to level, genes, species, maturity, skills or core.
    /// </summary>
    internal void Refresh()
    {
        // The Growth gene decides how much each level is worth.
        double power = Maturity * (1 + 0.08 * Genes.Growth * (Level - 1) + Legacy) * (1 + 0.05 * CoreRank);
        var a = Species.Attributes;
        double Root(int i, double own) => i < Roots.Length ? Math.Max(own, Roots[i]) : own;
        Strength = Root(0, a.Strength) * Genes.Strength * Genes.Size * power * (1 + Mod(Stat.Strength));
        Endurance = Root(1, a.Endurance) * Genes.Endurance * Genes.Size * power * (1 + Mod(Stat.Endurance));
        Agility = Root(2, a.Agility) * Genes.Agility * power * (1 + Mod(Stat.Agility));
        Magic = Root(3, a.Magic) * power * (1 + Mod(Stat.Magic));
        Mind = Root(4, a.Mind) * power * (1 + Mod(Stat.Mind));
        Spirit = Root(5, a.Spirit) * power * (1 + Mod(Stat.Spirit));
        MaxHp = (4 + Endurance * 2) * (1 + Mod(Stat.MaxHp));
        MaxMp = (2 + Magic * 2 + Spirit) * (1 + Mod(Stat.MaxMana)) * (1 + 0.25 * CoreRank);
        bool changed = _notedLevel != Level || Leadership != Mod(Stat.Leadership);
        (_notedLevel, Leadership) = (Level, Mod(Stat.Leadership));
        if (changed) Changed?.Invoke(this);
        _maxEnergy = Species.MaxEnergy * Genes.Size * Maturity;
        if (Energy > _maxEnergy) Energy = _maxEnergy;
        Burn = Species.HungerPerDay * Genes.Size * Maturity;
        Appetite = Math.Max(0.3, 1 + Mod(Stat.Hunger));
        Pace = (1 + Mod(Stat.Speed)) * Species.Speed * (0.6 + 0.4 * Genes.Agility) * (0.6 + 0.4 * Maturity);
        _fullThreat = Strength * (1 + Mod(Stat.Damage)) + Endurance * 0.6 + Agility * 0.4 + Mod(Stat.Armor) + (_hasBolt ? Magic : 0);
        // Whatever has shrunk the body: nobody has more life than fits into it.
        if (Hp > MaxHp) Hp = MaxHp;
    }
    /// <summary>Called before the body changes: nothing it has built up is lost.</summary>
    internal void KeepAttributes(double share)
    {
        var a = Species.Attributes;
        double[] now = [a.Strength, a.Endurance, a.Agility, a.Magic, a.Mind, a.Spirit];
        if (Roots.Length == 0) Roots = now;
        else for (int i = 0; i < Roots.Length; i++) Roots[i] = Math.Max(Roots[i], now[i]);
        Legacy += 0.08 * Genes.Growth * (Level - 1) * share;
        PastLevels += Level - 1;
    }
    private double _fullThreat;
    private bool _hasBolt;
    internal bool HasBolt => _hasBolt;

    public double Strength { get; private set; }
    public double Endurance { get; private set; }
    public double Agility { get; private set; }
    public double Magic { get; private set; }
    public double Mind { get; private set; }
    public double Spirit { get; private set; }
    public double MaxEnergy => _maxEnergy > 0 ? _maxEnergy : Species.MaxEnergy * Genes.Size * Maturity;
    public int Sight => Species.Sight + (int)Mod(Stat.Sight);
    /// <summary>Fighting strength in full health.</summary>
    internal double Threat0 => _fullThreat;
    /// <summary>Rough fighting strength, used when deciding whether to attack or run.</summary>
    public double Threat => _fullThreat * (0.3 + 0.7 * Hp / MaxHp) * (Colony == null && Person == null ? 1 : 1 + 0.2 * Math.Min(NearKin, 8));

    public Corpse? TargetCorpse;
    public string LastHarm = "";
    /// <summary>Inside a burrow: cannot be seen or attacked.</summary>
    public bool Hidden;
    /// <summary>What a look around has to know about the skill rules: not everybody notices it, or it sees others differently.</summary>
    [NotSaved] internal bool Unseen, OddEyes;
    internal Creature? Poisoner;
    /// <summary>Damage bonus from a leader nearby.</summary>
    public double Inspired { get; internal set; }

    internal List<int>? Path;
    /// <summary>Hungry enough to look for food, until it is full again.</summary>
    public bool Feeding { get; internal set; }
    /// <summary>Until then the dungeon hides it from hunters. See World.Returns.cs.</summary>
    internal long ShelterUntil;
    internal long NextAttack, NextCast, NextBreed;
    internal Creature? LastAttacker;
    internal Creature? PendingFather;
    /// <summary>Set at the start of every tick.</summary>
    internal int Floor;
    public bool Pregnant => BirthDue >= 0;

    public List<(long Tick, string Text)> LifeLog { get; } = [];

    // Read rarely, and therefore at the end: fields in front of the others would push them out of their cache lines.
    /// <summary>One bit for each rule that its skills bring along, see SkillRules.cs. SkillsChanged keeps it up to date.</summary>
    [NotSaved] internal ulong Rules;
    public RuleState? RuleState { get; internal set; }
    /// <summary>The parents of its parents, as far as anybody knows.</summary>
    internal int[] Elders = [];

    internal void Log(long tick, string text)
    {
        // One line for all levels: only the last one matters.
        if (text.StartsWith("Reached level ") && LifeLog.Count > 1 && LifeLog[^1].Text.StartsWith("Reached level ")) LifeLog.RemoveAt(LifeLog.Count - 1);
        if (LifeLog.Count >= 80)
        {
            // Youth is not forgotten for the sake of one more meal: small things go first, and the birth always stays.
            int small = LifeLog.FindIndex(1, l => World.Small(l.Text));
            LifeLog.RemoveAt(small > 0 && small < 70 ? small : 6);
        }
        LifeLog.Add((tick, text));
    }
}
