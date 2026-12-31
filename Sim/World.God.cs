using System.Text.Json;

namespace IsekaiSim;

/// <summary>What a god can do. The numbers are saved, so only ever add new ones at the end.</summary>
public enum GodPower
{
    Create, Colony, Chest, Trap, Heal, Experience, Level, Skill, Biomass, Evolve, Bloodline, Attune, GiveItem, Enchant, Repair, Name, Strengthen, Carry,
    Poison, Forget, Weaken, BreakItems, Smite, RaiseUndead, Resurrect, OpenRock, CloseRock, Mana, Moss, CoreMana, CoreFloor,
    Plague, Famine, ManaStorm, Earthquake, Blessings, Stampede, Heroes, DemonLord,
    CoreHealth, CoreTemper, CoreShatter, CoreForm, Reincarnate, Unmake,
}

/// <summary>The answer to a deed: whether it happened, and a sentence for the player.</summary>
public readonly record struct GodAnswer(bool Done, string Text)
{
    public static implicit operator string(GodAnswer a) => a.Text;
    public override string ToString() => Text;
}

/// <summary>A disaster or wonder that lasts for some time.</summary>
public sealed class Calamity
{
    public GodPower Kind { get; init; }
    /// <summary>-1 for the whole world.</summary>
    public int Floor { get; init; } = -1;
    public long Started { get; init; }
    public long Until { get; internal set; }
    /// <summary>The sick, or the monsters of the stampede.</summary>
    public List<Creature> Members { get; } = [];
    /// <summary>Everyone the plague has already touched. Nobody falls ill twice.</summary>
    internal HashSet<int> Touched { get; } = [];
    public int Deaths { get; internal set; }
    public int PeopleLost { get; internal set; }
    /// <summary>The storm on the town is over and the monsters run home.</summary>
    public bool Retreating { get; internal set; }
    /// <summary>Only a few that got lost in the town. Nobody has to hear about them.</summary>
    internal bool Strays;
    internal List<Creature> Defenders { get; } = [];
    /// <summary>Steps to the square of the town, and back to the dungeon. Built when needed.</summary>
    internal int[]? WayIn, WayOut;
}

/// <summary>A blessing or curse on the strength of one creature. It ends by itself.</summary>
public sealed class GodMark
{
    public required Creature Who { get; init; }
    /// <summary>What was added to its power. Negative for a curse.</summary>
    public double Amount { get; init; }
    public long Until { get; internal set; }
}

public sealed class BlueprintSkill { public string Id { get; set; } = ""; public int Level { get; set; } = 1; }
public sealed class BlueprintPart { public string Id { get; set; } = ""; public int Level { get; set; } = 1; public List<string> Mutations { get; set; } = []; }
public sealed class BlueprintItem { public string Id { get; set; } = ""; public double Quality { get; set; } = 1; public List<string> Enchantments { get; set; } = []; }

/// <summary>
/// A being somebody has thought up. Whatever is left out (null or empty) is decided by nature. Can be written to a small
/// JSON file and shared. Attributes are factors: 1 is normal for the species.
/// </summary>
public sealed class Blueprint
{
    public string Species { get; set; } = "";
    public string Name { get; set; } = "";
    public string Title { get; set; } = "";
    public bool? Female { get; set; }
    public double? AgeDays { get; set; }
    /// <summary>For undead: the species it was in life.</summary>
    public string InLife { get; set; } = "";
    // Looks
    public double? Shade { get; set; }
    public double? Hue { get; set; }
    /// <summary>Decides hair, clothes and patterns. 0 leaves it to chance.</summary>
    public int Look { get; set; }
    // Body and mind
    public int Level { get; set; } = 1;
    public double? Size { get; set; }
    public double? Growth { get; set; }
    public double? Strength { get; set; }
    public double? Endurance { get; set; }
    public double? Agility { get; set; }
    public double? Magic { get; set; }
    public double? Mind { get; set; }
    public double? Spirit { get; set; }
    public double? Bravery { get; set; }
    public double? Curiosity { get; set; }
    public double? Sociability { get; set; }
    // Powers
    public string Mana { get; set; } = "";
    public double ManaStrength { get; set; } = 0.6;
    public List<BlueprintSkill> Skills { get; set; } = [];
    public List<BlueprintPart> Parts { get; set; } = [];
    public List<BlueprintItem> Items { get; set; } = [];
    /// <summary>Rank of its monster core, 0 to 6.</summary>
    public int CoreRank { get; set; }
    public string Bloodline { get; set; } = "";
    public double BloodStrength { get; set; } = 1;
    /// <summary>How many stages of the bloodline are already awake.</summary>
    public int BloodStage { get; set; } = 1;
    // Only for people
    public string Class { get; set; } = "";
    public int Rank { get; set; }
    public double? Gold { get; set; }
    public string Motive { get; set; } = "";
    /// <summary>"town", "colony", "wild", or empty for what suits it best.</summary>
    public string Home { get; set; } = "";
    // A soul from another world
    public bool Isekai { get; set; }
    public string Gift { get; set; } = "";
    public string Story { get; set; } = "";

    /// <summary>Highest and lowest factors that can be chosen.</summary>
    public const double Least = 0.6, Most = 3, MostGene = 1.6;
    public const int MostSkills = 16;
    /// <summary>Made by a god without limits: every skill, any level, numbers that nature does not know. Worlds with limits ignore it.</summary>
    public bool Unbound { get; set; }
    /// <summary>For spirits: the id of the concept it is a part of. Empty: chance decides.</summary>
    public string Concept { get; set; } = "";
    public const int HighestLevel = 200;
    [System.Text.Json.Serialization.JsonIgnore] public double Highest => Unbound ? 10 : Most;
    [System.Text.Json.Serialization.JsonIgnore] public int SkillRoom => Unbound ? 200 : MostSkills;

    private static readonly JsonSerializerOptions Options = new()
    { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower, WriteIndented = true, ReadCommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true, PropertyNameCaseInsensitive = true, DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull };

    public string ToJson() => JsonSerializer.Serialize(this, Options);
    public Blueprint Clone() => JsonSerializer.Deserialize<Blueprint>(ToJson(), Options)!;

    /// <summary>Reads a being from text and checks everything. Null if it cannot be used at all; the notes tell what was wrong or left out.</summary>
    public static Blueprint? FromJson(string text, Content content, out List<string> notes)
    {
        notes = [];
        if (text.Length > 200_000) { notes.Add("This is far too long for one being"); return null; }
        Blueprint? b;
        try { b = JsonSerializer.Deserialize<Blueprint>(text, Options); }
        catch (Exception e) when (e is JsonException or NotSupportedException or InvalidOperationException) { notes.Add("This text does not describe a being. It may be damaged or cut off"); return null; }
        if (b == null || string.IsNullOrWhiteSpace(b.Species)) { notes.Add("This text does not say what kind of being it is"); return null; }
        if (!content.Species.Exists(s => s.Id == b.Species)) { notes.Add($"The creature '{Short(b.Species)}' does not exist here. Maybe it comes from a mod that is missing"); return null; }
        notes = b.Clean(content);
        return b;
    }

    private static string Short(string? s) => s == null ? "" : s.Length > 40 ? s[..40] + "..." : s;
    /// <summary>One line without control characters.</summary>
    private static string Line(string? s, int most)
    {
        string t = string.Join(' ', new string((s ?? "").Select(ch => char.IsControl(ch) ? ' ' : ch).ToArray()).Split(' ', StringSplitOptions.RemoveEmptyEntries));
        return t.Length > most ? t[..most].TrimEnd() : t;
    }

    /// <summary>Removes what does not exist or does not fit the body, and tells what it was. The species must be known.</summary>
    public List<string> Clean(Content content)
    {
        var notes = new List<string>();
        var s = content.Species.Find(x => x.Id == Species)!;
        (Name, Title, Motive, Story) = (Line(Name, 24), Line(Title, 30), Line(Motive, 40), Line(Story, 300));
        (InLife, Mana, Bloodline, Class, Home, Gift) = (InLife ?? "", Mana ?? "", Bloodline ?? "", Class ?? "", Home ?? "", Gift ?? "");
        Skills = (Skills ?? []).Where(x => x?.Id != null).ToList();
        Parts = (Parts ?? []).Where(x => x?.Id != null).ToList();
        Items = (Items ?? []).Where(x => x?.Id != null).ToList();

        double? Within(double? v, double low, double high) => v is not { } n || double.IsNaN(n) ? null : Math.Clamp(n, low, high);
        (Size, Growth) = (Within(Size, 0.7, MostGene), Within(Growth, Least, MostGene));
        (Strength, Endurance, Agility) = (Within(Strength, Least, Highest), Within(Endurance, Least, Highest), Within(Agility, Least, Highest));
        (Magic, Mind, Spirit) = (Within(Magic, 1, Highest), Within(Mind, 1, Highest), Within(Spirit, 1, Highest));
        (Shade, Hue) = (Within(Shade, 0, 1), Within(Hue, 0, 1));
        (Bravery, Curiosity, Sociability) = (Within(Bravery, 0, 1), Within(Curiosity, 0, 1), Within(Sociability, 0, 1));
        ManaStrength = Within(ManaStrength, 0.1, 1) ?? 0.6;
        BloodStrength = Within(BloodStrength, 0.1, 1) ?? 1;
        Look = Math.Max(0, Look);
        bool person = s.Lineage == "people";
        AgeDays = Within(AgeDays, person ? s.MaturityDays : 0, s.LifespanDays * 0.95);

        if (InLife != "" && content.Species.Find(x => x.Id == InLife) is not { Undead: false }) { notes.Add($"Unknown former life '{Short(InLife)}'"); InLife = ""; }
        if (!s.Undead) InLife = "";
        ClassDef? k = null;
        if (Class != "" && !person) { notes.Add($"Only people have a class, so '{Short(Class)}' was left out"); Class = ""; }
        else if (Class != "" && (k = content.Classes.Find(x => x.Id == Class)) == null) { notes.Add($"Unknown class '{Short(Class)}'"); Class = ""; }
        Rank = person ? Math.Clamp(Rank, 0, 6) : 0;
        Gold = person ? Within(Gold, 0, 100_000) : null;
        if (Home is not ("" or "town" or "colony" or "wild")) { notes.Add($"Unknown home '{Short(Home)}'"); Home = ""; }
        if (Home == "town" && !person) { notes.Add("Only people can live in the town"); Home = ""; }
        if (Home == "colony" && s.Caste == "" && s.Colony == null) { notes.Add($"No colony takes in {s.Name}"); Home = ""; }
        Level = Math.Clamp(Level, 1, Unbound ? HighestLevel : k?.LevelCap ?? s.LevelCap);
        Concept ??= "";
        if (Concept != "" && (!s.Conceptual || !content.Concepts.Exists(o => o.Id == Concept))) { notes.Add(s.Conceptual ? $"Unknown concept '{Short(Concept)}'" : $"{s.Name} is no spirit and stands for nothing"); Concept = ""; }

        if (Mana != "" && !content.ManaKinds.Exists(m => m.Id == Mana)) { notes.Add($"Unknown mana '{Short(Mana)}'"); Mana = ""; }
        if (Bloodline != "")
        {
            var line = content.Bloodlines.Find(x => x.Id == Bloodline);
            if (line == null) { notes.Add($"Unknown bloodline '{Short(Bloodline)}'"); Bloodline = ""; }
            else if (!Content.Matches(s, line.OnlyFor)) { notes.Add($"The blood of {line.Name} does not flow in {s.Name}"); Bloodline = ""; }
            else BloodStage = Math.Clamp(BloodStage, 0, line.Stages.Count);
        }
        bool KeepSkill(string id)
        {
            var def = content.Skills.Find(x => x.Id == id);
            if (def == null) { notes.Add($"Unknown skill '{Short(id)}'"); return false; }
            if (Unbound || def.Allowed[s.Index]) return true;
            notes.Add($"The body of a {s.Name} cannot hold {def.Name}");
            return false;
        }
        Skills = Skills.Where(x => KeepSkill(x.Id)).DistinctBy(x => x.Id).ToList();
        if (Skills.Count > SkillRoom) { notes.Add($"More than {SkillRoom} skills do not fit into one head"); Skills = Skills.Take(SkillRoom).ToList(); }
        foreach (var x in Skills) x.Level = Math.Clamp(x.Level, 1, 10);
        if (Gift != "" && !KeepSkill(Gift)) Gift = "";

        bool KeepPart(BlueprintPart x)
        {
            if ((s.Parts.Find(p => p.Id == x.Id) ?? (Unbound ? content.Parts.Find(p => p.Id == x.Id) : null)) is not { } def) { notes.Add(content.Parts.Exists(p => p.Id == x.Id) ? $"{s.Name} has no such body part: {x.Id}" : $"Unknown body part '{Short(x.Id)}'"); return false; }
            x.Level = Math.Clamp(x.Level, 1, def.MaxLevel);
            var wanted = x.Mutations ?? [];
            x.Mutations = [];
            foreach (var id in wanted)
            {
                if (def.Mutations.Find(m => m.Id == id) is not { } m) notes.Add($"Unknown mutation '{Short(id)}' of {def.Name}");
                else if (m.At > x.Level) notes.Add($"{m.Name} needs {def.Name} at level {m.At}");
                else if (def.Mutations.Exists(o => o.At == m.At && x.Mutations.Contains(o.Id))) notes.Add($"{def.Name} can only mutate once at level {m.At}");
                else x.Mutations.Add(id);
            }
            return true;
        }
        Parts = Parts.Where(KeepPart).DistinctBy(x => x.Id).ToList();

        var slots = new HashSet<ItemSlot>();
        bool KeepItem(BlueprintItem x)
        {
            if (content.Items.Find(i => i.Id == x.Id) is not { } def) { notes.Add($"Unknown item '{Short(x.Id)}'"); return false; }
            if (!s.UsesItems && !Unbound) { notes.Add($"{s.Name} has no hands for: {def.Name}"); return false; }
            if (k != null && !Unbound && !World.Suits(k, def)) { notes.Add($"{k.Name} has never learned to use: {def.Name}"); return false; }
            if (!slots.Add(def.Slot)) { notes.Add($"There is room for only one {def.Slot.ToString().ToLowerInvariant()}: {def.Name} was left out"); return false; }
            x.Quality = double.IsNaN(x.Quality) ? 1 : Math.Clamp(x.Quality, 0.5, 2);
            var wanted = x.Enchantments ?? [];
            x.Enchantments = [];
            foreach (var id in wanted)
            {
                if (content.Enchantments.Find(e => e.Id == id) is not { } e) notes.Add($"Unknown enchantment '{Short(id)}'");
                else if (e.Slots.Count > 0 && !e.Slots.Contains(def.Slot)) notes.Add($"{def.Name} cannot hold the enchantment {e.Name}");
                else if (x.Enchantments.Count >= (Unbound ? 6 : 2)) notes.Add($"{def.Name} holds two enchantments at most");
                else if (!x.Enchantments.Contains(id)) x.Enchantments.Add(id);
            }
            return true;
        }
        Items = Items.Where(KeepItem).ToList();
        CoreRank = Math.Clamp(CoreRank, 0, 6);
        if (CoreRank > 0 && !Unbound && (person || s.Undead)) { notes.Add($"{(person ? "People" : "The undead")} do not grow monster cores"); CoreRank = 0; }
        return notes;
    }
}

/// <summary>
/// Everything a god can do. All methods are called from outside, between two ticks. They answer with a sentence and
/// change nothing when they refuse. Lasting effects run in GodTick.
/// </summary>
public sealed partial class World
{
    public List<Calamity> Calamities { get; } = [];
    public List<GodMark> Marks { get; } = [];
    public Creature? DemonLord { get; private set; }
    /// <summary>The last party of heroes a god has called, as long as some of them live.</summary>
    public List<Creature> Heroes { get; } = [];
    public int GodDeeds { get; private set; }
    /// <summary>Who came out of the last deed. The game selects it.</summary>
    [field: NotSaved] public Creature? LastCreated { get; private set; }
    private readonly HashSet<int> _namedByGod = [];

    // ---- Divine power ----

    /// <summary>When on, every deed costs faith.</summary>
    public bool FaithLimited { get; set; }
    public double Faith { get; private set; } = 40;
    public const double MostFaith = 200;
    public double FaithPerDay { get; private set; }
    private long _faithTick;
    private double _ownDrama;

    /// <summary>Usual price in faith. Large or rare wishes cost more.</summary>
    public static double GodCost(GodPower power) => power switch
    {
        GodPower.OpenRock or GodPower.CloseRock => 1,
        GodPower.Heal or GodPower.Moss or GodPower.Repair => 4,
        GodPower.Trap or GodPower.Experience or GodPower.Biomass or GodPower.Poison => 5,
        GodPower.Create or GodPower.Carry or GodPower.BreakItems => 6,
        GodPower.Level or GodPower.Weaken => 8,
        GodPower.Skill or GodPower.Attune or GodPower.GiveItem or GodPower.Forget or GodPower.RaiseUndead => 12,
        GodPower.Enchant or GodPower.Smite => 15,
        GodPower.CoreHealth or GodPower.CoreTemper => 20,
        GodPower.Bloodline => 30, GodPower.Evolve or GodPower.Reincarnate => 35, GodPower.Colony or GodPower.Resurrect => 40,
        GodPower.ManaStorm or GodPower.Earthquake => 45, GodPower.Famine or GodPower.Blessings => 50, GodPower.Plague or GodPower.Heroes => 60,
        GodPower.Stampede => 70, GodPower.CoreFloor or GodPower.CoreForm => 80, GodPower.DemonLord or GodPower.CoreShatter => 100,
        _ => 10,
    };

    private static GodAnswer No(string why) => new(false, why);

    /// <summary>Takes the price, or explains what is missing. Always the last check before the deed.</summary>
    private bool Unpaid(GodPower power, double factor, out GodAnswer answer)
    {
        answer = default;
        if (CardSays(power) is { } no) { answer = No(no); return true; }
        _deed = power;
        if (!FaithLimited) return false;
        double cost = Math.Min(MostFaith, Math.Max(0.5, Math.Round(GodCost(power) * factor, 1)));
        if (Faith + 1e-9 < cost) { answer = No($"This needs {cost:0.#} faith, and you have only {Faith:0.#}"); return true; }
        Faith -= cost;
        return false;
    }

    private GodAnswer Done(string text, Creature? c = null, int y = -1)
    {
        GodDeeds++;
        Witness(c, y);
        CardCounts(c);
        GodSettle();
        return new GodAnswer(true, text);
    }

    /// <summary>The newly created appear and the dead leave at once, even while the world is paused.</summary>
    private void GodSettle()
    {
        LiftMarks();
        foreach (var c in Creatures)
        {
            if (c.Alive) continue;
            c.Target = c.LastAttacker = c.Poisoner = c.PendingFather = c.Master = c.Contract = null;
            c.TargetCorpse = null;
            c.Path = null;
        }
        Creatures.RemoveAll(c => !c.Alive);
        FlushNewborn();
    }

    private static double Drama(Importance i) => i switch { Importance.Major => 1.5, Importance.Historic => 5, Importance.Normal => 0.4, _ => 0 };

    /// <summary>A deed of the god himself does not impress the faithful twice.</summary>
    private void GodRecord(Importance importance, string text, Creature? c = null)
    {
        _lastMiracle = TickCount;
        Record(importance, text, c);
        _ownDrama += Drama(importance);
    }

    /// <summary>Faith grows slowly with the number of people, and faster in dramatic times.</summary>
    private void GrowFaith()
    {
        double drama = 0;
        for (int i = Chronicle.Count - 1; i >= 0 && Chronicle[i].Tick >= _faithTick; i--) drama += Drama(Chronicle[i].Importance);
        FaithPerDay = 2 + 0.12 * Creatures.Count(c => c.Species.Lineage == "people") + Math.Clamp(drama - _ownDrama, 0, 15) + Devotion;
        Faith = Math.Min(MostFaith, Faith + FaithPerDay);
        (_faithTick, _ownDrama) = (TickCount, 0);
    }

    // ---- Shared checks ----

    private string? Gone(Creature c) => (_aim = c).Alive ? null : $"{c.FullName} is no longer among the living. Blessings and curses cannot reach it";

    private string? GroundProblem(int x, int y) => x < 0 || y < 0 || x >= W || y >= H ? "There is nothing out there"
        : Rock[y * W + x] ? "There is only solid stone. Choose open ground" : null;

    private bool TownRow(int y) => HasTown && y < FloorHeight;
    /// <summary>Hermits are people too, even without a guild card.</summary>
    private static bool IsMonster(Creature c) => c.Person == null && c.Species.Lineage != "people";
    private bool StampedeNow => Calamities.Exists(k => k.Kind == GodPower.Stampede && !k.Retreating);
    private const string TownWard = "The wards of the town keep monsters out. Only a stampede breaks them";

    /// <summary>For things that stay where they are put.</summary>
    private string? FreePlace(ref int x, ref int y) => Almighty
        ? MakeRoom(ref x, ref y, t => _link[t] == 0 && !Burrow[t] && !Nest[t] && !Traps.ContainsKey(t) && !Waystones.Contains(t) && !Chests.Exists(k => k.Y * W + k.X == t) && (Core == null || t != Core.Y * W + Core.X))
        : PlaceProblem(x, y);

    private string? PlaceProblem(int x, int y)
    {
        if (GroundProblem(x, y) is { } why) return why;
        int tile = y * W + x;
        if (TownRow(y)) return "This belongs into the dungeon, not between the houses";
        if (_link[tile] != 0) return "The stairs must stay free";
        if (Burrow[tile] || Nest[tile]) return "Somebody lives here. Choose a free place";
        if (Traps.ContainsKey(tile) || Chests.Exists(k => k.X == x && k.Y == y)) return "There is already something here";
        return Core != null && Dist(x, y, Core.X, Core.Y) <= 1 ? "The dungeon core tolerates nothing so close to it" : null;
    }

    /// <summary>Tiles of a round area on one floor. Also used to show the area on the map.</summary>
    public IEnumerable<int> GodArea(int x, int y, int radius)
    {
        int floor = FloorOf(y);
        for (int yy = y - radius; yy <= y + radius; yy++)
            for (int xx = x - radius; xx <= x + radius; xx++)
                if (xx >= 0 && yy >= 0 && xx < W && yy < H && FloorOf(yy) == floor && (xx - x) * (xx - x) + (yy - y) * (yy - y) <= radius * radius + radius * 0.8) yield return yy * W + xx;
    }

    /// <summary>Why a species cannot have a skill right now, or null.</summary>
    public string? SkillProblem(SpeciesDef s, SkillDef def)
    {
        if (Almighty) return null;
        if (!def.Allowed[s.Index]) return $"The body of {A(s.Name.ToLowerInvariant())} cannot hold {def.Name}";
        if (def.Rarity != Rarity.Unique || !_uniqueTaken.Contains(def.Id)) return null;
        var holder = Creatures.Find(c => c.Alive && c.Knows(def.Id));
        return $"{def.Name} exists only once, and {holder?.FullName ?? "somebody"} holds it";
    }

    public static bool Suits(ClassDef k, ItemDef def) => def.Kind == ""
        || (def.Slot == ItemSlot.Weapon ? k.Weapons.Count == 0 || k.Weapons.Contains(def.Kind) : def.Slot != ItemSlot.Armor || k.Armors.Count == 0 || k.Armors.Contains(def.Kind));

    private string Where(int y) => TownRow(y) ? $"in {Town!.Name}" : $"on {FloorText(FloorOf(y))}";

    // ==== Create ====

    /// <summary>The quick way: a grown creature with ordinary talents. Queens bring their colony.</summary>
    public GodAnswer CreateCreature(string speciesId, int x, int y, int level = 1, string? skillId = null, int skillLevel = 1)
    {
        var b = new Blueprint { Species = speciesId, Level = level };
        if (!string.IsNullOrEmpty(skillId)) b.Skills.Add(new BlueprintSkill { Id = skillId, Level = skillLevel });
        return CreateBeing(b, x, y);
    }

    /// <summary>What a being costs, as a factor of the usual price.</summary>
    private double Ambition(SpeciesDef s, Blueprint b)
    {
        int tier = b.Class != "" ? Content.Classes.Find(k => k.Id == b.Class)!.Tier - 1 : s.Tier;
        double f = (1 + tier) * (0.7 + b.Level / 20.0) + b.CoreRank * 0.5 + (b.Bloodline != "" ? 2 : 0) + b.Parts.Sum(p => p.Level) * 0.05 + b.Items.Sum(i => 0.3 + 0.3 * (int)Content.Items.Find(o => o.Id == i.Id)!.Rarity + 0.4 * i.Enchantments.Count);
        foreach (var k in b.Skills) f += (0.2 + 0.4 * (int)Content.Skills.Find(o => o.Id == k.Id)!.Rarity) * (0.8 + 0.1 * k.Level);
        foreach (var v in new[] { b.Strength, b.Endurance, b.Agility, b.Magic, b.Mind, b.Spirit }) f += Math.Max(0, (v ?? 1) - 1.2);
        return f + (b.Isekai ? 6 : 0);
    }

    /// <summary>What stands in the way of this being, or null. Does not look at the place.</summary>
    public string? BeingProblem(Blueprint b)
    {
        if (Content.Species.Find(o => o.Id == b.Species) is not { } s) return "Nobody has ever imagined such a creature";
        var copy = b.Clone();
        copy.Unbound &= Almighty;
        if (copy.Clean(Content) is { Count: > 0 } notes) return notes[0];
        foreach (var id in b.Skills.Select(k => k.Id).Append(b.Isekai ? b.Gift : ""))
            if (id != "" && SkillProblem(s, Content.Skills.Find(k => k.Id == id)!) is { } no) return no;
        if (b.Home == "town" && Town == null) return "There is no town in this world";
        return null;
    }

    /// <summary>Brings a being into the world exactly as described. Whatever the description leaves open is decided by chance.</summary>
    public GodAnswer CreateBeing(Blueprint blueprint, int x, int y)
    {
        if (BeingProblem(blueprint) is { } wrong) return No(wrong);
        var b = blueprint.Clone();
        b.Unbound &= Almighty;
        b.Clean(Content);
        var s = Content.Species.Find(o => o.Id == b.Species)!;
        bool person = s.Lineage == "people";
        if (MakeRoom(ref x, ref y) is { } why) return No(why);
        if (!person && !Almighty && TownRow(y) && !StampedeNow) return No(TownWard);
        if (Almighty && TownRow(y) && s.Colony != null) b.Home = "wild"; // no nest under the houses, but she may walk between them
        // A queen founds a nest, workers and soldiers look for one.
        (int Middle, int Entrance)? site = null;
        Colony? nest = null;
        bool founds = s.Colony != null && b.Home != "wild";
        if (founds)
        {
            if (TownRow(y)) return No("No nest under the houses of the town. Choose a place in the dungeon");
            bool crowded = false;
            site = Almighty ? NestAt(x, y) : NestSiteNear(x, y, out crowded);
            if (site == null) return No(crowded ? "Another colony lives too close. Two queens would only go to war" : "A nest needs a block of solid rock beside a cave. There is none near here");
        }
        else if (s.Caste != "" && b.Home != "wild")
        {
            nest = Colonies.Where(o => !o.Ended && Creatures.Exists(m => m.Colony == o && m.Species.Lineage == s.Lineage) && FloorOf(o.NestY) == FloorOf(y)).MinBy(o => Dist(o.NestX, o.NestY, x, y));
            if (nest == null && b.Home == "colony" && !Almighty) return No($"No colony of its kind lives {Where(y)}");
        }
        if (Unpaid(founds ? GodPower.Colony : GodPower.Create, founds ? 1 + 0.1 * Ambition(s, b) : Ambition(s, b), out var poor)) return poor;

        Decide(b, s);
        var c = Create(s, x, y);
        string invented = c.Name;
        if (b.Concept != "") TakeConcept(c, Content.Concepts.Find(k => k.Id == b.Concept)!);
        _free = Almighty;
        FillIn(c, b, Content, TickCount, Def.TicksPerDay, (skill, source, level) => Give(c, skill, source, level));
        // Room to live, even for the very old.
        c.LifespanTicks = Math.Max(c.LifespanTicks, (long)((TickCount - c.BirthTick) * 1.08));
        if (b.Name != "")
        {
            if (invented != $"{s.Name} {c.Id}") _usedNames.Remove(invented);
            c.Name = b.Name;
            for (int i = 2; !_usedNames.Add(c.Name); i++) c.Name = $"{b.Name} {Roman(i)}";
            c.Notable = true;
        }
        if (b.Look > 0) Looks[c.Id] = b.Look;
        c.Log(TickCount, "Shaped by the hand of a god");
        if (person && b.Home != "wild" && Town != null) JoinGuild(c, b); else { c.Person = null; if (person) Hermits.Add(c); }
        if (b.Items.Count > 0) foreach (var i in c.Items) i.Log(TickCount, $"Appeared together with {c.FullName}");
        if (b.Bloodline != "") GrantBlood(c, Content.Bloodlines.Find(o => o.Id == b.Bloodline)!, b.BloodStrength, b.BloodStage);
        if (b.Isekai) Reincarnate(c, b.Gift != "" ? Content.Skills.Find(k => k.Id == b.Gift) : null, b.Story);
        foreach (var k in b.Skills) if (Content.Skills.Find(o => o.Id == k.Id) is { Rarity: >= Rarity.Epic } great) Announce(c, great, "was shaped by a god with");
        if (nest != null) { c.Colony = nest; }
        c.SkillsChanged();
        (c.Hp, c.Mp, c.Energy) = (c.MaxHp, c.MaxMp, c.MaxEnergy);
        _newborn.Add(c);
        if (nest != null) CountColony(nest);
        if (c.Level >= 8 || b.Title != "" || b.Isekai) MakeNotable(c, "was shaped by a god");
        LastCreated = c;
        _free = false;
        Show("summon", x, y);
        if (founds)
        {
            if (!c.Notable) { c.Notable = true; c.Name = InventName(s); }
            var colony = Found(c, site!.Value);
            (c.X, c.Y, c.PrevX, c.PrevY) = (colony.NestX, colony.NestY, colony.NestX, colony.NestY);
            for (int i = 0; i < s.Colony!.StartWorkers + s.Colony.StartSoldiers; i++) Hatch(c, i < s.Colony.StartWorkers ? s.Colony.Worker : s.Colony.Soldier, grown: true);
            CountColony(colony);
            if (!_quiet) GodRecord(Importance.Major, $"A god breathes on the stone of {FloorText(FloorOf(y))}, and it begins to crawl. Queen {c.Name} has founded a colony", c);
            return Done($"Queen {c.Name} and {colony.Members - 1} of her children move into their nest", c);
        }
        if (Almighty) StormTown(c);
        // The hundredth lich of a day is no news.
        if (!_quiet) GodRecord(c.Rung >= 4 || b.Isekai || b.Name != "" ? News($"god {s.Id} {TickCount / Def.TicksPerDay}", 2) : Importance.Normal, b.Isekai
            ? $"A light falls {Where(y)}, and in it stands {A(Describe(c))} with the eyes of somebody who has died before: {c.FullName}"
            : $"Out of nothing, by the will of a god, {A(Describe(c))} appears {Where(y)}: {c.FullName}", c);
        return Done($"{c.FullName} opens {(c.Person != null ? "their" : "its")} eyes, level {c.Level}", c);
    }

    /// <summary>Chance fills the gaps of a description.</summary>
    private void Decide(Blueprint b, SpeciesDef s)
    {
        var genes = Genes.Random(Rng);
        var mind = Personality.Random(Rng);
        b.Female = s.Caste != "" ? true : b.Female ?? Rng.Chance(0.5);
        b.AgeDays ??= s.MaturityDays * (s.Lineage == "people" ? Rng.Range(1.05, 1.6) : 1.001) + 0.01;
        (b.Shade, b.Hue) = (b.Shade ?? genes.Shade, b.Hue ?? genes.Hue);
        (b.Size, b.Growth) = (b.Size ?? genes.Size, b.Growth ?? genes.Growth);
        (b.Strength, b.Endurance, b.Agility) = (b.Strength ?? genes.Strength, b.Endurance ?? genes.Endurance, b.Agility ?? genes.Agility);
        (b.Bravery, b.Curiosity, b.Sociability) = (b.Bravery ?? mind.Bravery, b.Curiosity ?? mind.Curiosity, b.Sociability ?? mind.Sociability);
        if (s.Lineage != "people") return;
        if (b.Class == "")
        {
            double total = 0;
            foreach (var k in Content.Classes)
            {
                if (k.Weight <= 0 || b.Items.Exists(i => !Suits(k, Content.Items.Find(o => o.Id == i.Id)!))) continue;
                total += k.Weight;
                if (Rng.Chance(k.Weight / total)) b.Class = k.Id;
            }
            if (Content.Classes.Find(k => k.Id == b.Class) is { } chosen) b.Level = Math.Min(b.Level, chosen.LevelCap);
        }
        b.Gold ??= Rng.Between(20, 60);
        if (b.Motive == "") b.Motive = Rng.Pick(Motives);
    }

    /// <summary>Everything that needs neither chance nor a world. Used for the real being and for the picture of a planned one.</summary>
    private static void FillIn(Creature c, Blueprint b, Content content, long now, int ticksPerDay, Action<SkillDef, SkillSource, int> give)
    {
        var s = c.Species;
        var a = s.Attributes;
        c.Title = b.Title;
        c.Female = b.Female ?? false;
        // Genes carry what children inherit. More than nature allows is written into the being itself.
        double Gene(double? f) => Math.Clamp(f ?? 1, 0.6, Blueprint.MostGene);
        c.Genes = new Genes { Size = b.Size ?? 1, Growth = b.Growth ?? 1, Strength = Gene(b.Strength), Endurance = Gene(b.Endurance), Agility = Gene(b.Agility), Shade = b.Shade ?? 0.45, Hue = b.Hue ?? 0.4 };
        c.Personality = new Personality { Bravery = b.Bravery ?? 0.5, Curiosity = b.Curiosity ?? 0.5, Sociability = b.Sociability ?? 0.5 };
        if (new[] { b.Strength, b.Endurance, b.Agility }.Any(f => f > Blueprint.MostGene) || new[] { b.Magic, b.Mind, b.Spirit }.Any(f => f > 1))
            c.Roots = [a.Strength * (b.Strength ?? 1) / c.Genes.Strength, a.Endurance * (b.Endurance ?? 1) / c.Genes.Endurance, a.Agility * (b.Agility ?? 1) / c.Genes.Agility, a.Magic * (b.Magic ?? 1), a.Mind * (b.Mind ?? 1), a.Spirit * (b.Spirit ?? 1)];
        c.BirthTick = now - (long)((b.AgeDays ?? s.MaturityDays) * ticksPerDay) - 1;
        double grown = (now - c.BirthTick) / (s.MaturityDays * ticksPerDay);
        c.Adult = grown >= 1;
        c.Maturity = c.Adult ? 1 : 0.4 + 0.6 * Math.Max(0, grown);
        if (s.Undead) c.InLife = content.Species.Find(o => o.Id == (b.InLife != "" ? b.InLife : s.Origin));
        c.PastLevels = 12 * s.Tier;
        foreach (var def in s.SkillDefs) give(def, SkillSource.Species, 1);

        if (s.Lineage == "people")
        {
            var k = content.Classes.Find(o => o.Id == b.Class);
            var p = c.Person = new PersonInfo { Class = k, Rank = b.Rank, Fame = b.Rank == 0 ? 0 : 12 * Math.Pow(2.1, b.Rank - 1), Gold = b.Gold ?? 0, Motive = b.Motive };
            if (k != null)
            {
                // Nobody becomes a master without having been a beginner.
                for (var old = k; old.From.Count > 0 && p.Mastered.Count < 6 && content.Classes.Find(o => o.Id == old.From[0]) is { } before && before.Tier < old.Tier; old = before) p.Mastered.Insert(0, before);
                c.LevelCap = k.LevelCap;
                c.Legacy += 0.35 * (k.Tier - 1);
                c.PastLevels = p.Mastered.Sum(m => m.LevelCap - 1);
                foreach (var path in p.Mastered.Append(k))
                    foreach (var id in path.Skills) if (content.Skills.Find(o => o.Id == id) is { } def) give(def, SkillSource.Taught, 1 + k.Tier);
                if (b.Items.Count == 0 && s.UsesItems)
                    foreach (var id in (p.Mastered.Count > 0 ? p.Mastered[0] : k).StartItems)
                        if (content.Items.Find(i => i.Id == id) is { } def && c.Equipped(def.Slot) == null && Suits(k, def)) c.Items.Add(new Item { Def = def });
            }
        }
        if (b.Unbound) c.LevelCap = Math.Max(c.LevelCap, b.Level);
        c.Level = Math.Clamp(b.Level, 1, c.LevelCap);
        foreach (var x in b.Skills) if (content.Skills.Find(o => o.Id == x.Id) is { } def) give(def, SkillSource.Gift, x.Level);
        foreach (var x in b.Parts) if ((s.Parts.Find(o => o.Id == x.Id) ?? (b.Unbound ? content.Parts.Find(o => o.Id == x.Id) : null)) is { } def) c.Parts.Add(new BodyPart { Def = def, Level = x.Level, Mutations = [.. x.Mutations] });
        foreach (var x in b.Items)
        {
            if (content.Items.Find(o => o.Id == x.Id) is not { } def) continue;
            var item = new Item { Def = def, Quality = Math.Round(x.Quality, 2) };
            foreach (var id in x.Enchantments) if (content.Enchantments.Find(o => o.Id == id) is { } e) item.Enchantments.Add(e);
            c.Items.Add(item);
        }
        if (b.CoreRank > 0) c.CoreSize = Math.Pow(4, b.CoreRank - 1) * 1.001;
        if (b.Mana != "" && content.ManaKinds.Find(m => m.Id == b.Mana) is { } kind)
        {
            (c.Attunement, c.AttunementStrength) = (kind, b.ManaStrength);
            c.Dwell = new double[content.ManaKinds.Count];
            c.Dwell[kind.Index] = 14; // its element does not change after a few days elsewhere
        }
        c.SkillsChanged();
        (c.Hp, c.Mp, c.Energy) = (c.MaxHp, c.MaxMp, c.MaxEnergy);
    }

    /// <summary>A being that exists only on paper: for pictures and for showing its real attributes. The world does not notice.</summary>
    public static Creature Sketch(Content content, Blueprint b)
    {
        var s = content.Species.Find(o => o.Id == b.Species) ?? content.Species[0];
        var c = new Creature { Id = b.Look, Species = s, Name = b.Name, LevelCap = s.LevelCap, Legacy = 0.35 * s.Tier };
        void Learn(SkillDef def, SkillSource source, int level)
        {
            if (c.Find(def.Id) is { } known) known.Level = Math.Max(known.Level, level); else c.Skills.Add(new Skill { Def = def, Source = source, Level = level });
        }
        FillIn(c, b, content, 0, 600, Learn);
        if (b.Isekai)
        {
            WidenMind(c);
            if (content.Skills.Find(k => k.Id == SoulSkill) is { } soul) Learn(soul, SkillSource.Species, 1);
            if (content.Skills.Find(k => k.Id == b.Gift) is { } gift) Learn(gift, SkillSource.Gift, 3);
            c.SkillsChanged();
        }
        return c;
    }

    private void JoinGuild(Creature c, Blueprint b)
    {
        c.HomeFloor = 0;
        c.Log(TickCount, $"Came to {Town!.Name} for {c.Person!.Motive}");
        foreach (var i in c.Items) if (b.Items.Count == 0) i.Log(TickCount, $"Brought to {Town.Name} by {c.FullName}");
        Town.Arrived++;
    }

    /// <summary>People who live in the dungeon and not in the town. They eat what they kill.</summary>
    public List<Creature> Hermits { get; } = [];
    private void HermitStep()
    {
        for (int i = Hermits.Count - 1; i >= 0; i--)
        {
            var c = Hermits[i];
            if (!c.Alive || c.Person != null) { Hermits.RemoveAt(i); continue; }
            if (c.Energy > c.MaxEnergy * 0.85 || Corpses.Find(k => k.Energy > 0 && k.Body.Species.Lineage != "people" && !k.Body.Species.Undead && Dist(k.X, k.Y, c.X, c.Y) <= 2) is not { } meal) continue;
            double bite = Math.Min(meal.Energy, 8);
            meal.Energy -= bite;
            Eat(c, bite * 0.8);
        }
    }

    // ---- Looks ----

    /// <summary>Chosen hair, clothes and patterns by creature id. Everyone else looks as the id decides.</summary>
    public Dictionary<int, int> Looks { get; } = [];
    public int LookOf(Creature c) => Looks.Count > 0 && Looks.TryGetValue(c.Id, out int look) ? look : c.Id;

    // ---- Souls from another world ----

    public const string SoulSkill = "otherworlder";
    private readonly HashSet<int> _reborn = [];
    /// <summary>True for a soul that has lived before in another world.</summary>
    public bool IsReborn(Creature c) => _reborn.Contains(c.Id);
    public int SoulsArrived { get; private set; }
    /// <summary>How many souls find their way here by themselves, on average per year. A setting of the world.</summary>
    public double SoulsPerYear { get; set; } = 0.3;

    private static readonly string[] SoulStories =
    [
        "Remembers a grey office, a late train and very bright headlights",
        "Remembers a hospital window, and the wish to see one more spring",
        "Remembers pulling a child out of a river, and then only cold water",
        "Remembers falling asleep over a game at four in the morning",
        "Remembers a kitchen, a gas stove and a loud noise",
        "Remembers being old, and having grandchildren who laughed a lot",
        "Remembers a mountain path that was not as firm as it looked",
        "Remembers writing the last page of a book that nobody will ever read",
        "Remembers a lecture about ant colonies. It could be useful now",
        "Remembers a cat on a road, and does not regret it",
    ];

    /// <summary>A body with this mind can think in words and use tools.</summary>
    private static void WidenMind(Creature c)
    {
        var a = c.Species.Attributes;
        if (c.Roots.Length < 6) c.Roots = [a.Strength, a.Endurance, a.Agility, a.Magic, a.Mind, a.Spirit];
        c.Roots[4] = Math.Max(Math.Max(c.Roots[4], a.Mind) * 1.25, 18);
    }

    private void Reincarnate(Creature c, SkillDef? gift, string story)
    {
        _reborn.Add(c.Id);
        SoulsArrived++;
        WidenMind(c);
        // It learns twice as fast as others, because it knows how to learn.
        foreach (var def in Content.Learnable) c.Affinity[def.Id] = Math.Max(0.5, c.Affinity.GetValueOrDefault(def.Id));
        c.Personality.Curiosity = Math.Max(c.Personality.Curiosity, 0.6);
        // Marked as natural, so that it is neither inherited nor absorbed: it belongs to this one soul.
        if (Content.Skills.Find(k => k.Id == SoulSkill) is { } soul) Give(c, soul, SkillSource.Species);
        c.Log(TickCount, story != "" ? story : Rng.Pick(SoulStories));
        c.Log(TickCount, $"Opened its eyes in the body of {A(c.Species.Name.ToLowerInvariant())}. There was a voice, and it offered a gift");
        if (gift != null && Give(c, gift, SkillSource.Gift, 3)) Announce(c, gift, "brought {0} along from between the worlds");
        Renew(c);
    }

    /// <summary>Puts a soul from another world into somebody who already lives here.</summary>
    public GodAnswer GiveSoul(Creature c, string? giftId = null, string story = "")
    {
        if (Gone(c) is { } why) return No(why);
        if (IsReborn(c)) return No($"{c.FullName} already remembers another life. Two would be one too many");
        if (c.Species.Undead) return No("There is no soul left in it, and no room for a new one");
        SkillDef? gift = null;
        if (!string.IsNullOrEmpty(giftId))
        {
            gift = Content.Skills.Find(k => k.Id == giftId);
            if (gift == null) return No("Nobody has ever heard of such a skill");
            if (SkillProblem(c.Species, gift) is { } no) return No(no);
        }
        if (Unpaid(GodPower.Reincarnate, 1 + (gift != null ? 0.2 * (int)gift.Rarity : 0), out var poor)) return poor;
        Reincarnate(c, gift, story);
        Show("bless", c.X, c.Y);
        MakeNotable(c, "suddenly remembers another life");
        GodRecord(Importance.Major, $"{c.FullName} stands still for a long time, looks at its own body, and says a word in a language that does not exist here", c);
        return Done($"{c.FullName} remembers", c);
    }

    /// <summary>Now and then a soul finds its own way, into somebody who was born or arrived today.</summary>
    private void WanderingSoul(Rng dice)
    {
        if (!dice.Chance(SoulsPerYear * Law.Souls / Def.DaysPerYear)) return;
        long today = TickCount - Def.TicksPerDay;
        var arrived = Creatures.Where(c => c.Alive && c.Person is { Job: "" } && c.LifeLog.Count > 0 && c.LifeLog[0].Tick > today && !IsReborn(c)).ToList();
        var born = Creatures.Where(c => c.Alive && c.BirthTick > today && !c.Species.Undead && !IsReborn(c)).ToList();
        // Mostly the weak and small, as the stories demand. Rats must not win only because there are so many of them.
        var kinds = born.GroupBy(c => c.Species.Lineage).OrderBy(g => g.Key, StringComparer.Ordinal).Select(g => g.ToList()).ToList();
        if (arrived.Count > 0) kinds.Add(arrived);
        if (kinds.Count == 0) return;
        var c = dice.Pick(dice.Pick(kinds));
        double roll = dice.NextDouble();
        var rarity = roll < 0.04 ? Rarity.Unique : roll < 0.25 ? Rarity.Legendary : roll < 0.65 ? Rarity.Epic : Rarity.Rare;
        var gifts = Content.Gifts.Where(g => g.Rarity >= Rarity.Rare && g.Rarity <= rarity && !c.Knows(g.Id) && SkillProblem(c.Species, g) == null).ToList();
        int best = gifts.Count == 0 ? 0 : gifts.Max(g => (int)g.Rarity);
        gifts.RemoveAll(g => (int)g.Rarity < best);
        Reincarnate(c, gifts.Count > 0 ? dice.Pick(gifts) : null, dice.Pick(SoulStories));
        MakeNotable(c, "was born with memories of another life");
        Record(Importance.Major, c.Person != null
            ? $"A stranger named {c.FullName} asks the people of {Town!.Name} which year it is, and in which world"
            : $"Somewhere {Where(c.Y)}, {A(c.Kind.ToLowerInvariant())} opens its eyes and thinks: not again. A soul from another world has arrived as {c.FullName}", c);
    }

    // ---- A quick start for the creator ----

    /// <summary>A complete and valid being. The dice belong to the caller, so that playing with ideas does not change the world.</summary>
    public Blueprint RandomBlueprint(Rng dice, string? speciesId = null)
    {
        var s = Content.Species.Find(o => o.Id == speciesId);
        if (s == null)
        {
            // A lineage first, then one of its forms. Simple forms are more likely.
            var lineage = dice.Pick(Content.Lineages.Where(l => l.Members.Exists(m => m.Pattern == null)).ToList()).Members.Where(m => m.Pattern == null && m.Colony == null).ToList();
            double total = 0;
            foreach (var m in lineage) { double weight = 1.0 / (1 + m.Tier * m.Tier); total += weight; if (dice.Chance(weight / total)) s = m; }
            s ??= Content.Species.First(m => m.Pattern == null);
        }
        var genes = Genes.Random(dice);
        var mind = Personality.Random(dice);
        double Talent() => Math.Round(Math.Clamp(1 + dice.Bell() * 0.3 + (dice.Chance(0.2) ? dice.Range(0.2, 1) : 0), Blueprint.Least, Blueprint.Most), 2);
        var b = new Blueprint
        {
            Species = s.Id, Female = s.Caste != "" || dice.Chance(0.5), AgeDays = Math.Round(s.MaturityDays + (s.LifespanDays - s.MaturityDays) * dice.Range(0.01, 0.4), 1),
            Shade = Math.Round(genes.Shade, 2), Hue = Math.Round(genes.Hue, 2), Look = dice.Between(1, 999_999),
            Size = Math.Round(genes.Size, 2), Growth = Math.Round(genes.Growth, 2), Strength = Talent(), Endurance = Talent(), Agility = Talent(), Magic = Math.Max(1, Talent()), Mind = Math.Max(1, Talent()), Spirit = Math.Max(1, Talent()),
            Bravery = Math.Round(mind.Bravery, 2), Curiosity = Math.Round(mind.Curiosity, 2), Sociability = Math.Round(mind.Sociability, 2),
        };
        ClassDef? k = null;
        if (s.Lineage == "people" && Content.Classes.Count > 0)
        {
            int tier = dice.Chance(0.6) ? 1 : dice.Between(2, Math.Max(2, Math.Min(4, Content.Classes.Max(o => o.Tier))));
            var classes = Content.Classes.Where(o => o.Tier == tier).ToList();
            k = dice.Pick(classes.Count > 0 ? classes : Content.Classes);
            (b.Class, b.Rank, b.Gold, b.Motive) = (k.Id, Math.Clamp(k.Tier - 1 + dice.Next(2), 0, 6), dice.Between(20, 100) * k.Tier, dice.Pick(Motives));
        }
        b.Level = dice.Between(1, Math.Max(1, (k?.LevelCap ?? s.LevelCap) * 2 / 3));
        if (dice.Chance(0.35) && Content.ManaKinds.Count > 0) (b.Mana, b.ManaStrength) = (dice.Pick(Content.ManaKinds).Id, Math.Round(dice.Range(0.3, 1), 2));
        var skills = Content.Skills.Where(o => o.Id != SoulSkill && o.Rarity <= (dice.Chance(0.3) ? Rarity.Legendary : Rarity.Rare) && !s.SkillDefs.Contains(o) && SkillProblem(s, o) == null).ToList();
        for (int i = dice.Between(1, 3); i > 0 && skills.Count > 0; i--) { var o = dice.Pick(skills); skills.Remove(o); b.Skills.Add(new BlueprintSkill { Id = o.Id, Level = dice.Between(1, 5) }); }
        foreach (var p in s.Parts)
        {
            if (!dice.Chance(0.5)) continue;
            int level = dice.Between(1, p.MaxLevel);
            b.Parts.Add(new BlueprintPart { Id = p.Id, Level = level, Mutations = p.Mutations.Where(m => m.At <= level).GroupBy(m => m.At).Select(g => dice.Pick(g.ToList()).Id).ToList() });
        }
        if (s.UsesItems)
            foreach (var slot in Enum.GetValues<ItemSlot>())
            {
                var things = Content.Items.Where(i => i.Slot == slot && i.Rarity <= Rarity.Epic && (k == null || Suits(k, i)) && (slot != ItemSlot.Weapon || i.Kind != "")).ToList();
                if (things.Count == 0 || !dice.Chance(slot == ItemSlot.Trinket ? 0.3 : 0.8)) continue;
                var item = new BlueprintItem { Id = dice.Pick(things).Id, Quality = Math.Round(dice.Range(0.8, 1.4), 2) };
                var runes = Content.Enchantments.Where(e => e.Slots.Count == 0 || e.Slots.Contains(slot)).ToList();
                if (runes.Count > 0 && dice.Chance(0.25)) item.Enchantments.Add(dice.Pick(runes).Id);
                b.Items.Add(item);
            }
        if (dice.Chance(0.2) && Content.Bloodlines.Where(o => Content.Matches(s, o.OnlyFor) && o.Stages.Count > 0).ToList() is { Count: > 0 } lines) b.Bloodline = dice.Pick(lines).Id;
        if (!s.Undead && s.Lineage != "people" && s.Tier > 0) b.CoreRank = dice.Between(0, Math.Min(4, 1 + s.Tier));
        b.Clean(Content);
        return b;
    }

    /// <summary>The closest place for a nest. Same demands as FindNestSite.</summary>
    private (int Middle, int Entrance)? NestSiteNear(int x, int y, out bool crowded)
    {
        crowded = false;
        int floor = FloorOf(y);
        (int, int)? best = null;
        double near = double.MaxValue;
        for (int ey = y - 14; ey <= y + 14; ey++)
            for (int ex = x - 14; ex <= x + 14; ex++)
            {
                double far = (ex - x) * (ex - x) + (ey - y) * (ey - y);
                if (far >= near || !Open(ex, ey) || FloorOf(ey) != floor || Burrow[ey * W + ex] || Nest[ey * W + ex]) continue;
                for (int d = 0; d < 4; d++)
                {
                    int mx = ex + Dirs[d].X * 5, my = ey + Dirs[d].Y * 5;
                    if (mx < 3 || mx > W - 4 || my < 0 || FloorOf(my) != floor || my % FloorHeight < 3 || my % FloorHeight > FloorHeight - 4) continue;
                    bool solid = true;
                    for (int ay = -2; ay <= 2 && solid; ay++)
                        for (int ax = -2; ax <= 2 && solid; ax++) solid = Diggable((my + ay) * W + mx + ax);
                    if (!solid) continue;
                    if (Colonies.Exists(c => !c.Ended && Dist(c.NestX, c.NestY, mx, my) < 26)) { crowded = true; continue; }
                    (best, near) = ((my * W + mx, ey * W + ex), far);
                    break;
                }
            }
        return best;
    }

    /// <summary>Without an item id the chest holds a surprise that fits the depth.</summary>
    public GodAnswer CreateChest(int x, int y, string? itemId = null, string? enchantmentId = null)
    {
        if (FreePlace(ref x, ref y) is { } why) return No(why);
        if (Content.Items.Count == 0) return No("There is nothing in this world to put into a chest");
        ItemDef? def = null;
        if (!string.IsNullOrEmpty(itemId) && (def = Content.Items.Find(i => i.Id == itemId)) == null) return No("No smith has ever made such a thing");
        EnchantmentDef? rune = null;
        if (!string.IsNullOrEmpty(enchantmentId) && (rune = Content.Enchantments.Find(e => e.Id == enchantmentId)) == null) return No("Nobody knows this enchantment");
        bool Fits(ItemDef i) => rune == null || rune.Slots.Count == 0 || rune.Slots.Contains(i.Slot);
        if (def != null && !Fits(def)) return No($"The enchantment {rune!.Name} does not hold on {A(def.Name.ToLowerInvariant())}");
        if (def == null && !Content.Items.Exists(Fits)) return No("Nothing in this world can hold this enchantment");
        if (Unpaid(GodPower.Chest, 1 + (def == null ? 0 : (int)def.Rarity * 0.6) + (rune != null ? 0.8 : 0), out var poor)) return poor;
        if (def == null)
        {
            double luck = Rng.NextDouble() * Math.Pow(0.75, FloorNumber(FloorOf(y)));
            var rarity = luck < 0.02 ? Rarity.Legendary : luck < 0.09 ? Rarity.Epic : luck < 0.3 ? Rarity.Rare : Rarity.Uncommon;
            var options = Content.Items.Where(i => i.InChests && i.Rarity == rarity && Fits(i)).ToList();
            def = Rng.Pick(options.Count > 0 ? options : Content.Items.Where(Fits).ToList());
        }
        var item = MakeItem(def, $"Left by a god on {FloorText(FloorOf(y))}");
        if (rune != null) { item.Enchantments.Add(rune); item.Log(TickCount, $"Blessed by a god: {rune.Name}"); }
        var chest = new Chest { X = x, Y = y };
        chest.Items.Add(item);
        Chests.Add(chest);
        Show("summon", x, y);
        GodRecord(def.Rarity >= Rarity.Epic ? Importance.Normal : Importance.Minor, $"A chest that nobody has built stands {Where(y)}");
        return Done($"A chest with {A(item.FullName)} waits for a finder", y: y);
    }

    public GodAnswer CreateTrap(string trapId, int x, int y)
    {
        if (Content.Traps.Find(t => t.Id == trapId) is not { } def) return No("Nobody has thought of such a trap yet");
        if (FreePlace(ref x, ref y) is { } why) return No(why);
        if (Unpaid(GodPower.Trap, 1, out var poor)) return poor;
        Traps[y * W + x] = new Trap { X = x, Y = y, Def = def };
        GodRecord(Importance.Minor, $"Something that was not there yesterday waits {Where(y)}: {A(def.Name.ToLowerInvariant())}");
        return Done($"{def.Name}: ready, and patient", y: y);
    }

    // ==== Bless ====

    /// <summary>Health, food and mana, and an end to poison, plague and curses.</summary>
    public GodAnswer Heal(Creature c)
    {
        if (Gone(c) is { } why) return No(why);
        bool ill = Calamities.Exists(k => k.Kind == GodPower.Plague && k.Members.Contains(c)), cursed = Marks.Exists(m => m.Who == c && m.Amount < 0);
        if (c.Hp >= c.MaxHp && c.Energy >= c.MaxEnergy * 0.99 && c.Poison <= 0 && !ill && !cursed && c.StunnedUntil <= TickCount) return No($"{c.FullName} lacks nothing");
        if (Unpaid(GodPower.Heal, 1, out var poor)) return poor;
        foreach (var k in Calamities) if (k.Kind == GodPower.Plague) k.Members.Remove(c);
        foreach (var m in Marks) if (m.Who == c && m.Amount < 0) m.Until = TickCount;
        LiftMarks();
        (c.Hp, c.Mp, c.Energy, c.Poison, c.StunnedUntil, c.CoreStrain) = (c.MaxHp, c.MaxMp, c.MaxEnergy, 0, 0, 0);
        Show("heal", c.X, c.Y);
        c.Log(TickCount, "Healed by a warm light from nowhere");
        return Done($"{c.FullName} is whole again{(ill ? ", and the plague has left" : cursed ? ", and the curse is broken" : "")}", c);
    }

    private static string AtCap(Creature c) => $"{c.FullName} has reached the limit of this {(c.Person != null ? "class. Only a new class" : "form. Only evolution")} leads further";

    public GodAnswer GiveExperience(Creature c, double amount)
    {
        if (Gone(c) is { } why) return No(why);
        if (c.Level >= c.LevelCap) return No(AtCap(c));
        if (!(amount > 0)) return No("Nothing learned, nothing gained");
        if (Unpaid(GodPower.Experience, Math.Max(1, amount / 100), out var poor)) return poor;
        int before = c.Level;
        GainXp(c, amount);
        Show("bless", c.X, c.Y);
        return Done(c.Level > before ? $"{c.FullName} understands, and rises to level {c.Level}" : $"{c.FullName} dreams of a hundred battles", c);
    }

    public GodAnswer GiveLevels(Creature c, int levels = 1)
    {
        if (Gone(c) is { } why) return No(why);
        if (c.Level >= c.LevelCap) return No(AtCap(c));
        int goal = Math.Min(c.LevelCap, c.Level + Math.Max(1, levels));
        if (Unpaid(GodPower.Level, goal - c.Level, out var poor)) return poor;
        while (c.Level < goal) GainXp(c, Math.Max(0.001, c.XpToNext - c.Xp) / Math.Max(0.05, 1 + c.Mod(Stat.Xp)) + 1e-6);
        Show("levelup", c.X, c.Y);
        c.Log(TickCount, "Felt the strength of a god for one breath");
        return Done($"{c.FullName} is now level {c.Level}{(c.Level == c.LevelCap ? ", the limit for now" : "")}", c);
    }

    public GodAnswer GiveSkill(Creature c, string skillId, int level = 1)
    {
        if (Gone(c) is { } why) return No(why);
        if (Content.Skills.Find(s => s.Id == skillId) is not { } def) return No("Nobody has ever heard of such a skill");
        level = Math.Clamp(level, 1, 10);
        if (c.Find(def.Id) is { } known)
        {
            if (known.Level >= level) return No($"{c.FullName} already knows {def.Name} at level {known.Level}");
        }
        else
        {
            if (SkillProblem(c.Species, def) is { } no) return No(no);
            if (!Almighty && KnowsOrOutgrew(c, def)) return No($"{c.FullName} has already outgrown {def.Name}");
        }
        if (Unpaid(GodPower.Skill, 0.5 + 0.6 * (int)def.Rarity + 0.1 * level, out var poor)) return poor;
        _free = Almighty;
        Give(c, def, SkillSource.Gift, level);
        _free = false;
        Announce(c, def, "received {0} from a god");
        Show("bless", c.X, c.Y);
        return Done($"{c.FullName} now knows {def.Name}, level {level}", c);
    }

    public GodAnswer GiveBiomass(Creature c, double amount = 10)
    {
        if (Gone(c) is { } why) return No(why);
        if (c.Species.Parts.Count == 0) return No($"The body of {c.FullName} cannot be reshaped");
        if (c.Species.Parts.TrueForAll(p => (c.Part(p.Id)?.Level ?? 0) >= p.MaxLevel)) return No($"Every part of {c.FullName} is already perfect");
        if (!(amount > 0)) return No("Nothing comes from nothing");
        if (Unpaid(GodPower.Biomass, amount / 10, out var poor)) return poor;
        c.Biomass += amount;
        Show("bless", c.X, c.Y);
        c.Log(TickCount, "Woke up with a body that wants to grow");
        return Done($"{c.FullName} has {c.Biomass:0} biomass and will shape its body from it", c);
    }

    /// <summary>Starts an evolution at once, whatever is still missing. Without a target chance decides, forms it has earned first.</summary>
    public GodAnswer Evolve(Creature c, string? targetId = null)
    {
        if (Gone(c) is { } why) return No(why);
        if (c.EvolvingTo != null) return No($"{c.FullName} is already changing");
        if (!c.Adult) return No($"{c.FullName} must grow up first");
        if (c.Pregnant) return No($"{c.FullName} expects young. Not now");
        if (c.Duel != null) return No($"{c.FullName} is fighting a duel. It would be murder");
        var ways = c.Species.Evolutions.Where(e => e.Target != null && OriginFits(c, e)).ToList();
        if (ways.Count == 0) return No(c.Species.Lineage == "people" ? "People do not change their form. They change their class" : $"There is no form beyond {A(c.Species.Name)}");
        EvolutionDef? way;
        if (!string.IsNullOrEmpty(targetId))
        {
            way = ways.Find(e => e.To == targetId);
            if (way == null) return No($"{A(c.Species.Name).Capital()} cannot become that. Possible: {string.Join(", ", ways.Select(e => e.Target!.Name).Distinct())}");
        }
        else way = null;
        if (Unpaid(GodPower.Evolve, 0.6 + 0.4 * (way?.Target ?? ways[0].Target!).Tier, out var poor)) return poor;
        if (way == null) { var ready = ways.Where(e => CanEvolve(c, e)).ToList(); way = Rng.Pick(ready.Count > 0 ? ready : ways); }
        SetGoal(c, Goal.Evolve);
        c.Path = null;
        c.EvolvingTo = way;
        c.EvolveDue = TickCount + (long)(way.Days * Def.TicksPerDay);
        c.Log(TickCount, "A voice said: become. Fell into a deep sleep");
        return Done($"{c.FullName} falls asleep and will wake up as {A(way.Target!.Name)}", c);
    }

    /// <summary>Wakes the next stage of its blood. Whoever has no special blood receives some.</summary>
    public GodAnswer AwakenBloodline(Creature c, string? bloodlineId = null)
    {
        if (Gone(c) is { } why) return No(why);
        var def = string.IsNullOrEmpty(bloodlineId) ? null : Content.Bloodlines.Find(b => b.Id == bloodlineId);
        if (def == null && !string.IsNullOrEmpty(bloodlineId)) return No("No song knows this bloodline");
        if (c.Blood == null || def != null && def.Name != c.Blood.Name)
        {
            def ??= Content.Bloodlines.Find(b => Content.Matches(c.Species, b.OnlyFor) && b.Stages.Count > 0);
            if (def != null && !Content.Matches(c.Species, def.OnlyFor)) return No($"The blood of {def.Name} does not flow in {A(c.Species.Name.ToLowerInvariant())}");
            var gift = c.Skills.Where(s => s.Def.Rarity is >= Rarity.Rare and < Rarity.Unique && s.Source != SkillSource.Species).MaxBy(s => s.Def.Rarity);
            if (def == null && gift == null) return No($"There is nothing in the blood of {c.FullName} that could awaken. Give it a rare skill first");
            if (Unpaid(GodPower.Bloodline, 1.5, out var poor)) return poor;
            if (def != null) GrantBlood(c, def, 1, 1);
            else
            {
                var line = new Bloodline
                {
                    Name = $"the Line of {c.Name}", Description = $"Descendants of {c.FullName}, whose blood was touched by a god.",
                    Stages = [new BloodStageDef { Skill = gift!.Def.Id, Deed = Deed.Hurt, Amount = 1.5, Def = gift.Def }],
                };
                Bloodlines.Add(line);
                line.Living++;
                (c.Blood, c.BloodStrength, c.BloodStage) = (line, 1, 1); // it already has the skill
            }
            Show("bless", c.X, c.Y);
            GodRecord(Importance.Major, $"A god lets a drop of light fall into the veins of {c.FullName}. The blood of {c.Blood!.Name} begins to flow", c);
            return Done($"{c.FullName} now carries the blood of {c.Blood.Name}", c);
        }
        if (c.BloodStage >= c.Blood.Stages.Count) return No($"The blood of {c.Blood.Name} is already fully awake in {c.FullName}");
        if (Unpaid(GodPower.Bloodline, 1, out var broke)) return broke;
        WakeBlood(c);
        Show("bless", c.X, c.Y);
        return Done($"The blood of {c.Blood!.Name} burns in {c.FullName}: stage {c.BloodStage} of {c.Blood.Stages.Count}", c);
    }

    private void GrantBlood(Creature c, BloodlineDef def, double strength, int stages)
    {
        c.Skills.RemoveAll(s => s.Source == SkillSource.Blood);
        var line = Bloodlines.Find(b => b.Name == def.Name);
        if (line == null) Bloodlines.Add(line = new Bloodline { Name = def.Name, Description = def.Description, Stages = def.Stages });
        line.Ended = false;
        line.Living++; // counted again tonight
        (c.Blood, c.BloodStrength, c.BloodStage, c.BloodMark) = (line, strength, 0, 0);
        for (int i = 0; i < stages && i < def.Stages.Count; i++) WakeBlood(c);
        Renew(c);
    }

    private void WakeBlood(Creature c)
    {
        var stage = c.Blood!.Stages[c.BloodStage];
        c.BloodStrength = Math.Max(c.BloodStrength, Math.Min(1, stage.MinBlood));
        c.BloodMark = c.Deeds[(int)stage.Deed] - stage.Amount / c.BloodStrength - 0.001;
        AwakenBlood(c);
    }

    public GodAnswer AttuneTo(Creature c, string manaId)
    {
        if (Gone(c) is { } why) return No(why);
        if (Content.ManaKinds.Find(m => m.Id == manaId) is not { } kind) return No("The world does not know this kind of mana");
        if (c.Attunement == kind && c.AttunementStrength >= 1) return No($"{c.FullName} is already {kind.Name.ToLowerInvariant()} through and through");
        if (Unpaid(GodPower.Attune, 1, out var poor)) return poor;
        if (c.Dwell.Length < Content.ManaKinds.Count) { var d = c.Dwell; Array.Resize(ref d, Content.ManaKinds.Count); c.Dwell = d; }
        // It should not be drawn back to its old element tomorrow.
        c.Dwell[kind.Index] = Math.Max(Def.AttuneDays, c.Dwell.Max());
        Attune(c, kind, c.Attunement == kind ? Math.Min(1, c.AttunementStrength + 0.4) : 0.6, $"A god poured {kind.Name.ToLowerInvariant()} mana into its soul");
        Show("bless", c.X, c.Y, kind);
        return Done($"{c.FullName} is attuned to {kind.Name.ToLowerInvariant()} mana, {c.AttunementStrength:P0}", c);
    }

    public GodAnswer GiveItem(Creature c, string itemId)
    {
        if (Gone(c) is { } why) return No(why);
        if (Content.Items.Find(i => i.Id == itemId) is not { } def) return No("No smith has ever made such a thing");
        if (!c.Species.UsesItems && !Almighty) return No($"{c.FullName} has no hands for {A(def.Name.ToLowerInvariant())}");
        if (!Suits(c, def) && !Almighty) return No($"{A(c.Person!.Class!.Name).Capital()} has never learned to use {A(def.Name.ToLowerInvariant())}");
        if (Unpaid(GodPower.GiveItem, 0.5 + 0.7 * (int)def.Rarity, out var poor)) return poor;
        var item = MakeItem(def, "Fell from the sky, still warm");
        item.Quality = Math.Max(1, item.Quality);
        Equip(c, item, "Received from a god");
        Show("bless", c.X, c.Y);
        return Done($"{c.FullName} holds {A(item.FullName)} and does not know whom to thank", c);
    }

    /// <summary>Enchants the first thing that still has room. Without an id chance decides.</summary>
    public GodAnswer EnchantItems(Creature c, string? enchantmentId = null)
    {
        if (Gone(c) is { } why) return No(why);
        if (c.Items.Count == 0) return No($"{c.FullName} carries nothing that could be enchanted");
        EnchantmentDef? rune = null;
        if (!string.IsNullOrEmpty(enchantmentId) && (rune = Content.Enchantments.Find(e => e.Id == enchantmentId)) == null) return No("Nobody knows this enchantment");
        bool Holds(Item i, EnchantmentDef e) => !i.Enchantments.Contains(e) && (e.Slots.Count == 0 || e.Slots.Contains(i.Def.Slot));
        var item = c.Items.Where(i => i.Enchantments.Count < 2 && (rune != null ? Holds(i, rune) : Content.Enchantments.Exists(e => Holds(i, e)))).OrderBy(i => i.Def.Slot).FirstOrDefault();
        if (item == null) return No(rune == null ? $"Nothing that {c.FullName} carries can hold more magic" : $"Nothing that {c.FullName} carries can hold the enchantment {rune.Name}");
        if (Unpaid(GodPower.Enchant, rune == null ? 1 : 0.7 + 0.4 * (int)rune.Rarity, out var poor)) return poor;
        if (rune != null) { item.Enchantments.Add(rune); item.Log(TickCount, $"Enchanted by a god: {rune.Name}"); } else Enchant(item, 0.8, "a god");
        Show("bless", c.X, c.Y);
        Renew(c);
        return Done($"{c.FullName} now carries {A(item.FullName)}", c);
    }

    public GodAnswer RepairItems(Creature c)
    {
        if (Gone(c) is { } why) return No(why);
        var worn = c.Items.Where(i => i.Condition < 1).ToList();
        if (worn.Count == 0) return No(c.Items.Count == 0 ? $"{c.FullName} carries nothing" : $"Everything {c.FullName} carries is like new");
        if (Unpaid(GodPower.Repair, 1, out var poor)) return poor;
        foreach (var i in worn) Repair(i, 1, "a god");
        Renew(c);
        return Done(worn.Count == 1 ? $"The {worn[0].FullName} of {c.FullName} shines like new" : $"{worn.Count} things of {c.FullName} shine like new", c);
    }

    /// <summary>A name is a gift. The first one a god gives also gives strength.</summary>
    public GodAnswer NameCreature(Creature c, string name)
    {
        if (Gone(c) is { } why) return No(why);
        name = string.Join(' ', (name ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (name.Length is < 2 or > 24) return No("A name needs 2 to 24 letters");
        if (!name.All(l => char.IsLetter(l) || l is ' ' or '-' or '\'')) return No("A name consists of letters");
        if (name == c.Name) return No("That already is its name");
        if (_usedNames.Contains(name) || Creatures.Exists(o => o.Name == name)) return No($"Somebody has already carried the name {name} in this world");
        if (Unpaid(GodPower.Name, 1, out var poor)) return poor;
        _usedNames.Add(name);
        string old = c.FullName;
        c.Name = name;
        c.Notable = true;
        bool first = _namedByGod.Add(c.Id);
        if (first)
        {
            c.Legacy += 0.15;
            Renew(c);
            (c.Hp, c.Mp) = (c.MaxHp, c.MaxMp);
        }
        Show("bless", c.X, c.Y);
        GodRecord(Importance.Normal, $"A voice that only {old} could hear gave it a name: {name}", c);
        return Done(first ? $"{old} is now {c.FullName}. The name makes it stronger" : $"{old} is now called {c.FullName}", c);
    }

    public GodAnswer Strengthen(Creature c, double days = 5) => SetMark(c, GodPower.Strengthen, 0.4, days);

    /// <summary>Sets a creature down somewhere else.</summary>
    public GodAnswer Carry(Creature c, int x, int y)
    {
        if (Gone(c) is { } why) return No(why);
        if (MakeRoom(ref x, ref y) is { } no) return No(no);
        if (!Almighty && (c.IsGuardian || c.IsKeeper && FloorOf(y) != FloorOf(c.Y))) return No($"{c.FullName} is bound to its post and does not let go");
        if (!Almighty && IsMonster(c) && TownRow(y) && !StampedeNow) return No(TownWard);
        if (c.X == x && c.Y == y) return No($"{c.FullName} is already there");
        if (Unpaid(GodPower.Carry, 1, out var poor)) return poor;
        if (c.Duel is { } duel) EndDuel(duel, null, "");
        LeaveBurrow(c);
        SetGoal(c, c.EvolvingTo != null ? Goal.Evolve : Goal.Idle);
        c.Path = null;
        c.LastAttacker = null;
        (c.X, c.Y, c.PrevX, c.PrevY, c.LastMoveTick) = (x, y, x, y, TickCount);
        if (c.IsKeeper && Core != null) foreach (var (z, k) in Core.Keepers.ToList()) if (k == c && z != FloorOf(y)) { Core.Keepers.Remove(z); c.IsKeeper = false; }
        Note(c);
        if (Almighty) StormTown(c);
        c.Log(TickCount, $"Was lifted by an invisible hand and set down {Where(y)}");
        return Done($"{c.FullName} looks around in surprise", c);
    }

    // ==== Curse ====

    private GodAnswer SetMark(Creature c, GodPower power, double share, double days)
    {
        if (Gone(c) is { } why) return No(why);
        bool curse = share < 0;
        if (Marks.Exists(m => m.Who == c && m.Amount < 0 == curse)) return No($"{c.FullName} already {(curse ? "suffers under a curse" : "carries a blessing")}");
        if (!(days > 0)) return No("That would be over before it begins");
        days = Math.Min(days, 400);
        if (Unpaid(power, days / 5, out var poor)) return poor;
        // The opposite is lifted first.
        foreach (var m in Marks) if (m.Who == c) m.Until = TickCount;
        LiftMarks();
        // Works on the power behind all attributes, so levels, food and children are not touched.
        double amount = share * (1 + 0.08 * c.Genes.Growth * (c.Level - 1) + c.Legacy);
        c.Legacy += amount;
        Renew(c);
        Marks.Add(new GodMark { Who = c, Amount = amount, Until = TickCount + (long)(days * Def.TicksPerDay) });
        Show(curse ? "curse" : "bless", c.X, c.Y);
        c.Log(TickCount, curse ? "A shadow settled on its shoulders" : "A light walks beside it");
        return Done($"{c.FullName} {(curse ? "feels heavy and weak" : "stands taller")}. It will last {days:0.#} days", c);
    }

    private void LiftMarks()
    {
        for (int i = Marks.Count - 1; i >= 0; i--)
        {
            var m = Marks[i];
            if (m.Who.Alive && TickCount < m.Until) continue;
            Marks.RemoveAt(i);
            m.Who.Legacy -= m.Amount;
            if (!m.Who.Alive) { m.Who.Refresh(); continue; }
            Renew(m.Who);
            m.Who.Log(TickCount, m.Amount < 0 ? "The shadow is gone" : "The light went out");
        }
    }

    public GodAnswer Weaken(Creature c, double days = 5) => SetMark(c, GodPower.Weaken, -0.4, days);

    public GodAnswer PoisonCreature(Creature c)
    {
        if (Gone(c) is { } why) return No(why);
        if (c.Species.Undead) return No("The dead laugh about poison");
        if (c.Mod(Stat.PoisonResistance) >= 0.95) return No($"{c.FullName} licks its lips. Poison does nothing here");
        if (Unpaid(GodPower.Poison, 1, out var poor)) return poor;
        AddPoison(c, c.MaxHp * 0.9, null);
        Show("curse", c.X, c.Y);
        c.Log(TickCount, "Something in its veins turned black");
        return Done($"{c.FullName} turns pale: {c.Poison:0.0} poison against {c.Hp:0.0} health", c);
    }

    /// <summary>The deeds that taught the skill are forgotten too, so it has to be earned again.</summary>
    public GodAnswer TakeSkill(Creature c, string skillId)
    {
        if (Gone(c) is { } why) return No(why);
        if (c.Find(skillId) is not { } skill) return No($"{c.FullName} does not have this skill");
        if (Unpaid(GodPower.Forget, 0.5 + 0.5 * (int)skill.Def.Rarity, out var poor)) return poor;
        c.Skills.Remove(skill);
        if (skill.Def.Rarity == Rarity.Unique) _uniqueTaken.Remove(skill.Def.Id);
        if (skill.Def.Learn is { } learn)
        {
            double had = c.Deeds[(int)learn.Deed];
            c.Deeds[(int)learn.Deed] = 0;
            foreach (var s in c.Skills) if (s.Def.Training == learn.Deed) s.Mark -= had; // the others keep their progress
            if (c.Blood != null && c.BloodStage < c.Blood.Stages.Count && c.Blood.Stages[c.BloodStage].Deed == learn.Deed) c.BloodMark -= had;
        }
        if (skill.Source == SkillSource.Attuned) c.AttunementStrength = Math.Min(c.AttunementStrength, 0.4);
        if (skill.Source == SkillSource.Blood && c.Blood is { Stages.Count: > 0 } blood) { c.BloodStage = 0; c.BloodMark = c.Deeds[(int)blood.Stages[0].Deed]; } // back to sleep
        if (skill.Def.Id == SoulSkill) _reborn.Remove(c.Id); // the other life is forgotten
        Renew(c);
        Show("curse", c.X, c.Y);
        GodRecord(skill.Def.Rarity >= Rarity.Epic ? Importance.Normal : Importance.Minor, $"{c.FullName} woke up and had forgotten {skill.Def.Name}", c);
        return Done($"{c.FullName} no longer knows {skill.Def.Name}{(skill.Def.Rarity == Rarity.Unique ? ". It waits for a new holder" : "")}", c);
    }

    public GodAnswer BreakItems(Creature c)
    {
        if (Gone(c) is { } why) return No(why);
        var whole = c.Items.Where(i => i.Condition > 0).ToList();
        if (whole.Count == 0) return No($"{c.FullName} carries nothing that could break");
        if (Unpaid(GodPower.BreakItems, whole.Count, out var poor)) return poor;
        foreach (var i in whole)
        {
            i.Condition = 0;
            ItemsBroken++;
            i.Log(TickCount, $"Shattered in the hands of {c.FullName}, for no reason anyone could find");
        }
        Renew(c);
        Show("curse", c.X, c.Y);
        c.Log(TickCount, "All its equipment broke at once");
        return Done($"{string.Join(", ", whole.Select(i => i.FullName))}: broken".Capital(), c);
    }

    /// <summary>Lightning that hurts everyone around a tile, even in burrows.</summary>
    public GodAnswer Smite(int x, int y, int radius = 1, double power = 40)
    {
        if (GroundProblem(x, y) is { } why) return No(why);
        radius = Math.Clamp(radius, 0, 6);
        if (!(power > 0)) return No("A flash without thunder");
        if (Unpaid(GodPower.Smite, (0.5 + 0.5 * radius) * Math.Max(0.5, power / 40), out var poor)) return poor;
        var (hit, dead) = Lightning(x, y, radius, power, "the wrath of a god");
        GodRecord(dead > 2 ? Importance.Major : Importance.Normal, $"Lightning without a cloud struck {Where(y)}. {(dead > 0 ? $"{dead} died" : hit > 0 ? "Whoever was there will not forget it" : "Only stone was hurt")}");
        return Done(hit == 0 ? "The thunder rolls over empty ground" : $"{hit} struck, {dead} dead", y: y);
    }

    private (int Hit, int Dead) Lightning(int x, int y, int radius, double power, string cause)
    {
        int top = FloorOf(y) * FloorHeight, hit = 0, dead = 0, fromX = x, fromY = y;
        for (int i = 0; i < 4 && fromY > top; i++) // a crooked line down to the target
        {
            int nx = Math.Clamp(fromX + (i % 2 == 0 ? 2 : -1), 0, W - 1), ny = Math.Max(top, fromY - 3);
            Bolts.Add(new Bolt(nx, ny, fromX, fromY, Element.Light, TickCount));
            (fromX, fromY) = (nx, ny);
        }
        Show("lightning", x, y);
        foreach (int tile in GodArea(x, y, radius))
        {
            if (Rock[tile]) continue;
            Moss[tile] *= 0.4f;
            if (tile != y * W + x && tile % 3 == 0) Bolts.Add(new Bolt(x, y, tile % W, tile / W, Element.Light, TickCount));
        }
        foreach (var c in Creatures)
        {
            if (!c.Alive || Dist(c.X, c.Y, x, y) > radius) continue;
            hit++;
            _struck[c.Species.Lineage] = _struck.GetValueOrDefault(c.Species.Lineage) + 1;
            if (Hurt(c, power * (1 - 0.5 * Dist(c.X, c.Y, x, y) / (radius + 1.0)), cause)) dead++;
        }
        return (hit, dead);
    }

    /// <summary>Damage without an attacker. True if it was deadly.</summary>
    private bool Hurt(Creature c, double damage, string cause)
    {
        c.Hp -= damage;
        c.LastHurt = TickCount;
        c.Deeds[(int)Deed.Hurt] += damage / c.MaxHp;
        if (c.Hp <= 0) { Die(c, cause); return true; }
        if (c.Hp < c.MaxHp * 0.25) c.Deeds[(int)Deed.NearDeath]++;
        return false;
    }

    // ==== The dead ====

    private Corpse? CorpseAt(int x, int y, Func<Corpse, bool> fits) =>
        Corpses.Where(k => Dist(k.X, k.Y, x, y) <= 1).OrderBy(k => fits(k) ? 0 : 1).ThenBy(k => Dist(k.X, k.Y, x, y)).ThenByDescending(k => k.Body.Level).FirstOrDefault();

    public GodAnswer RaiseUndead(int x, int y)
    {
        if (CorpseAt(x, y, CanRise) is not { } k) return No("No dead body lies here");
        if (k.Body.Species.Undead) return No($"{k.Body.FullName} was already dead once. It will not rise again");
        if (!k.Body.Species.CanRise) return No($"{A(k.Body.Species.Name).Capital()} leaves nothing behind that could stand up");
        if (!CanRise(k)) return No($"Too little is left of {k.Body.FullName}");
        if (!Almighty && TownRow(k.Y) && !StampedeNow) return No($"{TownWard}, and that counts for the dead too");
        if (!Almighty && Def.Undead.MostUndead > 0 && Creatures.Count(c => c.Species.Undead) >= Def.Undead.MostUndead) return No("This place cannot carry more undead");
        if (Unpaid(GodPower.RaiseUndead, 1 + k.Body.Level / 20.0, out var poor)) return poor;
        if (Raise(k, null, "god") is not { } c) return No($"{k.Body.FullName} does not answer");
        LastCreated = c;
        GodRecord(Importance.Normal, $"A god spoke the name of {k.Body.FullName}, and something answered", c);
        return Done($"{c.FullName} stands up as {A(c.Species.Name)}", c);
    }

    /// <summary>The same creature lives again, with everything it knew.</summary>
    public GodAnswer Resurrect(int x, int y)
    {
        static bool Can(Corpse k) => k.Energy > 0.5 && !k.Body.Species.Undead && !k.Body.Alive;
        if (CorpseAt(x, y, Can) is not { } k) return No("No dead body lies here");
        var c = k.Body;
        if (c.Species.Undead) return No($"{c.FullName} has no life to return to");
        if (!Can(k)) return No($"Too little is left of {c.FullName}");
        if (IsMonster(c) && TownRow(k.Y) && !StampedeNow) return No(TownWard);
        if (Unpaid(GodPower.Resurrect, 0.5 + c.Level / 20.0 + 0.5 * (c.Rung - 1), out var poor)) return poor;

        GodSettle();  // if it died in this very moment
        StandUp(k);
        LastCreated = c;
        Show("rise", c.X, c.Y);
        GodRecord(Importance.Major, $"{c.FullName} was dead, and lives. Nobody can explain it", c);
        return Done($"{c.FullName} breathes again", c);
    }

    /// <summary>The dead get up again as they were. For the hand of a god, and for the temple.</summary>
    private void StandUp(Corpse k)
    {
        var c = k.Body;
        Corpses.Remove(k);
        k.Energy = 0; // whoever was eating stops
        c.DeathTick = -1;
        (c.X, c.Y, c.PrevX, c.PrevY, c.LastMoveTick) = (k.X, k.Y, k.X, k.Y, TickCount);
        (c.Target, c.TargetCorpse, c.LastAttacker, c.Poisoner, c.PendingFather, c.Master, c.Path, c.Duel) = (null, null, null, null, null, null, null, null);
        (c.Poison, c.StunnedUntil, c.EvolvingTo, c.BirthDue, c.Hidden, c.Goal, c.Minions, c.Inspired, c.LastHurt) = (0, 0, null, -1, false, Goal.Idle, 0, 0, -10000);
        c.Returned = true; // somebody keeps count of that
        // Old age does not take it again tomorrow.
        c.LifespanTicks = Math.Max(c.LifespanTicks, TickCount - c.BirthTick + (long)(c.Species.LifespanDays * 0.3 * Def.TicksPerDay));
        // A unique skill may have found another holder in the meantime.
        c.Skills.RemoveAll(s => s.Def.Rarity == Rarity.Unique && !_uniqueTaken.Add(s.Def.Id));
        if (k.Core <= 0) c.CoreSize = Math.Min(c.CoreSize, 0.9);
        k.Core = 0;
        c.HasPickaxe = k.HasPickaxe;
        c.Bag.Clear();
        foreach (var (id, count) in k.Bag) c.Bag[id] = count;
        k.Bag.Clear();
        foreach (var item in k.Items)
            if (c.Species.UsesItems && c.Equipped(item.Def.Slot) == null && Suits(c, item.Def)) c.Items.Add(item); else TakeOrDrop(c, item, k.X, k.Y);
        k.Items.Clear();
        if (c.Colony is { Ended: true }) c.Colony = null;
        // A post is only kept if nobody else has taken it.
        if (c.IsGuardian && (Core == null || Core.Guardian != c)) LosePost(c);
        if (c.IsKeeper && (Core == null || !Core.Keepers.ContainsValue(c))) LosePost(c);
        if (c.Person is { } p)
        {
            (p.Party, p.Errand, p.BusyUntil) = (null, Errand.None, 0);
            // Somebody else does the job now.
            if (p.Job != "" && Creatures.Exists(o => o.Person?.Job == p.Job)) p.Job = "";
        }
        else if (c.Species.Lineage == "people") Hermits.Add(c);
        if (c.Blood != null) c.Blood.Ended = false;
        UpdateAge(c);
        c.SkillsChanged();
        (c.Hp, c.Mp, c.Energy) = (c.MaxHp * 0.6, c.MaxMp * 0.5, c.MaxEnergy * 0.7);
        Creatures.Add(c);
        if (c.Colony != null) CountColony(c.Colony);
        MakeNotable(c, "came back from the dead");
        if (c.Title == "Demon Lord" && DemonLord is not { Alive: true }) DemonLord = c;
    }

    // ==== The land ====

    /// <summary>Tiles that rock must never fall on: creatures and everything that lies or stands somewhere.</summary>
    private HashSet<int> Occupied()
    {
        var used = new HashSet<int>(Traps.Keys);
        foreach (var c in Creatures) used.Add(c.Y * W + c.X);
        foreach (var c in _newborn) used.Add(c.Y * W + c.X);
        foreach (var k in Corpses) used.Add(k.Y * W + k.X);
        foreach (var k in Chests) used.Add(k.Y * W + k.X);
        foreach (var k in LooseItems) used.Add(k.Y * W + k.X);
        foreach (var k in LooseCores) used.Add(k.Y * W + k.X);
        return used;
    }

    private const double LeastOpen = 0.2; // a floor needs room to live

    private bool CanFill(int tile, HashSet<int> used)
    {
        int x = tile % W, y = tile / W;
        if (Rock[tile] || used.Contains(tile) || _link[tile] != 0 || Burrow[tile] || Nest[tile] || IsEdge(x, y % FloorHeight)) return false;
        if (Surface[tile] is not (Ground.Cave or Ground.Grass or Ground.Field)) return false;
        if (Core != null && Dist(x, y, Core.X, Core.Y) <= 2) return false;
        return _openTiles[FloorOf(y)] >= W * FloorHeight * LeastOpen && !WouldSplit(tile);
    }

    /// <summary>True if closing a tile would cut a part of the floor off.</summary>
    private bool WouldSplit(int tile)
    {
        // Mostly the eight neighbours are enough: if they are connected with each other, nothing changes.
        Span<int> around = stackalloc int[8];
        int n = 0;
        foreach (var (dx, dy) in Dirs) if (!Rock[tile + dy * W + dx]) around[n++] = tile + dy * W + dx;
        if (n <= 1) return false;
        int reached = 1;
        for (int i = 0; i < reached; i++)
            for (int j = reached; j < n; j++)
                if (Math.Abs(around[i] % W - around[j] % W) <= 1 && Math.Abs(around[i] / W - around[j] / W) <= 1)
                { (around[reached], around[j]) = (around[j], around[reached]); reached++; }
        if (reached == n) return false;
        // Otherwise look for a way around, outside of the tile itself.
        var seen = new HashSet<int> { tile, around[0] };
        var open = new Queue<int>();
        open.Enqueue(around[0]);
        while (open.TryDequeue(out int p))
            foreach (var (dx, dy) in Dirs)
            {
                int q = p + dy * W + dx;
                if (!Rock[q] && seen.Add(q)) open.Enqueue(q);
            }
        for (int i = 1; i < n; i++) if (!seen.Contains(around[i])) return true;
        return false;
    }

    private void FillUp(int tile)
    {
        Rock[tile] = true;
        Moss[tile] = 0;
        _digProgress[tile] = 0;
        _openTiles[FloorOf(tile / W)]--;
        if (tile / W < FloorHeight) _ways?.Clear();
        if (Surface[tile] != Ground.Cave) Surface[tile] = Ground.Tree;
    }

    /// <summary>Until now rock never came back, so every plan that leads through it has to be made again.</summary>
    private void AfterFilling(HashSet<int> filled)
    {
        if (filled.Count == 0) return;
        foreach (var c in Creatures.Concat(_newborn))
        {
            if (c.Path != null && c.Path.Exists(filled.Contains))
            {
                c.Path = null;
                if (c.Goal is Goal.Travel or Goal.SeekMate or Goal.Scavenge or Goal.Dig or Goal.StrikeCore) c.Goal = Goal.Idle;
            }
            if (c.Goal is Goal.Wander or Goal.Graze && filled.Contains(c.GoalY * W + c.GoalX)) c.Goal = Goal.Idle;
        }
        foreach (var colony in Colonies) colony.HomeDist = null;
        foreach (var k in Calamities) k.WayIn = k.WayOut = null;
    }

    /// <summary>Rock that can be opened: not the outer wall, and beside open ground, so that no closed holes appear.</summary>
    private bool CanOpen(int tile)
    {
        if (Almighty && Rock[tile] && Surface[tile] == Ground.Cave && !IsEdge(tile % W, tile / W % FloorHeight)) return true;
        if (!Diggable(tile) && !(Rock[tile] && Surface[tile] == Ground.Tree && !IsEdge(tile % W, tile / W % FloorHeight))) return false;
        foreach (var (dx, dy) in Dirs) if (!Rock[tile + dy * W + dx]) return true;
        return false;
    }

    private void OpenUp(int tile)
    {
        DigOut(tile, null);
        if (Surface[tile] == Ground.Tree) Surface[tile] = Ground.Grass;
    }

    public GodAnswer OpenRock(int x, int y, int radius = 0)
    {
        if (x < 0 || y < 0 || x >= W || y >= H) return No("There is nothing out there");
        var area = GodArea(x, y, Math.Clamp(radius, 0, Almighty ? 40 : 8)).Where(t => Rock[t]).ToList();
        if (area.Count == 0) return No("There is no rock here");
        if (!area.Exists(CanOpen))
            return No(area.TrueForAll(t => IsEdge(t % W, t / W % FloorHeight)) ? "The outer walls hold the world together. They stay"
                : area.Exists(t => Surface[t] == Ground.House) ? "Leave the people their walls"
                : _openTiles[FloorOf(y)] >= W * FloorHeight * Def.MaxOpenShare ? "This floor is hollow enough. One more hole and it would collapse"
                : "Begin at the wall of a cave. A hole without a way in helps nobody");
        if (Unpaid(GodPower.OpenRock, Math.Max(1, area.Count * 0.4), out var poor)) return poor;
        int opened = 0;
        for (bool more = true; more;) // from the cave inwards
        {
            more = false;
            for (int i = area.Count - 1; i >= 0; i--)
                if (CanOpen(area[i])) { OpenUp(area[i]); area.RemoveAt(i); opened++; more = true; }
        }
        if (opened > 8) GodRecord(Importance.Minor, $"The rock {Where(y)} opened like a door");
        return Done(TownRow(y) ? $"{Tiles(opened)} of forest cleared" : $"{Tiles(opened)} of rock turned to dust", y: y);
    }

    private static string Tiles(int n) => n == 1 ? "One tile" : $"{n} tiles";

    public GodAnswer CloseRock(int x, int y, int radius = 0)
    {
        if (x < 0 || y < 0 || x >= W || y >= H) return No("There is nothing out there");
        var used = Occupied();
        var area = GodArea(x, y, Math.Clamp(radius, 0, Almighty ? 40 : 8)).Where(t => !Rock[t]).ToList();
        if (area.Count == 0) return No("There is already rock here");
        if (!area.Exists(t => CanFill(t, used)))
        {
            int t = area.Contains(y * W + x) ? y * W + x : area[0];
            return No(Creatures.Exists(c => c.Y * W + c.X == t) ? "Somebody stands there. A god builds no graves by accident"
                : used.Contains(t) ? "Something lies there that would be lost" : _link[t] != 0 ? "The stairs must stay free" : Nest[t] || Burrow[t] ? "Somebody lives there"
                : Surface[t] is not (Ground.Cave or Ground.Grass or Ground.Field) ? "The town needs this place" : Core != null && Dist(t % W, t / W, Core.X, Core.Y) <= 2 ? "The dungeon core pushes the rock away"
                : _openTiles[FloorOf(y)] < W * FloorHeight * LeastOpen ? "There would be no air left on this floor" : "That would wall in a part of this floor");
        }
        if (Unpaid(GodPower.CloseRock, Math.Max(1, area.Count * 0.4), out var poor)) return poor;
        var filled = new HashSet<int>();
        foreach (int t in area) if (CanFill(t, used)) { FillUp(t); filled.Add(t); }
        AfterFilling(filled);
        int left = area.Count - filled.Count;
        if (filled.Count > 8) GodRecord(Importance.Minor, $"Where there was open ground {Where(y)}, there is {(TownRow(y) ? "forest" : "stone")} now");
        return Done($"{Tiles(filled.Count)} {(TownRow(y) ? "overgrown with trees" : "closed")}{(left > 0 ? $", {left} left open so that nobody and nothing is locked in" : "")}", y: y);
    }

    /// <summary>Bends a ley line. An empty kind keeps what is there, "pure" makes it pure. The strength is added.</summary>
    public GodAnswer ShapeMana(int x, int y, int radius, string? manaId, double strength = 0)
    {
        if (x < 0 || y < 0 || x >= W || y >= H) return No("There is nothing out there");
        if (TownRow(y)) return No("No ley line runs below the town");
        int? kind = null;
        if (manaId == "pure") kind = 0;
        else if (!string.IsNullOrEmpty(manaId))
        {
            kind = Content.ManaKinds.FindIndex(m => m.Id == manaId) + 1;
            if (kind == 0) return No("The world does not know this kind of mana");
        }
        if (kind == null && !(Math.Abs(strength) > 0)) return No("Choose a kind of mana or a new strength");
        radius = Math.Clamp(radius, 0, 14);
        strength = double.IsNaN(strength) ? 0 : Math.Clamp(strength, -1.3, 1.3);
        if (Unpaid(GodPower.Mana, 0.5 + radius / 8.0 + Math.Abs(strength), out var poor)) return poor;
        BendMana(x, y, radius, kind, strength);
        string name = kind is > 0 ? Content.ManaKinds[kind.Value - 1].Name.ToLowerInvariant() : kind == 0 ? "pure" : "";
        GodRecord(Importance.Minor, $"The mana {Where(y)} {(name != "" ? $"has turned {name}" : strength > 0 ? "has become dense" : "has grown thin")}");
        return Done($"{(name != "" ? $"{name.Capital()} mana gathers here" : strength > 0 ? "The mana thickens" : "The mana drains away")}, strength {Mana[y * W + x]:0.00}", y: y);
    }

    private void BendMana(int x, int y, int radius, int? kind, double strength)
    {
        var f = Floors[FloorOf(y)].Def;
        foreach (int t in GodArea(x, y, radius))
        {
            double dx = t % W - x, dy = t / W - y, fall = 1 - (dx * dx + dy * dy) / ((radius + 1.0) * (radius + 1.0));
            Mana[t] = (float)Math.Clamp(Mana[t] + strength * Math.Max(0, fall), 0, 1.3);
            // While the dungeon fades, its mana is calculated anew every day from what it once was.
            if (t < _manaBefore.Length) _manaBefore[t] = (float)Math.Min(1.3, Mana[t] / Math.Max(0.1, ManaLeft));
            if (kind == null) continue;
            ManaKind[t] = kind.Value;
            _growth[t] = GrowthAt(t, f);
        }
    }

    /// <summary>Above 0 it grows, below 0 it withers.</summary>
    public GodAnswer ShapeMoss(int x, int y, int radius, double amount)
    {
        if (x < 0 || y < 0 || x >= W || y >= H) return No("There is nothing out there");
        if (TownRow(y)) return No("The gardeners of the town do not want moss");
        var area = GodArea(x, y, Math.Clamp(radius, 0, Almighty ? 40 : 14)).Where(t => !Rock[t]).ToList();
        if (area.Count == 0) return No("Nothing grows inside the rock");
        if (!(Math.Abs(amount) > 0)) return No("Shall it grow or wither?");
        if (area.TrueForAll(t => amount > 0 ? Moss[t] >= 1 : Moss[t] <= 0)) return No(amount > 0 ? "The moss could not be thicker" : "Nothing is left to wither");
        if (Unpaid(GodPower.Moss, Math.Max(0.5, area.Count / 40.0), out var poor)) return poor;
        foreach (int t in area) Moss[t] = (float)Math.Clamp(Moss[t] + amount, 0, 1);
        return Done(amount > 0 ? $"{Tiles(area.Count)} of fresh green" : $"{Tiles(area.Count)} turn grey", y: y);
    }

    // ==== The dungeon core ====

    private string NoCore => Def.Core == null ? "This place has never had a dungeon core" : "The dungeon core is gone. Let a new one form first";

    public GodAnswer ChangeCoreMana(double amount)
    {
        if (Core == null) return No(NoCore);
        if (!(Math.Abs(amount) > 0)) return No("The core waits");
        if (amount < 0 && Core.Mana <= 0) return No("The core is already empty");
        if (Unpaid(GodPower.CoreMana, Math.Max(0.5, Math.Abs(amount) / 300), out var poor)) return poor;
        double before = Core.Mana;
        Core.Mana = Math.Clamp(Core.Mana + amount, 0, 1e7);
        GodRecord(Importance.Minor, amount > 0 ? "The dungeon core pulses faster. Somebody has fed it" : "The light of the dungeon core flickers. Something drinks from it");
        return Done(amount > 0 ? $"The core drinks {Core.Mana - before:0} mana and now holds {Core.Mana:0}" : $"The core loses {before - Core.Mana:0} mana and holds {Core.Mana:0}");
    }

    /// <summary>Heals or cracks the core by a share of its full health. A crack too many destroys it.</summary>
    public GodAnswer ChangeCoreHealth(double share)
    {
        if (Core == null) return No(NoCore);
        if (!(Math.Abs(share) > 0)) return No("The core waits");
        if (share > 0 && Core.Hp >= Core.MaxHp) return No("There is not a scratch on the core");
        if (share < 0 && Core.Hp + share * Core.MaxHp <= 0) return ShatterTheCore();
        if (Unpaid(GodPower.CoreHealth, Math.Max(0.3, Math.Abs(share) * 2), out var poor)) return poor;
        Core.Hp = Math.Min(Core.MaxHp, Core.Hp + share * Core.MaxHp);
        GodRecord(share > 0 ? Importance.Minor : Importance.Normal, share > 0 ? "The cracks in the dungeon core close" : "A crack runs through the dungeon core, and the whole dungeon winces");
        return Done($"The core has {Core.Hp:0} of {Core.MaxHp:0} health");
    }

    public GodAnswer ChangeTemper(Temper temper)
    {
        if (Core == null) return No(NoCore);
        if (!Enum.IsDefined(temper)) return No("A core cannot feel that");
        if (Core.Temper == temper) return No($"The core already is {TemperText(temper)}");
        if (Unpaid(GodPower.CoreTemper, 1, out var poor)) return poor;
        Core.Temper = temper;
        GodRecord(Importance.Normal, $"The dungeon has changed its mind about everything. Its core is now {TemperText(temper)}");
        return Done($"The core is now {TemperText(temper)}");
    }

    public GodAnswer ShatterTheCore()
    {
        if (Core == null) return No(NoCore);
        if (Unpaid(GodPower.CoreShatter, 1, out var poor)) return poor;
        GodRecord(Importance.Major, "A god closed a hand around the heart of the dungeon");
        ShatterCore(null);
        _ownDrama += Drama(Importance.Historic);
        CoreLostBy = "a god";
        return Done("The core is dust. The mana of the dungeon begins to fade");
    }

    /// <summary>A new heart, long before the ley lines would find each other by themselves.</summary>
    public GodAnswer FormCore(Temper? temper = null)
    {
        if (Def.Core == null) return No("The ley lines of this cave are too weak for a core");
        if (Core != null) return No("Two hearts would tear the dungeon apart");
        if (Unpaid(GodPower.CoreForm, 1, out var poor)) return poor;
        Rebirth(null);
        _ownDrama += Drama(Importance.Historic);
        if (temper is { } t && Enum.IsDefined(t)) Core!.Temper = t;
        return Done($"A new core has formed on {FloorText(FloorOf(Core!.Y))}. It is {TemperText(Core.Temper)}");
    }

    /// <summary>The next floor opens at once and costs the core nothing.</summary>
    public GodAnswer GrowFloor()
    {
        if (Core == null) return No(NoCore);
        if (Core.FloorsGrown >= Def.DeeperFloors.Count) return No("The dungeon has reached the bottom of the world");
        if (Unpaid(GodPower.CoreFloor, 1, out var poor)) return poor;
        // The same as in CoreDay, without the price.
        var f = Def.DeeperFloors[Core.FloorsGrown];
        foreach (var c in Creatures) _knownLineages.Add(c.Species.Lineage);
        Did("floors grown");
        Core.FloorsGrown++;
        AddFloor(f);
        PlaceCore();
        PeopleNewFloor(f);
        if (Core.Guardian is { Alive: true } g)
        {
            LeaveBurrow(g);
            if (g.Duel is { } duel) EndDuel(duel, null, "");
            (g.X, g.Y, g.PrevX, g.PrevY, g.Path, g.HomeFloor) = (Core.X, Core.Y, Core.X, Core.Y, null, Floors.Count - 1);
        }
        GodRecord(Importance.Historic, $"A god pushed, and the dungeon sank. {FloorText(Floors.Count - 1).Capital()}, {Floors[^1].Name}, opens below, and the core with it");
        return Done($"{Floors[^1].Name} opens below everything else");
    }

    // ==== Disasters and wonders ====

    /// <summary>Plague, famine, mana storm, earthquake or rain of blessings, on one floor or everywhere (-1).</summary>
    public GodAnswer Unleash(GodPower kind, int floor = -1, double days = 0)
    {
        if (kind == GodPower.Stampede) return StartStampede();
        if (kind is not (GodPower.Plague or GodPower.Famine or GodPower.ManaStorm or GodPower.Earthquake or GodPower.Blessings)) return No("That is no disaster");
        if (floor < -1 || floor >= Floors.Count) return No("There is no such floor");
        if (HasTown && floor == 0 && kind is GodPower.Famine or GodPower.ManaStorm or GodPower.Earthquake && HasTown && floor == 0)
            return No(kind == GodPower.Famine ? "The town lives on trade, not on moss" : kind == GodPower.ManaStorm ? "No ley line runs below the town" : "The town stands on good ground. Shake the dungeon instead");
        if (!Almighty && Calamities.Exists(k => k.Kind == kind && (k.Floor == floor || k.Floor < 0 || floor < 0))) return No($"{CalamityName(kind)} is already happening. One is enough");
        List<Creature> first = [];
        if (kind == GodPower.Plague)
        {
            first = Creatures.Where(c => CanFallIll(c) && Touches(floor, c.Y)).ToList();
            if (first.Count == 0) return No("Nobody is there who could fall ill");
        }
        if (Unpaid(kind, floor < 0 ? 1.5 : 0.7, out var poor)) return poor;
        if (!(days > 0)) days = kind switch { GodPower.Plague => 8, GodPower.Famine => 5, GodPower.ManaStorm => 3, _ => 2 };
        var k = new Calamity { Kind = kind, Floor = floor, Started = TickCount, Until = TickCount + (long)(Math.Min(days, 40) * Def.TicksPerDay) };
        Calamities.Add(k);
        string where = floor < 0 ? "everywhere" : TownRow(floor * FloorHeight) ? $"in {Town!.Name}" : $"on {FloorText(floor)}";
        string text = "";
        switch (kind)
        {
            case GodPower.Plague:
                for (int i = Math.Max(3, first.Count / 25); i > 0 && first.Count > 0; i--) { var c = Rng.Pick(first); first.Remove(c); FallIll(k, c); }
                text = $"A plague has broken out {where}. The first {k.Members.Count} are coughing";
                break;
            case GodPower.Famine: text = $"The moss turns grey {where}. A famine begins"; break;
            case GodPower.ManaStorm: text = $"The ley lines tear loose {where}. A mana storm rises"; break;
            case GodPower.Blessings: text = $"Warm rain falls {where}, even below the earth. A god is smiling"; break;
            case GodPower.Earthquake:
                var (fell, opened) = (0, 0);
                foreach (int z in FloorsOf(k)) { var (a, b) = Shake(k, z, 6); fell += a; opened += b; }
                text = $"The earth shakes {where}. {fell} tiles have caved in, {opened} new openings gape{(k.Deaths > 0 ? $", {k.Deaths} were killed" : "")}";
                break;
        }
        GodRecord(Importance.Historic, text);
        return Done(text);
    }

    public static string CalamityName(GodPower kind) => kind switch
    { GodPower.Plague => "A plague", GodPower.Famine => "A famine", GodPower.ManaStorm => "A mana storm", GodPower.Earthquake => "An earthquake", GodPower.Blessings => "A rain of blessings", GodPower.Stampede => "A stampede", _ => kind.ToString() };

    /// <summary>Ends a disaster or wonder early. The monsters of a stampede turn around instead.</summary>
    public GodAnswer Calm(GodPower kind)
    {
        var some = Calamities.Where(k => k.Kind == kind && !k.Retreating).ToList();
        if (some.Count == 0) return No("There is nothing to calm");
        foreach (var k in some) k.Until = TickCount;
        return Done($"{CalamityName(kind)} comes to an end");
    }

    private bool Touches(int floor, int y) => floor < 0 || FloorOf(y) == floor;
    /// <summary>The floors of the dungeon that a disaster covers.</summary>
    private IEnumerable<int> FloorsOf(Calamity k)
    {
        for (int z = FirstDungeonFloor; z < Floors.Count; z++) if (k.Floor < 0 || k.Floor == z) yield return z;
    }

    /// <summary>Called once per tick, before anyone acts. Everything that lasts happens here.</summary>
    private void GodTick()
    {
        if (Marks.Count > 0) LiftMarks();
        if (WaveStrength > 0) WaveStep();
        if (Hermits.Count > 0 && TickCount % 10 == 0) HermitStep();
        for (int i = Calamities.Count - 1; i >= 0; i--)
        {
            var k = Calamities[i];
            bool over = TickCount >= k.Until;
            switch (k.Kind)
            {
                case GodPower.Plague: over |= PlagueStep(k); break;
                case GodPower.Famine: if (TickCount % 20 == 0) WitherStep(k); break;
                case GodPower.ManaStorm: if (TickCount % 60 == 0) StormStep(k); break;
                case GodPower.Earthquake: if (TickCount % 150 == 0 && Rng.Chance(0.35)) Aftershock(k); break;
                case GodPower.Blessings: if (TickCount % 60 == 0) BlessingStep(k); break;
                case GodPower.Stampede: over = TickCount % 2 == 0 && StampedeStep(k); break;
            }
            if (!over) continue;
            Calamities.RemoveAt(i);
            if (k.Strays) continue;
            GodRecord(Importance.Major, k.Kind switch
            {
                GodPower.Plague => $"The plague has burned out. It took {k.Deaths} lives",
                GodPower.Famine => "The first fresh green shows on the stones. The famine is over",
                GodPower.ManaStorm => $"The mana storm has passed{(k.Deaths > 0 ? $" and left {k.Deaths} dead" : "")}. The ley lines are no longer where they were",
                GodPower.Earthquake => "The earth is quiet again",
                GodPower.Blessings => "The warm rain has stopped. Many look up and wait",
                _ => $"The stampede is over. {Town?.Name} still stands. {TextTools.Counted(k.Deaths, "monster")} and {(k.PeopleLost == 0 ? "nobody else" : k.PeopleLost == 1 ? "one of the people" : $"{k.PeopleLost} people")} lie in the streets",
            });
        }
        if (DemonLord is { Alive: false } lord)
        {
            DemonLord = null;
            Record(Importance.Historic, $"{lord.FullName} has fallen{(lord.LastHarm != "" && lord.Hp <= 0 ? $", struck down by {lord.LastHarm}" : "")}. In the inn the first round is free");
        }
        if (TickCount % Def.TicksPerDay == 0) GodDay();
    }

    private void GodDay()
    {
        // Dice of its own, made from the seed and the day: as long as nothing happens, the rest of the world does not notice them.
        var dice = new Rng(Seed ^ (ulong)TickCount * 0xD1342543DE82EF95UL);
        GrowFaith();
        WanderingSoul(dice);
        Heroes.RemoveAll(c => !c.Alive);
        if (DemonLord is { } lord) lord.Title = "Demon Lord"; // whatever post the core gives it
        // Destiny does not like to leave a demon lord alone.
        if (DemonLord != null && Town != null && Heroes.Count == 0 && dice.Chance(0.06)) ComeHeroes();
        // Whoever was left in the streets after a stampede is chased out.
        if (HasTown && !Calamities.Exists(k => k.Kind == GodPower.Stampede) && Creatures.Exists(c => c.Alive && Invader(c) && InTown(c)))
            Calamities.Add(new Calamity { Kind = GodPower.Stampede, Floor = 0, Started = TickCount, Until = TickCount + Def.TicksPerDay, Retreating = true, Strays = true });
    }

    // ---- Plague ----

    private static bool CanFallIll(Creature c) => c.Alive && !c.Species.Undead && !c.IsGuardian && c.EvolvingTo == null && c.Mod(Stat.PoisonResistance) < 0.8;

    private void FallIll(Calamity k, Creature c)
    {
        if (!k.Touched.Add(c.Id)) return;
        k.Members.Add(c);
        c.Log(TickCount, "Caught the plague");
    }

    /// <summary>The sick lose health and infect who comes close. True when nobody is ill any more.</summary>
    private bool PlagueStep(Calamity k)
    {
        const int every = 20;
        if (TickCount % every != 0) return false;
        double days = every / (double)Def.TicksPerDay;
        for (int i = k.Members.Count - 1; i >= 0; i--)
        {
            var c = k.Members[i];
            if (!c.Alive) { k.Members.RemoveAt(i); continue; } // something else was faster
            if (Rng.Chance(days * 0.45)) { c.Log(TickCount, "Survived the plague"); k.Members.RemoveAt(i); continue; }
            if (Hurt(c, c.MaxHp * 0.55 * days * (1 - Math.Clamp(c.Mod(Stat.PoisonResistance), 0, 0.8)), "the plague")) { k.Deaths++; k.Members.RemoveAt(i); continue; }
            if (!Rng.Chance(days * 3)) continue;
            // One of those within three steps.
            Creature? next = null;
            int seen = 0;
            for (int by = Math.Max(0, (c.Y - 3) / BucketSize); by <= Math.Min(_bh - 1, (c.Y + 3) / BucketSize); by++)
                for (int bx = Math.Max(0, (c.X - 3) / BucketSize); bx <= Math.Min(_bw - 1, (c.X + 3) / BucketSize); bx++)
                    for (int o = _bucketStart[by * _bw + bx]; o < _bucketStart[by * _bw + bx + 1]; o++)
                        if (_spots[o] != c && Dist(_spots[o], c) <= 3 && !k.Touched.Contains(_spots[o].Id) && CanFallIll(_spots[o]) && Rng.Next(++seen) == 0) next = _spots[o];
            if (next != null) FallIll(k, next);
        }
        return k.Members.Count == 0;
    }

    // ---- Famine, storm, blessings ----

    private void WitherStep(Calamity k)
    {
        float left = (float)Math.Pow(0.3, 20.0 / Def.TicksPerDay);
        foreach (int z in FloorsOf(k))
            for (int i = z * W * FloorHeight; i < (z + 1) * W * FloorHeight; i++) Moss[i] *= left;
    }

    /// <summary>Lightning, and twice a day the ley lines jump: what one place gains another one loses.</summary>
    private void StormStep(Calamity k)
    {
        foreach (var c in Creatures) if (Touches(k.Floor, c.Y) && !InTown(c)) c.Mp = c.MaxMp;
        foreach (int z in FloorsOf(k))
        {
            int tile = RandomOpen(z);
            k.Deaths += Lightning(tile % W, tile / W, 1, 9 + 2 * FloorNumber(z), "a mana storm").Dead;
            if (TickCount % (Def.TicksPerDay / 2) >= 60) continue;
            for (int i = 0; i < 2; i++)
            {
                int gain = RandomOpen(z), loss = RandomOpen(z), radius = Rng.Between(5, 9);
                BendMana(gain % W, gain / W, radius, PickManaKind(Floors[z].Def), 0.4);
                BendMana(loss % W, loss / W, radius, Rng.Chance(0.5) ? 0 : null, -0.4);
            }
        }
    }

    private void BlessingStep(Calamity k)
    {
        List<Creature> there = [];
        foreach (var c in Creatures)
        {
            if (!c.Alive || !Touches(k.Floor, c.Y)) continue;
            there.Add(c);
            c.Hp = Math.Min(c.MaxHp, c.Hp + c.MaxHp * 0.15);
            c.Energy = Math.Min(c.MaxEnergy, c.Energy + c.MaxEnergy * 0.08);
            c.Poison = 0;
        }
        foreach (int z in FloorsOf(k))
            for (int i = z * W * FloorHeight; i < (z + 1) * W * FloorHeight; i++) if (!Rock[i]) Moss[i] = Math.Min(1, Moss[i] + 0.03f);
        // Some of them feel more than warmth.
        if (there.Count == 0 || !Rng.Chance(0.6)) return;
        var lucky = Rng.Pick(there);
        var gifts = Content.Gifts.Where(g => g.Rarity <= Rarity.Rare && g.Allowed[lucky.Species.Index] && !KnowsOrOutgrew(lucky, g)).ToList();
        if (gifts.Count == 0) return;
        var gift = Rng.Pick(gifts);
        if (Give(lucky, gift, SkillSource.Gift)) Announce(lucky, gift, "was touched by the warm rain and received");
    }

    // ---- Earthquake ----

    /// <summary>Rock falls and walls burst. Nests, stairs and whoever stands somewhere are never buried.</summary>
    private (int Fell, int Opened) Shake(Calamity k, int floor, int places)
    {
        int fell = 0, opened = 0;
        var filled = new HashSet<int>();
        for (int n = 0; n < places; n++)
        {
            int middle = RandomOpen(floor), x = middle % W, y = middle / W, radius = Rng.Between(3, 5);
            Show("quake", x, y);
            foreach (var c in Creatures)
                if (c.Alive && !c.IsGuardian && Dist(c.X, c.Y, x, y) <= radius && Rng.Chance(0.35) && Hurt(c, c.MaxHp * Rng.Range(0.1, 0.6), "falling rock")) k.Deaths++;
            var used = Occupied();
            foreach (int t in GodArea(x, y, radius))
            {
                if (!Rng.Chance(0.4)) continue;
                if (Rock[t]) { if (CanOpen(t)) { OpenUp(t); filled.Remove(t); opened++; } }
                else if (CanFill(t, used)) { FillUp(t); filled.Add(t); fell++; }
            }
        }
        AfterFilling(filled);
        return (fell, opened);
    }

    private void Aftershock(Calamity k)
    {
        int fell = 0;
        foreach (int z in FloorsOf(k)) fell += Shake(k, z, 2).Fell;
        GodRecord(Importance.Normal, $"The earth trembles once more. {fell} tiles have caved in");
    }

    // ---- Stampede ----

    /// <summary>The monsters of the first floor storm the town.</summary>
    public GodAnswer StartStampede()
    {
        if (Town == null || !HasTown) return No("There is no town that could be stormed");
        if (Almighty) Calamities.RemoveAll(k => k.Kind == GodPower.Stampede);
        if (Calamities.Exists(k => k.Kind == GodPower.Stampede)) return No("The last stampede is not over yet");
        var herd = Creatures.Where(c => Invader(c) && FloorOf(c.Y) == FirstDungeonFloor && c.Adult && !c.Pregnant && !c.IsGuardian && !c.IsKeeper && c.Duel == null && c.EvolvingTo == null && c.Species.BoundToMana <= 0 && c.Species.Caste != "queen")
            .OrderByDescending(c => c.Threat0).ToList();
        if (herd.Count < (Almighty ? 1 : 8)) return No("Too few monsters live on the first floor. That would be a visit, not a stampede");
        if (Unpaid(GodPower.Stampede, 1, out var poor)) return poor;
        var k = new Calamity { Kind = GodPower.Stampede, Floor = 0, Started = TickCount, Until = TickCount + (long)(2.5 * Def.TicksPerDay) };
        // The strongest lead, the rest is swept along.
        for (int i = 0; i < 70 && herd.Count > 0; i++)
        {
            var c = i < 12 ? herd[0] : Rng.Pick(herd);
            herd.Remove(c);
            LeaveBurrow(c);
            k.Members.Add(c);
            // Rage makes them strong for as long as it lasts.
            if (!Marks.Exists(m => m.Who == c))
            {
                double rage = 0.3 * (1 + 0.08 * c.Genes.Growth * (c.Level - 1) + c.Legacy);
                c.Legacy += rage;
                Marks.Add(new GodMark { Who = c, Amount = rage, Until = k.Until });
            }
            Renew(c);
            c.Hp = c.MaxHp;
            c.Log(TickCount, $"Was swept along by the stampede on {Town.Name}");
        }
        Calamities.Add(k);
        GodRecord(Importance.Historic, $"The ground trembles below {Town.Name}. {k.Members.Count} monsters have gone mad with fear and storm up the stairs");
        return Done($"{k.Members.Count} monsters run for {Town.Name}");
    }

    /// <summary>Steps to a tile from everywhere in the town and on the first floor.</summary>
    private int[] StepsTo(int goal)
    {
        var steps = new int[2 * W * FloorHeight];
        Array.Fill(steps, int.MaxValue);
        steps[goal] = 0;
        var open = new Queue<int>();
        open.Enqueue(goal);
        void Reach(int q, int step) { if (q >= 0 && q < steps.Length && !Rock[q] && steps[q] > step) { steps[q] = step; open.Enqueue(q); } }
        while (open.TryDequeue(out int p))
        {
            foreach (var (dx, dy) in Dirs) Reach(p + dy * W + dx, steps[p] + 1);
            if (_link[p] != 0) Reach(_link[p] - 1, steps[p] + 1);
        }
        return steps;
    }

    private void Follow(Creature c, int[] steps)
    {
        int here = c.Y * W + c.X;
        if (here >= steps.Length || steps[here] is int.MaxValue or 0) return;
        var way = new List<int>();
        while (steps[here] > 0 && way.Count < 600)
        {
            int next = here;
            foreach (var (dx, dy) in Dirs) { int q = here + dy * W + dx; if (q >= 0 && q < steps.Length && !Rock[q] && steps[q] < steps[next]) next = q; }
            if (_link[here] != 0 && _link[here] - 1 < steps.Length && steps[_link[here] - 1] < steps[next]) next = _link[here] - 1;
            if (next == here) return;
            way.Add(here = next);
        }
        way.Reverse();
        SetGoal(c, Goal.Travel);
        c.Path = way;
    }

    /// <summary>Drives the monsters and lets the town defend itself. True when it is over.</summary>
    private bool StampedeStep(Calamity k)
    {
        k.Deaths += k.Members.RemoveAll(c => !c.Alive);
        foreach (var c in k.Defenders) if (!c.Alive && c.Hp <= 0 && InTown(c)) k.PeopleLost++;
        k.Defenders.Clear();
        var inside = new List<Creature>();
        HashSet<int> herd = [.. k.Members.Select(c => c.Id)];
        foreach (var c in Creatures)
        {
            if (!c.Alive || !InTown(c)) continue;
            if (!IsMonster(c)) { k.Defenders.Add(c); continue; }
            if (!Invader(c)) continue;
            inside.Add(c);
            if (herd.Add(c.Id)) k.Members.Add(c); // born here, or raised by a necromancer
        }
        if (!k.Retreating && TickCount >= k.Until)
        {
            k.Retreating = true;
            k.Until = TickCount + Def.TicksPerDay;
            Record(Importance.Normal, $"The rage has left the monsters in {Town!.Name}. They turn and run");
        }
        if (k.Retreating)
        {
            k.WayOut ??= StepsTo(StairsTo(StairTiles.Find(t => t / W < FloorHeight)));
            k.Members.RemoveAll(c => !InTown(c));
            foreach (var c in inside)
            {
                if (TickCount >= k.Until) { k.Deaths++; Die(c, $"the guards of {Town!.Name}"); }
                else if (c.EvolvingTo == null && !(c.Goal == Goal.Travel && c.Path is { Count: > 0 })) Follow(c, k.WayOut);
            }
            if (TickCount >= k.Until) k.Members.Clear();
        }
        else
        {
            k.WayIn ??= StepsTo(Enumerable.Range(0, W * FloorHeight).Where(t => !Rock[t]).MinBy(t => Dist(t % W, t / W, W / 2, FloorHeight / 2)));
            k.Members.RemoveAll(c => FloorOf(c.Y) > FirstDungeonFloor || c.EvolvingTo != null && !InTown(c)); // those who got lost
            foreach (var c in k.Members)
            {
                if (c.EvolvingTo != null) continue;
                LeaveBurrow(c);
                if (InTown(c)) Charge(c, k.Defenders, 14);
                else if (!(c.Goal == Goal.Travel && c.Path is { Count: > 0 })) Follow(c, k.WayIn);
            }
        }
        foreach (var c in k.Defenders) Charge(c, inside, c.Person is not { Job: not "" } ? 16 : 2);
        return k.Members.Count == 0;
    }

    /// <summary>Attacks the nearest enemy, or runs to one that is out of sight.</summary>
    private void Charge(Creature c, List<Creature> enemies, int reach)
    {
        if (c.Goal == Goal.Fight && c.Target is { Alive: true } now && Dist(c, now) <= 1) return;
        Creature? enemy = null;
        int near = int.MaxValue;
        foreach (var o in enemies)
        {
            int d = Dist(c, o);
            if (o.Alive && !o.Hidden && d < near) (enemy, near) = (o, d);
        }
        if (enemy == null || !IsMonster(c) && near > reach) return;
        if (near <= reach && CanSee(c.X, c.Y, enemy.X, enemy.Y)) { SetGoal(c, Goal.Fight); c.Target = enemy; return; }
        if (c.Goal == Goal.Travel && c.Path is { Count: > 0 } || !Rng.Chance(0.1)) return;
        if (FindPath(c.X, c.Y, enemy.X, enemy.Y, 6000) is { Count: > 0 } way) { SetGoal(c, Goal.Travel); c.Path = way; }
    }

    // ---- Heroes ----

    public GodAnswer SummonHeroes()
    {
        if (Town == null) return No("Heroes need a town to arrive in");
        if (!Almighty && Heroes.Find(c => c.Alive) is { } here) return No($"{here.FullName} is still here. One party of heroes is enough");
        if (!Content.Species.Exists(s => s.Lineage == "people" && s.Tier == 0) || Content.Classes.Count == 0) return No("There are no people who could become heroes");
        if (Unpaid(GodPower.Heroes, 1, out var poor)) return poor;
        ComeHeroes();
        if (Heroes.Count == 0) return No("Nobody has heard the call");
        LastCreated = Heroes[0];
        return Done($"{string.Join(", ", Heroes.Select(h => h.Name))} walk through the gate of {Town.Name}");
    }

    private void ComeHeroes()
    {
        Heroes.Clear();
        int gate = 0;
        if (Town!.Plan is { } plan) gate = plan.EntryY * W + plan.EntryX; else
        for (int i = 0; i < 400; i++) { gate = RandomOpen(0); if (Surface[gate] != Ground.Wood && (gate % W < 14 || gate % W > W - 15 || gate / W > FloorHeight - 13)) break; }
        int high = Content.Classes.Max(k => k.Tier);
        foreach (var role in new[] { "front", "healer", "back", "front" })
        {
            Creature? c = null;
            for (int i = 0; i < 5 && c == null; i++) c = Arrive(first: true, tier: Math.Min(4, high), role: role);
            if (c == null) continue;
            if (Heroes.Count == 0)
            {
                // The one the songs will be about. The highest calling has one holder at a time.
                var callings = Content.Classes.Where(k => k.Tier == high && c.Person!.Class is { } now && now.Tier < high && (k.Rarity < Rarity.Unique || !Creatures.Exists(o => o.Person?.Class == k))).ToList();
                if (callings.Count > 0) Advance(c, Rng.Pick(callings));
                c.Level = Math.Max(1, c.LevelCap / 4);
                c.Title = "Chosen";
                Renew(c);
                (c.Hp, c.Mp) = (c.MaxHp, c.MaxMp);
            }
            c.Person!.Famous = false; // they stay until it is done
            (c.X, c.Y, c.PrevX, c.PrevY) = (gate % W, gate / W, gate % W, gate / W);
            Note(c);
            Heroes.Add(c);
        }
        if (Heroes.Count == 0) return;
        var party = new Party { Name = $"Heroes of {Heroes[0].Name}", Started = TickCount, Leader = Heroes[0], State = PartyState.Travelling };
        party.Members.AddRange(Heroes);
        party.TargetFloor = Math.Clamp(Math.Max(3, Town!.DeepestKnown + 1), 1, Floors.Count - 1);
        if (DemonLord is { Alive: true } lord)
        {
            party.Quest = Town.Quests.Find(q => q.Wanted == lord && q.TakenBy == null) ?? Bounty(lord);
            party.Quest.TakenBy = party;
            party.TargetFloor = Math.Clamp(FloorNumber(FloorOf(lord.Y)), 1, Floors.Count - 1);
        }
        foreach (var c in Heroes) c.Person!.Party = party;
        Town.Parties.Add(party);
        GodRecord(Importance.Historic, $"{(Heroes.Count == 4 ? "Four" : "A few")} strangers walk into {Town.Name}, and the talking stops. {Heroes[0].FullName} {(DemonLord != null ? "has come for the demon lord" : "asks for the way down")}", Heroes[0]);
    }

    private Quest Bounty(Creature lord)
    {
        var q = new Quest
        {
            Kind = QuestKind.Bounty, Target = lord.Species.Lineage, Wanted = lord, Needed = 1, Floor = FloorNumber(FloorOf(lord.Y)), Rank = 5, Reward = 1500,
            Expires = TickCount + 200L * Def.TicksPerDay, Text = $"Kill {lord.FullName}, {A(lord.Kind.ToLowerInvariant())}, somewhere below",
        };
        Town!.Quests.Add(q);
        return q;
    }

    // ---- Demon lord ----

    /// <summary>One terrible creature of a lineage that lives here. Without an id chance decides which.</summary>
    public GodAnswer AwakenDemonLord(string? speciesId = null)
    {
        if (DemonLord is { Alive: true } old && !Almighty) return No($"{old.FullName} still rules below. There is only one throne");
        var forms = DemonForms();
        if (Almighty && Content.Species.Find(x => x.Id == speciesId && x.Lineage != "people") is { } any && !forms.Contains(any)) forms = [any]; // no limits
        if (forms.Count == 0) return No("No kind that lives here could bear so much power");
        SpeciesDef? s = null;
        if (!string.IsNullOrEmpty(speciesId) && (s = forms.Find(f => f.Id == speciesId)) == null)
            return No($"This one cannot take the throne. Possible: {string.Join(", ", forms.Select(f => f.Name))}");
        if (Unpaid(GodPower.DemonLord, 1, out var poor)) return poor;
        s ??= Rng.Pick(forms);
        // It awakes where the mana of the deepest floor is densest, but not in the lap of the core.
        int floor = Floors.Count - 1, place = RandomOpen(floor);
        bool Close(int t) => Nest[t] || Core != null && Dist(t % W, t / W, Core.X, Core.Y) <= 15;
        for (int i = 0; i < 80; i++)
        {
            int t = RandomOpen(floor);
            if (!Close(t) && (Mana[t] > Mana[place] || Close(place))) place = t;
        }
        var c = Spawn(s, place, special: false);
        c.LifeLog.Clear();
        c.Log(TickCount, "Awoke from a sleep that is older than the dungeon");
        c.Name = InventName(s);
        c.Title = "Demon Lord";
        c.Notable = true;
        c.LifespanTicks = Math.Max(c.LifespanTicks, TickCount - c.BirthTick + 400L * Def.TicksPerDay);
        c.PastLevels = 12 * s.Tier;
        if (!s.Undead) c.CoreSize = 64;
        c.Level = Math.Max(1, c.LevelCap / 2);
        c.Personality.Bravery = 1;
        c.Biomass += 40;
        if (Content.Skills.Find(k => k.Id == "dread_aura") is { } aura) Give(c, aura, SkillSource.Gift, 3);
        c.SkillsChanged();
        (c.Hp, c.Mp, c.Energy) = (c.MaxHp, c.MaxMp, c.MaxEnergy);
        DemonLord = LastCreated = c;
        Show("summon", c.X, c.Y);
        foreach (var o in Creatures) if (o.Notable || o.Person != null) o.Log(TickCount, $"Felt that {c.FullName} has awoken");
        if (Town != null) Bounty(c);
        GodRecord(Importance.Historic, $"A demon lord has awoken on {FloorText(floor)}. {c.FullName}, {A(s.Name.ToLowerInvariant())}, has opened its eyes, and the birds in {Town?.Name ?? "the forest"} have stopped", c);
        return Done($"{c.FullName}, {A(s.Name)} of level {c.Level}, has awoken on {FloorText(floor)}");
    }

    /// <summary>Forms of tier 5 of the lineages that live here. If none reaches so high, those just below.</summary>
    public List<SpeciesDef> DemonForms()
    {
        var here = Creatures.Where(c => c.Alive).Select(c => c.Species.Lineage).ToHashSet();
        var all = Content.Species.Where(s => s.Lineage != "people" && s.Pattern == null && s.Origin == "" && s.Colony == null && s.Caste == "" && s.Tier >= 3 && here.Contains(s.Lineage)).ToList();
        return all.Exists(s => s.Tier >= 4) ? all.Where(s => s.Tier >= 4).ToList() : all;
    }
}
