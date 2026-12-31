using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace IsekaiSim;

public sealed record ModInfo(string Id, string Name, string Version, string Folder);

/// <summary>
/// All game content. Loaded from data/ first, then from each mod in order.
/// An entry with a new id is added. An entry with an existing id changes only the fields it names.
/// A mistake in a mod is reported and that file is skipped; the rest still loads.
/// </summary>
public sealed partial class Content
{
    public List<SpeciesDef> Species { get; } = [];
    public List<SkillDef> Skills { get; } = [];
    public List<EvolutionDef> Evolutions { get; } = [];
    public List<BloodlineDef> Bloodlines { get; } = [];
    public List<PartDef> Parts { get; } = [];
    public List<ItemDef> Items { get; } = [];
    public List<TrapDef> Traps { get; } = [];
    public List<ManaDef> ManaKinds { get; } = [];
    public List<BiomeDef> Biomes { get; } = [];
    public List<PlaceDef> Places { get; } = [];
    public List<LoreDef> Lore { get; } = [];
    public List<LawDef> Laws { get; } = [];
    public List<CreedDef> Creeds { get; } = [];
    public List<TownLawDef> TownLaws { get; } = [];
    public List<ProgrammeDef> Programmes { get; } = [];
    public List<OfficeDef> Offices { get; } = [];
    public List<HappeningDef> Happenings { get; } = [];
    public List<RivalryDef> Rivalries { get; } = [];
    public List<TruthDef> Truths { get; } = [];
    public List<DecreeDef> Decrees { get; } = [];
    public List<CardDef> Cards { get; } = [];
    public List<MoodDef> Moods { get; } = [];
    public List<TradeDef> Trades { get; } = [];
    public List<ProvisionDef> Provisions { get; } = [];
    public List<ConceptDef> Concepts { get; } = [];
    public List<MaterialDef> Materials { get; } = [];
    public List<EnchantmentDef> Enchantments { get; } = [];
    public List<ClassDef> Classes { get; } = [];
    public List<JobDef> Jobs { get; } = [];
    public List<BuildingDef> Buildings { get; } = [];
    internal List<SpeciesDef> Forming = [];
    internal List<SkillDef> Learnable = [], Merges = [], Gifts = [];
    private SkillDef[]?[] _learnableBy = [], _mergesBy = [];

    /// <summary>The same as Learnable and Merges, in the same order, but only what a body can use. Asked for thousands of times a second.</summary>
    internal SkillDef[] LearnableFor(SpeciesDef s) => For(ref _learnableBy, Learnable, s);
    internal SkillDef[] MergesFor(SpeciesDef s) => For(ref _mergesBy, Merges, s);
    private SkillDef[] For(ref SkillDef[]?[] by, List<SkillDef> all, SpeciesDef s)
    {
        if (by.Length != Species.Count) by = new SkillDef[Species.Count][];
        return by[s.Index] ??= all.Where(d => d.Allowed[s.Index]).ToArray();
    }
    /// <summary>Lineages in loading order, each with its members. The first member gives name and colour.</summary>
    public List<(string Id, List<SpeciesDef> Members)> Lineages { get; } = [];
    public Dictionary<string, NameListDef> Names { get; } = [];
    public Dictionary<string, WorldDef> Worlds { get; } = [];
    public List<ModInfo> Mods { get; } = [];
    public List<string> Problems { get; } = [];

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseLower, allowIntegerValues: false) },
    };
    private static readonly JsonDocumentOptions DocOptions = new()
    { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };

    private sealed class ModFile
    {
        public string Id { get; init; } = "";
        public string Name { get; init; } = "";
        public string Version { get; init; } = "1.0";
        public string Author { get; init; } = "";
        public string Description { get; init; } = "";
        public bool Enabled { get; init; } = true;
        /// <summary>Lower numbers load first. Later mods win.</summary>
        public int Order { get; init; } = 100;
    }

    public static Content Load(string dataDir, string? modsDir = null)
    {
        var c = new Content();
        var species = new Table<SpeciesDef>();
        var skills = new Table<SkillDef>();
        var evolutions = new Table<EvolutionDef>();
        var bloodlines = new Table<BloodlineDef>();
        var parts = new Table<PartDef>();
        var items = new Table<ItemDef>();
        var traps = new Table<TrapDef>();
        var biomes = new Table<BiomeDef>();
        var places = new Table<PlaceDef>();
        var lore = new Table<LoreDef>();
        var laws = new Table<LawDef>();
        var creeds = new Table<CreedDef>();
        var (townLaws, programmes, offices, happenings, rivalries) = (new Table<TownLawDef>(), new Table<ProgrammeDef>(), new Table<OfficeDef>(), new Table<HappeningDef>(), new Table<RivalryDef>());
        var truths = new Table<TruthDef>();
        var decrees = new Table<DecreeDef>();
        var cards = new Table<CardDef>();
        var moods = new Table<MoodDef>();
        var trades = new Table<TradeDef>();
        var patterns = new Table<PatternDef>();
        var components = new Table<ComponentDef>();
        var provisions = new Table<ProvisionDef>();
        var concepts = new Table<ConceptDef>();
        var mana = new Table<ManaDef>();
        var materials = new Table<MaterialDef>();
        var enchantments = new Table<EnchantmentDef>();
        var classes = new Table<ClassDef>();
        var jobs = new Table<JobDef>();
        var buildings = new Table<BuildingDef>();
        var names = new Table<NameListDef>();
        var worlds = new Table<WorldDef>();

        void LoadFolder(string dir, string source)
        {
            species.Load(Path.Combine(dir, "species"), source, c.Problems);
            skills.Load(Path.Combine(dir, "skills"), source, c.Problems);
            evolutions.Load(Path.Combine(dir, "evolutions"), source, c.Problems);
            bloodlines.Load(Path.Combine(dir, "bloodlines"), source, c.Problems);
            parts.Load(Path.Combine(dir, "parts"), source, c.Problems);
            items.Load(Path.Combine(dir, "items"), source, c.Problems);
            concepts.Load(Path.Combine(dir, "concepts"), source, c.Problems);
            biomes.Load(Path.Combine(dir, "biomes"), source, c.Problems);
            places.Load(Path.Combine(dir, "places"), source, c.Problems);
            moods.Load(Path.Combine(dir, "moods"), source, c.Problems);
            trades.Load(Path.Combine(dir, "trades"), source, c.Problems);
            patterns.Load(Path.Combine(dir, "patterns"), source, c.Problems);
            components.Load(Path.Combine(dir, "components"), source, c.Problems);
            provisions.Load(Path.Combine(dir, "provisions"), source, c.Problems);
            lore.Load(Path.Combine(dir, "lore"), source, c.Problems);
            laws.Load(Path.Combine(dir, "laws"), source, c.Problems);
            cards.Load(Path.Combine(dir, "cards"), source, c.Problems);
            decrees.Load(Path.Combine(dir, "decrees"), source, c.Problems);
            truths.Load(Path.Combine(dir, "truths"), source, c.Problems);
            creeds.Load(Path.Combine(dir, "creeds"), source, c.Problems);
            townLaws.Load(Path.Combine(dir, "city", "laws"), source, c.Problems);
            programmes.Load(Path.Combine(dir, "city", "programmes"), source, c.Problems);
            offices.Load(Path.Combine(dir, "city", "offices"), source, c.Problems);
            happenings.Load(Path.Combine(dir, "city", "happenings"), source, c.Problems);
            rivalries.Load(Path.Combine(dir, "rivalries"), source, c.Problems);
            traps.Load(Path.Combine(dir, "traps"), source, c.Problems);
            mana.Load(Path.Combine(dir, "mana"), source, c.Problems);
            materials.Load(Path.Combine(dir, "materials"), source, c.Problems);
            enchantments.Load(Path.Combine(dir, "enchantments"), source, c.Problems);
            classes.Load(Path.Combine(dir, "classes"), source, c.Problems);
            jobs.Load(Path.Combine(dir, "jobs"), source, c.Problems);
            buildings.Load(Path.Combine(dir, "buildings"), source, c.Problems);
            names.Load(Path.Combine(dir, "names"), source, c.Problems);
            worlds.Load(Path.Combine(dir, "worlds"), source, c.Problems);
        }

        LoadFolder(dataDir, "base game");
        foreach (var (mod, dir) in FindMods(modsDir, c.Problems))
        {
            LoadFolder(dir, $"mod '{mod.Id}'");
            c.Mods.Add(new ModInfo(mod.Id, mod.Name, mod.Version, dir));
        }

        MakeUndead(species, c.Problems);
        c.Species.AddRange(species.Values);
        c.Skills.AddRange(skills.Values);
        c.Evolutions.AddRange(evolutions.Values);
        c.Bloodlines.AddRange(bloodlines.Values);
        c.Parts.AddRange(parts.Values);
        c.Items.AddRange(items.Values);
        c.Patterns.AddRange(patterns.Values);
        c.Components.AddRange(components.Values);
        c.CombineParts();
        c.Traps.AddRange(traps.Values);
        c.Biomes.AddRange(biomes.Values);
        c.Places.AddRange(places.Values);
        c.Lore.AddRange(lore.Values);
        c.Laws.AddRange(laws.Values);
        c.Creeds.AddRange(creeds.Values);
        c.TownLaws.AddRange(townLaws.Values);
        c.Programmes.AddRange(programmes.Values);
        c.Offices.AddRange(offices.Values);
        c.Happenings.AddRange(happenings.Values);
        c.Rivalries.AddRange(rivalries.Values);
        c.Truths.AddRange(truths.Values);
        c.Decrees.AddRange(decrees.Values);
        c.Cards.AddRange(cards.Values);
        c.Moods.AddRange(moods.Values);
        c.Trades.AddRange(trades.Values);
        c.Provisions.AddRange(provisions.Values);
        c.Concepts.AddRange(concepts.Values);
        c.ManaKinds.AddRange(mana.Values);
        c.Materials.AddRange(materials.Values);
        c.Enchantments.AddRange(enchantments.Values);
        c.Classes.AddRange(classes.Values);
        c.Jobs.AddRange(jobs.Values);
        c.Buildings.AddRange(buildings.Values);
        foreach (var n in names.Values) c.Names[n.Id] = n;
        foreach (var w in worlds.Values) c.Worlds[w.Id] = w;
        c.Link();
        return c;
    }

    /// <summary>
    /// Undead stay what they were: every species that can rise gets a version of each undead pattern.
    /// A species that is written down under the same id, for example "rat_zombie", is kept as it is.
    /// </summary>
    private static void MakeUndead(Table<SpeciesDef> species, List<string> problems)
    {
        var all = species.Values.ToList();
        foreach (var pattern in all.Where(s => s.Pattern != null))
            foreach (var living in all.Where(s => s.CanRise && !s.Undead && s.Pattern == null))
            {
                var p = pattern.Pattern!;
                var a = living.Attributes;
                static JsonNode N(double v) => JsonValue.Create(Math.Round(v, 2));
                try
                {
                    species.AddMissing(new JsonObject
                    {
                        ["id"] = $"{living.Id}_{pattern.Id}", ["copy_from"] = pattern.Id, ["name"] = string.Format(p.Name, living.Name), ["pattern"] = null,
                        ["origin"] = living.Id, ["made_from"] = pattern.Id, ["symbol"] = living.Symbol, ["tier"] = living.Tier, ["level_cap"] = living.LevelCap,
                        ["uses_items"] = living.UsesItems && p.KeepsItems, ["name_list"] = living.NameList, ["slayer_title"] = pattern.SlayerTitle,
                        ["description"] = $"{pattern.Description} In life it was a {living.Name.ToLowerInvariant()}.",
                        ["attributes"] = new JsonObject
                        {
                            ["strength"] = N(a.Strength * p.Strength), ["endurance"] = N(a.Endurance * p.Endurance), ["agility"] = N(a.Agility * p.Agility),
                            ["magic"] = N(a.Magic * p.Magic), ["mind"] = N(Math.Max(1, a.Mind * p.Mind)), ["spirit"] = N(a.Spirit * p.Spirit),
                        },
                        ["speed"] = N(living.Speed * p.Speed), ["sight"] = Math.Max(6, living.Sight - 1), ["max_energy"] = N(Math.Max(40, living.MaxEnergy * 0.8)),
                    });
                }
                catch (JsonException e) { problems.Add($"undead version of '{living.Id}': {e.Message}"); }
            }
    }

    private static List<(ModFile, string)> FindMods(string? modsDir, List<string> problems)
    {
        var found = new List<(ModFile, string)>();
        if (modsDir == null || !Directory.Exists(modsDir)) return found;
        foreach (var dir in Directory.GetDirectories(modsDir))
        {
            var file = Path.Combine(dir, "mod.json");
            if (!File.Exists(file)) continue;
            try
            {
                var m = JsonSerializer.Deserialize<ModFile>(File.ReadAllText(file), Options)!;
                if (m.Id == "") throw new JsonException("\"id\" is missing");
                if (m.Enabled) found.Add((m, dir));
            }
            catch (Exception e) when (e is JsonException or IOException)
            { problems.Add($"{file}: {e.Message}"); }
        }
        found.Sort((a, b) => a.Item1.Order != b.Item1.Order
            ? a.Item1.Order.CompareTo(b.Item1.Order)
            : string.CompareOrdinal(a.Item1.Id, b.Item1.Id));
        return found;
    }

    /// <summary>Resolves references between entries, such as prey ids.</summary>
    private void Link()
    {
        int n = Species.Count;
        for (int i = 0; i < n; i++)
        {
            Species[i].Index = i;
            if (Species[i].Lineage == "") Species[i].Lineage = Species[i].Id;
            Species[i].Hunts = new bool[n];
            Species[i].PreyValue = new double[n];
            Species[i].Foe = new bool[n];
        }
        foreach (var s in Species)
        {
            int at = Lineages.FindIndex(l => l.Id == s.Lineage);
            if (at < 0) { at = Lineages.Count; Lineages.Add((s.Lineage, [])); }
            Lineages[at].Members.Add(s);
            s.LineageIndex = at;
        }
        foreach (var def in Skills)
        {
            def.Allowed = Species.Select(s => Matches(s, def.OnlyFor)).ToArray();
            Check(def.OnlyFor, $"skill '{def.Id}'");
            if (def.Active is { } act)
            {
                Check(act.Tames, $"skill '{def.Id}'");
                foreach (var id in act.Summons) if (!Species.Exists(s => s.Id == id)) Problems.Add($"skill '{def.Id}': unknown species '{id}'");
            }
            if (def.AdvancesTo != "") def.Next = Skill(def.AdvancesTo, $"skill '{def.Id}'");
            foreach (var id in def.MergedFrom.Keys) Skill(id, $"skill '{def.Id}'");
            if (def.Learn != null) foreach (var id in def.Learn.Requires.Keys) Skill(id, $"skill '{def.Id}'");
        }
        // What a skill has grown out of, through every merge and advancement before.
        for (bool more = true; more;)
        {
            more = false;
            foreach (var def in Skills)
            {
                int before = def.Outgrown.Count;
                foreach (var old in Skills.Where(o => o.Next == def || def.MergedFrom.ContainsKey(o.Id))) { def.Outgrown.Add(old.Id); def.Outgrown.UnionWith(old.Outgrown); }
                more |= def.Outgrown.Count > before;
            }
        }
        void Material(IEnumerable<string> ids, string user)
        {
            foreach (var id in ids) if (!Materials.Exists(m => m.Id == id)) Problems.Add($"{user}: unknown material '{id}'");
        }
        foreach (var i in Items)
        {
            if (i.CraftedWith != "") Skill(i.CraftedWith, $"item '{i.Id}'");
            Material(i.Recipe.Keys, $"item '{i.Id}'");
        }
        foreach (var k in Classes)
        {
            foreach (var id in k.Skills) Skill(id, $"class '{k.Id}'");
            foreach (var id in k.StartItems) if (!Items.Exists(i => i.Id == id)) Problems.Add($"class '{k.Id}': unknown item '{id}'");
            foreach (var id in k.NeedsSkills.Keys) Skill(id, $"class '{k.Id}'");
            if (k.Attuned is not ("" or "any") && !ManaKinds.Exists(m => m.Id == k.Attuned)) Problems.Add($"class '{k.Id}': unknown mana '{k.Attuned}'");
            foreach (var id in k.From)
            {
                if (Classes.Find(o => o.Id == id) is not { } old) { Problems.Add($"class '{k.Id}': unknown class '{id}'"); continue; }
                if (old.Tier < k.Tier) old.Options.Add(k); else Problems.Add($"class '{k.Id}': its tier must be higher than that of '{id}'");
            }
        }
        foreach (var s in Species) Material(s.Drops.Keys, $"species '{s.Id}'");
        foreach (var j in Jobs)
        {
            j.Hours = Enumerable.Repeat("home", 24).ToArray();
            foreach (var (hour, place) in j.Day.Select(d => (Hour: int.TryParse(d.Key, out int h) && h is >= 0 and < 24 ? h : -1, d.Value)).OrderBy(d => d.Hour))
                if (hour < 0) Problems.Add($"job '{j.Id}': the hours of the day go from 0 to 23"); else Array.Fill(j.Hours, place, hour, 24 - hour);
        }
        foreach (var p in Programmes) foreach (var id in p.Wants.Keys) if (!TownLaws.Exists(l => l.Id == id)) Problems.Add($"programme '{p.Id}': unknown law '{id}'");
        foreach (var r in Rivalries) foreach (var id in new[] { r.Old, r.Young }) if (!Buildings.Exists(b => b.Id == id)) Problems.Add($"rivalry '{r.Id}': unknown building '{id}'");
        foreach (var b in Buildings)
        {
            foreach (var id in b.Classes) if (!Classes.Exists(k => k.Id == id)) Problems.Add($"building '{b.Id}': unknown class '{id}'");
            foreach (var id in b.Teaches) if (!Skills.Exists(s => s.Id == id)) Problems.Add($"building '{b.Id}': unknown skill '{id}'");
            if (b.Trade != "" && !Trades.Exists(x => x.Id == b.Trade)) Problems.Add($"building '{b.Id}': unknown trade '{b.Trade}'");
            if (b.Job != "" && !Jobs.Exists(j => j.Id == b.Job)) Problems.Add($"building '{b.Id}': unknown job '{b.Job}'");
            if (b.Sizes.Count == 0 || b.Sizes.Exists(z => z.Count != 2 || z[0] is < 4 or > 10 || z[1] is < 4 or > 6)) { Problems.Add($"building '{b.Id}': every size needs a width of 4 to 10 and a depth of 4 to 6"); b.Sizes.Clear(); b.Sizes.Add([5, 4]); }
        }
        for (int i = 0; i < ManaKinds.Count; i++)
        {
            ManaKinds[i].Index = i;
            if (ManaKinds[i].Skill != "") ManaKinds[i].SkillDef = Skill(ManaKinds[i].Skill, $"mana '{ManaKinds[i].Id}'");
        }
        foreach (var w in Worlds.Values)
            foreach (var id in w.ManaKinds.Keys.Concat(w.Floors.Concat(w.DeeperFloors).SelectMany(f => f.ManaKinds?.Keys.ToList() ?? [])))
                if (id != "pure" && !ManaKinds.Exists(m => m.Id == id)) Problems.Add($"world '{w.Id}': unknown mana '{id}'");
        // Species may say for themselves where they live, so that a new one needs only its own file.
        var places = Worlds.Values.SelectMany(w => w.Floors.Concat(w.DeeperFloors)).ToList();
        foreach (var s in Species.Where(s => s.MadeFrom == ""))
        {
            foreach (var id in s.LivesIn) if (!Biomes.Exists(b => b.Id == id)) Problems.Add($"species '{s.Id}': unknown biome '{id}'");
            foreach (var (floor, count) in s.StartsOn)
            {
                var here = places.Where(f => f.Name == floor).ToList();
                if (here.Count == 0) Problems.Add($"species '{s.Id}': no world has a floor called '{floor}'");
                foreach (var f in here) f.StartCounts[s.Id] = count;
            }
        }
        for (int i = 0; i < Concepts.Count; i++)
        {
            Concepts[i].Number = i;
            foreach (var id in Concepts[i].Skills) if (!Skills.Exists(s => s.Id == id)) Problems.Add($"concept '{Concepts[i].Id}': unknown skill '{id}'");
        }
        for (int i = 0; i < Biomes.Count; i++)
        {
            var b = Biomes[i];
            b.Number = i;
            b.HomeOf = Species.Select(s => b.Home.Contains(s.Lineage) || b.Home.Contains(s.Family) || b.Home.Contains(s.Id) || s.Undead && b.Home.Contains("undead") || s.LivesIn.Contains(b.Id)).ToArray();
        }
        foreach (var p in Places)
        {
            foreach (var id in p.Guards.Concat(p.Calls)) if (!Species.Exists(s => s.Id == id)) Problems.Add($"place '{p.Id}': unknown species '{id}'");
            foreach (var id in p.Biomes) if (!Biomes.Exists(b => b.Id == id)) Problems.Add($"place '{p.Id}': unknown biome '{id}'");
            if (p.ManaKind != "" && !ManaKinds.Exists(m => m.Id == p.ManaKind)) Problems.Add($"place '{p.Id}': unknown mana '{p.ManaKind}'");
            if (p.Width < 3 || p.Height < 3 || p.Width > 30 || p.Height > 24) Problems.Add($"place '{p.Id}': width must be 3 to 30 and height 3 to 24");
        }
        foreach (var d in Components) if (!Materials.Exists(m => m.Id == d.Material)) Problems.Add($"component '{d.Id}': unknown material '{d.Material}'");
        foreach (var p in Provisions)
        {
            if (!Trades.Exists(t => t.Id == p.Trade)) Problems.Add($"provision '{p.Id}': unknown trade '{p.Trade}'");
            foreach (var id in p.Recipe.Keys) if (!Materials.Exists(m => m.Id == id)) Problems.Add($"provision '{p.Id}': unknown material '{id}'");
        }
        foreach (var t in Trades)
        {
            if (t.Ranks.Count == 0) Problems.Add($"trade '{t.Id}' has no ranks");
            foreach (var id in t.LikesClasses) if (!Classes.Exists(k => k.Id == id)) Problems.Add($"trade '{t.Id}': unknown class '{id}'");
        }
        foreach (var m in Moods)
        {
            foreach (var id in m.Biomes) if (!Biomes.Exists(b => b.Id == id)) Problems.Add($"mood '{m.Id}': unknown biome '{id}'");
            m.Likes = Species.Select(s => m.LikedBy.Contains(s.Lineage) || m.LikedBy.Contains(s.Family) || m.LikedBy.Contains(s.Id) || s.Undead && m.LikedBy.Contains("undead")).ToArray();
        }
        foreach (var w in Worlds.Values)
            foreach (var id in w.PlaceTastes.Keys) if (!Places.Exists(p => p.Id == id)) Problems.Add($"world '{w.Id}': unknown place '{id}'");
        foreach (var w in Worlds.Values)
            foreach (var id in w.Biomes.Concat(w.Floors.Concat(w.DeeperFloors).SelectMany(f => f.Biomes)))
                if (!Biomes.Exists(b => b.Id == id)) Problems.Add($"world '{w.Id}': unknown biome '{id}'");
        Forming = Species.Where(s => s.Forms != null).ToList();
        foreach (var s in Forming)
            if (s.Forms!.Mana is not ("" or "any") && !ManaKinds.Exists(m => m.Id == s.Forms.Mana)) Problems.Add($"species '{s.Id}': unknown mana '{s.Forms.Mana}'");
        Learnable = Skills.Where(s => s.Learn != null).ToList();
        Merges = Skills.Where(s => s.MergedFrom.Count > 0).ToList();
        Gifts = Skills.Where(s => s.Gift).ToList();
        foreach (var p in Parts) Check(p.OnlyFor, $"body part '{p.Id}'");
        foreach (var e in Evolutions)
        {
            var from = e.From != "" ? e.FromAny.Append(e.From).ToList() : e.FromAny;
            foreach (var id in from) if (!Species.Exists(s => s.Id == id)) Problems.Add($"evolution '{e.Id}': unknown species '{id}'");
            e.Sources = Species.Where(s => from.Contains(s.Id) || s.MadeFrom != "" && from.Contains(s.MadeFrom)).ToList();
            Check(e.Origin, $"evolution '{e.Id}'");
            e.Target = Species.Find(s => s.Id == e.To);
            if (e.Target == null) Problems.Add($"evolution '{e.Id}': unknown species '{e.To}'");
            foreach (var id in e.Skills.Keys.Concat(e.Grants)) Skill(id, $"evolution '{e.Id}'");
            foreach (var id in e.Parts.Keys) if (!Parts.Exists(p => p.Id == id)) Problems.Add($"evolution '{e.Id}': unknown body part '{id}'");
            if (e.Mutation != "" && !Parts.Exists(p => p.Mutations.Exists(m => m.Id == e.Mutation))) Problems.Add($"evolution '{e.Id}': unknown mutation '{e.Mutation}'");
            if (e.Attuned is not ("" or "any") && !ManaKinds.Exists(m => m.Id == e.Attuned)) Problems.Add($"evolution '{e.Id}': unknown mana '{e.Attuned}'");
            if (e.Biome != "" && (e.BiomeNumber = Biomes.FindIndex(b => b.Id == e.Biome)) < 0) Problems.Add($"evolution '{e.Id}': unknown biome '{e.Biome}'");
            e.Sideways = e.Target != null && e.Sources.Count > 0 && e.Sources.TrueForAll(s => !s.Undead && s.Tier >= e.Target.Tier);
            if (e.Target != null) foreach (var s in e.Sources) s.Evolutions.Add(e);
        }
        foreach (var b in Bloodlines)
        {
            Check(b.OnlyFor, $"bloodline '{b.Id}'");
            foreach (var stage in b.Stages) stage.Def = Skill(stage.Skill, $"bloodline '{b.Id}'");
        }
        foreach (var s in Species)
        {
            var living = Species.Find(o => o.Id == s.Origin);
            s.BodyFamilies = living != null ? [s.Family, living.Family] : [s.Family];
            s.Parts.AddRange(Parts.Where(p => p.Families.Exists(f => s.BodyFamilies.Contains(f)) && (Matches(s, p.OnlyFor) || p.OnlyFor.Contains(s.MadeFrom) || living != null && Matches(living, p.OnlyFor))));
            s.Child = Species.Find(o => o.Id == s.Offspring) ?? s;
            if (s.Offspring != "" && s.Child.Id != s.Offspring) Problems.Add($"species '{s.Id}': unknown offspring '{s.Offspring}'");
            foreach (var id in s.Skills)
                if (Skill(id, $"species '{s.Id}'") is { } def) s.SkillDefs.Add(def);
            Check(s.Enemies, $"species '{s.Id}'");
            foreach (var foe in Species)
            {
                if (s.Enemies.Count == 0 || !Matches(foe, s.Enemies)) continue;
                s.Foe[foe.Index] = s.Hunts[foe.Index] = true;
                s.PreyValue[foe.Index] = 0.5;
            }
            // Lineages first, so that an entry for a single species can override its lineage.
            Check(s.Diet.Prey.Keys, $"species '{s.Id}'");
            Check(s.HuntedBy.Keys, $"species '{s.Id}'");
            // From the general to the special: family, lineage, single species.
            foreach (int step in new[] { 0, 1, 2 })
            {
                foreach (var prey in Species)
                    foreach (var (hunter, value) in prey.HuntedBy)
                        if (Fits(s, hunter, step) && prey.LineageIndex != s.LineageIndex) (s.Hunts[prey.Index], s.PreyValue[prey.Index]) = (value > 0, value);
                foreach (var (preyId, value) in s.Diet.Prey)
                    foreach (var prey in Species)
                        if (Fits(prey, preyId, step) && (step > 0 || prey.LineageIndex != s.LineageIndex)) (s.Hunts[prey.Index], s.PreyValue[prey.Index]) = (value > 0, value);
            }
            foreach (var other in Species) if (s.Untouchable || other.Untouchable) (s.Hunts[other.Index], s.PreyValue[other.Index]) = (false, 0);
            static bool Fits(SpeciesDef o, string id, int step) => step switch { 0 => o.Family == id && o.Lineage != id, 1 => o.Lineage == id && o.Id != id, _ => o.Id == id };
            if (!Names.ContainsKey(s.NameList))
                Problems.Add($"species '{s.Id}': unknown name list '{s.NameList}'");
        }
        foreach (var s in Species)
            s.Regards = Species.Select(o => (byte)((s.Foe[o.Index] ? 2 : 0) | (o.Hunts[s.Index] ? 4 : 0) | (s.Hunts[o.Index] ? 8 : 0))).ToArray();
    }

    private SkillDef? Skill(string id, string user)
    {
        var def = Skills.Find(s => s.Id == id);
        if (def == null) Problems.Add($"{user}: unknown skill '{id}'");
        return def;
    }

    private void Check(IEnumerable<string> speciesOrLineages, string user)
    {
        foreach (var id in speciesOrLineages)
            if (!Species.Exists(s => s.Id == id || s.Lineage == id || s.Family == id)) Problems.Add($"{user}: unknown species '{id}' ignored");
    }

    public static bool Matches(SpeciesDef s, List<string> onlyFor) => onlyFor.Count == 0 || onlyFor.Contains(s.Id) || onlyFor.Contains(s.Lineage);

    private sealed class Table<T> where T : class
    {
        private readonly List<string> _order = [];
        private readonly Dictionary<string, (JsonObject Json, T Value)> _rows = [];
        public IEnumerable<T> Values => _order.Select(id => _rows[id].Value);

        public void Load(string dir, string source, List<string> problems)
        {
            if (!Directory.Exists(dir)) return;
            var files = Directory.GetFiles(dir, "*.json");
            Array.Sort(files, string.CompareOrdinal);
            foreach (var file in files)
            {
                try
                {
                    var root = JsonNode.Parse(File.ReadAllText(file), null, DocOptions);
                    // A file holds one entry, or a list of entries.
                    var entries = root is JsonArray list ? list.ToList() : [root];
                    foreach (var e in entries)
                        Add(e as JsonObject ?? throw new JsonException("expected an object { ... }"));
                }
                catch (Exception e) when (e is JsonException or IOException or InvalidOperationException or FormatException)
                { problems.Add($"{source}, {Path.GetFileName(file)}: {e.Message}"); }
            }
        }

        public void AddMissing(JsonObject entry) { if (!_rows.ContainsKey((string)entry["id"]!)) Add(entry); }

        private void Add(JsonObject entry)
        {
            string id = (string?)entry["id"] ?? throw new JsonException("\"id\" is missing");
            bool exists = _rows.TryGetValue(id, out var row);
            var merged = exists ? (JsonObject)row.Json.DeepClone() : [];
            // "copy_from" starts a new entry as a copy of an existing one.
            if (!exists && (string?)entry["copy_from"] is { } source)
            {
                if (!_rows.TryGetValue(source, out var original)) throw new JsonException($"copy_from: '{source}' is unknown or loaded later");
                merged = (JsonObject)original.Json.DeepClone();
                merged.Remove("start_count");
                merged.Remove("starts_on");
            }
            Merge(merged, entry);
            merged.Remove("copy_from");
            var value = merged.Deserialize<T>(Options)!; // throws before anything is stored
            _rows[id] = (merged, value);
            if (!exists) _order.Add(id);
        }

        private static void Merge(JsonObject into, JsonObject from)
        {
            foreach (var (key, value) in from)
            {
                if (value is JsonObject child && into[key] is JsonObject target) Merge(target, child);
                else into[key] = value?.DeepClone();
            }
        }
    }
}
