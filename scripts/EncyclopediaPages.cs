using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Godot;
using IsekaiSim;
using Words = IsekaiDungeon.EncyclopediaWords;

namespace IsekaiDungeon;

/// <summary>The right side of the encyclopedia: one page for every thing.</summary>
public partial class Encyclopedia
{
    /// <summary>One demand on the way to a new form or class. Have and Amount are the same unit; a flag is simply met or not.</summary>
    private sealed record Need(string Text, Func<Creature, double> Have, Func<Creature, double> Amount, bool Flag = false, bool Given = false)
    {
        public double Share(Creature c) => Amount(c) is var a && a <= 0 ? 1 : Math.Clamp(Have(c) / a, 0, 1);
    }

    /// <summary>What was decided at birth is not progress, so it does not count.</summary>
    private static double Share(List<Need> needs, Creature c) => needs.Where(n => !n.Given).Select(n => n.Share(c)).DefaultIfEmpty(1).Average();

    // ------------------------------------------------------------ links and names

    private static string Safe(string s) => s.Replace("[", "[lb]");
    private static string Link(string key, string text) => $"[url={key}][color={LinkColor}]{Safe(text)}[/color][/url]";
    private string SkillLink(string id) => Link($"skill:{id}", FindSkill(id)?.Name ?? id);
    private string SpeciesLink(SpeciesDef s) => Link($"species:{s.Id}", s.Name);
    private string PartName(string id) => C.Parts.Find(p => p.Id == id)?.Name ?? id;
    private string ManaName(string id) => C.ManaKinds.Find(m => m.Id == id)?.Name.ToLowerInvariant() ?? id;

    /// <summary>For an id that can be a lineage or a single species.</summary>
    private string GroupName(string id)
    {
        if (C.Lineages.Exists(l => l.Id == id)) return Words.Plural(Words.Plain(id));
        return Words.Plural((FindSpecies(id)?.Name ?? Words.Plain(id)).ToLowerInvariant());
    }
    private string GroupLink(string id) => FindSpecies(id) is { } s && !C.Lineages.Exists(l => l.Id == id) ? Link($"species:{s.Id}", GroupName(id))
        : C.Lineages.Exists(l => l.Id == id) ? Link($"lineage:{id}", GroupName(id)) : Safe(GroupName(id));

    // ------------------------------------------------------------ building blocks

    private RichTextLabel Write(Control to, string bbcode, int size = 15)
    {
        var t = new RichTextLabel { BbcodeEnabled = true, FitContent = true, ScrollActive = false, FocusMode = FocusModeEnum.None, MetaUnderlined = false, SizeFlagsHorizontal = SizeFlags.ExpandFill, AutowrapMode = TextServer.AutowrapMode.WordSmart };
        t.AddThemeFontSizeOverride("normal_font_size", size);
        t.AddThemeFontSizeOverride("bold_font_size", size + 1);
        t.AddThemeConstantOverride("line_separation", 4);
        t.AddThemeColorOverride("default_color", Color.FromString(Bright, Colors.White));
        t.MetaClicked += meta => { string key = meta.AsString(); if (key.StartsWith("guess:")) { Callable.From(() => SayAloud(key)).CallDeferred(); return; } if (int.TryParse(key, out _)) { Close(); Main.Follow(key); return; } if (key.StartsWith("site:") || key.StartsWith("floor:")) { Close(); Main.Follow(key); return; } Callable.From(() => Go(key)).CallDeferred(); }; // this page is gone afterwards
        t.Text = bbcode;
        to.AddChild(t);
        return t;
    }

    private void Heading(string text)
    {
        _page.AddChild(new Control { CustomMinimumSize = new Vector2(0, 3) });
        _page.AddChild(MakeLabel(text, 17, Gold));
    }

    /// <summary>Lines such as "Speed  3.2 tiles per second". Empty ones are left out.</summary>
    private void Facts(params (string Name, string Value)[] facts)
    {
        string text = string.Join('\n', facts.Where(f => f.Value != "").Select(f => $"[color={Dim}]{f.Name}[/color]  {f.Value}"));
        if (text != "") Write(_page, text);
    }

    private void Section(string title, string bbcode)
    {
        if (bbcode == "") return;
        Heading(title);
        Write(_page, bbcode);
    }

    private static string Points(IEnumerable<string> lines) => string.Join('\n', lines.Where(l => l != "").Select(l => $"[color={Dim}]•[/color] {l}"));

    private VBoxContainer Title(string name, string below, string description, string color = "#ffffff", string? pictureKey = null, string letter = "", string letterColor = "#ffffff")
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 14);
        if (pictureKey != null)
        {
            var pictures = PicturesOf(pictureKey);
            if (letter != "" || pictures.Length > 0)
                row.AddChild(new EncyclopediaPicture { Pictures = pictures, Letter = letter, Color = Color.FromString(letterColor, Colors.White), CustomMinimumSize = new Vector2(112, 112), SizeFlagsVertical = SizeFlags.ShrinkBegin });
        }
        var box = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        box.AddThemeConstantOverride("separation", 3);
        var title = MakeLabel(name, 24, color);
        title.AddThemeFontOverride("font", Ui.SerifBold);
        title.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        box.AddChild(title);
        if (below != "") Write(box, $"[color={Dim}]{below}[/color]", 14);
        row.AddChild(box);
        _page.AddChild(row);
        if (description != "") Write(_page, $"[color=#c9ccd8]{Safe(description)}[/color]");
        return box;
    }

    /// <summary>A path to another form, with everything it asks for. For the selected creature it shows how far it is.</summary>
    private void PathCard(string title, string pictureKey, string letter, string color, List<Need> needs, string note, Creature? who)
    {
        var card = new PanelContainer { MouseFilter = MouseFilterEnum.Pass };
        var style = new StyleBoxFlat { BgColor = new Color(1, 1, 1, 0.035f), BorderColor = who != null ? Ui.C(Ui.Good) with { A = 0.35f } : new Color(1, 1, 1, 0.09f) };
        style.SetBorderWidthAll(1);
        style.SetCornerRadiusAll(5);
        style.SetContentMarginAll(9);
        card.AddThemeStyleboxOverride("panel", style);
        var box = new VBoxContainer();
        box.AddThemeConstantOverride("separation", 3);
        card.AddChild(box);
        var head = new HBoxContainer();
        head.AddThemeConstantOverride("separation", 9);
        head.AddChild(new EncyclopediaPicture { Pictures = PicturesOf(pictureKey), Letter = letter, Color = Color.FromString(color, Colors.White), Framed = false, CustomMinimumSize = new Vector2(34, 34) });
        Write(head, title, 17).SizeFlagsVertical = SizeFlags.ShrinkCenter;
        box.AddChild(head);
        if (who != null)
        {
            var total = MakeLabel("", 15, Good);
            total.SizeFlagsVertical = SizeFlags.ShrinkCenter;
            head.AddChild(total);
            Live(() => total.Text = needs.TrueForAll(n => n.Share(who) >= 1) ? "ready" : $"{Math.Floor(Share(needs, who) * 100):0}% there");
        }
        foreach (var need in needs)
        {
            var row = new HBoxContainer();
            row.AddThemeConstantOverride("separation", 8);
            Write(row, $"[color={Dim}]•[/color] {need.Text}");
            if (who != null)
            {
                var have = MakeLabel("", 14, Dim);
                have.CustomMinimumSize = new Vector2(96, 0);
                have.HorizontalAlignment = HorizontalAlignment.Right;
                have.SizeFlagsVertical = SizeFlags.ShrinkBegin;
                var bar = new ProgressBar { CustomMinimumSize = new Vector2(70, 9), MaxValue = 1, Step = 0.001, ShowPercentage = false, SizeFlagsVertical = SizeFlags.ShrinkBegin, MouseFilter = MouseFilterEnum.Ignore };
                var holder = new MarginContainer { SizeFlagsVertical = SizeFlags.ShrinkBegin, MouseFilter = MouseFilterEnum.Ignore };
                holder.AddThemeConstantOverride("margin_top", 7);
                holder.AddChild(bar);
                bar.AddThemeStyleboxOverride("background", new StyleBoxFlat { BgColor = new Color(1, 1, 1, 0.1f) });
                bar.AddThemeStyleboxOverride("fill", new StyleBoxFlat { BgColor = Color.FromString(Good, Colors.White) });
                row.AddChild(holder);
                row.AddChild(have);
                Live(() =>
                {
                    double amount = need.Amount(who), now = need.Have(who);
                    bool done = need.Share(who) >= 1;
                    bar.Value = need.Share(who);
                    have.Text = need.Flag ? done ? "yes" : "not yet" : $"{Short(Math.Min(now, amount), amount)} / {Short(amount, amount)}";
                    have.AddThemeColorOverride("font_color", Color.FromString(done ? Good : Dim, Colors.White));
                });
            }
            box.AddChild(row);
        }
        if (note != "") Write(box, $"[color={Dim}]{note}[/color]", 14);
        _page.AddChild(card);
    }

    /// <summary>Never rounds up, so that 59.9 of 60 does not look finished.</summary>
    private static string Short(double v, double of) => of < 10 && of != Math.Floor(of) ? (Math.Floor(v * 10) / 10).ToString("0.0") : of < 5 && v != Math.Floor(v) ? (Math.Floor(v * 10) / 10).ToString("0.0") : Math.Floor(v).ToString("0");

    /// <summary>Runs now, and again while the page is open.</summary>
    private void Live(Action update) { _live.Add(update); update(); }

    // ------------------------------------------------------------ demands

    private static Need Reach(string text, Func<Creature, double> have, double amount) => new(text, have, _ => amount);

    private List<Need> EvolutionNeeds(EvolutionDef e, SpeciesDef? from, bool originKnown = false)
    {
        var needs = new List<Need>();
        string cap = from != null ? $"Reach level {(e.Level > 0 ? e.Level : from.LevelCap)}{(e.Level > 0 ? "" : ", the level cap")}" : e.Level > 0 ? $"Reach level {e.Level}" : "Reach the level cap";
        needs.Add(new Need(cap, c => c.Level, c => World.NeededLevel(c, e)));
        if (e.Origin.Count > 0 && !originKnown) needs.Add(new Need($"Must have been one of the {Words.List(e.Origin.Select(GroupLink), "or")} in life", c => World.OriginFits(c, e) ? 1 : 0, _ => 1, true, Given: true));
        foreach (var (deed, amount) in e.Deeds) needs.Add(Reach(Words.Upper(Words.Deed(deed.ToString(), amount)), c => c.Deeds[(int)deed], amount));
        foreach (var (kind, amount) in e.Tolls) needs.Add(Reach($"Be paid {Words.Num(amount)} {kind} as toll", c => c.Tolls.GetValueOrDefault(kind), amount));
        if (e.MinStrength > 0) needs.Add(Reach($"Have {Words.Num(e.MinStrength)} strength", c => c.Strength, e.MinStrength));
        if (e.MinMagic > 0) needs.Add(Reach($"Have {Words.Num(e.MinMagic)} magic", c => c.Magic, e.MinMagic));
        if (e.MinMind > 0) needs.Add(Reach($"Have {Words.Num(e.MinMind)} mind", c => c.Mind, e.MinMind));
        if (e.MinCore > 0) needs.Add(Reach($"Carry a monster core of rank {e.MinCore} ({Words.CoreRank(e.MinCore)})", c => c.CoreRank, e.MinCore));
        foreach (var (skill, level) in e.Skills) needs.Add(Reach($"Know {SkillLink(skill)}{(level > 1 ? $" at level {level}" : "")}", c => c.Find(skill)?.Level ?? 0, level));
        foreach (var (part, level) in e.Parts) needs.Add(Reach($"Grow {Link($"part:{part}", PartName(part).ToLowerInvariant())} to level {level}", c => c.Part(part)?.Level ?? 0, level));
        if (e.Mutation != "")
        {
            var m = C.Parts.SelectMany(p => p.Mutations).FirstOrDefault(m => m.Id == e.Mutation);
            needs.Add(new Need($"Have the mutation {Link($"mutation:{e.Mutation}", m?.Name ?? e.Mutation)}", c => c.Parts.Exists(p => p.Mutations.Contains(e.Mutation)) ? 1 : 0, _ => 1, true));
        }
        if (e.Biome != "" && C.Biomes.Find(b => b.Id == e.Biome) is { } land) needs.Add(Reach($"Live {Words.Num(e.BiomeDays)} days in {Link($"biome:{land.Id}", land.Name)}", c => c.DaysIn(land), e.BiomeDays));
        if (e.Attuned != "") needs.Add(Attuned(e.Attuned));
        return needs;
    }

    private Need Attuned(string kind) => new(kind == "any" ? "Be attuned to a kind of mana, no matter which" : $"Be attuned to {Link($"mana:{kind}", $"{ManaName(kind)} mana")}",
        c => c.Attunement == null || kind != "any" && kind != c.Attunement.Id ? 0 : Math.Min(1, c.AttunementStrength / 0.5), _ => 1, true);

    private static string EvolutionNote(EvolutionDef e, Encyclopedia book)
    {
        var parts = new List<string>();
        if (e.Grants.Count > 0) parts.Add($"Brings the skill{(e.Grants.Count == 1 ? "" : "s")} {Words.List(e.Grants.Select(book.SkillLink))}.");
        if (e.Sideways) parts.Add("A change, not a rise: the tier and the level stay the same, and there is no way back.");
        if (e.Bravery >= 0.3) parts.Add("The brave choose this.");
        if (e.Bravery <= -0.3) parts.Add("The timid choose this.");
        if (e.Days != 1) parts.Add($"Takes {Words.Num(e.Days)} days of deep sleep.");
        return string.Join(' ', parts);
    }

    private List<Need> ClassNeeds(ClassDef k, ClassDef? from)
    {
        var needs = new List<Need>();
        if (from != null) needs.Add(new Need($"Master the {Link($"class:{from.Id}", from.Name)} at level {from.LevelCap}", c => c.Person?.Class == from ? c.Level : 0, _ => from.LevelCap));
        else if (k.From.Count > 0) needs.Add(new Need("Master the class before it", c => c.Person?.Class is { } own && k.From.Contains(own.Id) ? c.Level : 0, c => c.Person?.Class?.LevelCap ?? 1));
        if (k.MinRank > 0) needs.Add(new Need($"Hold rank {World.RankName(k.MinRank)} in the guild", c => c.Person?.Rank >= k.MinRank ? 1 : (c.Person?.Rank ?? 0) / (double)k.MinRank, _ => 1, true));
        foreach (var (deed, amount) in k.Deeds) needs.Add(Reach(Words.Upper(Words.Deed(deed.ToString(), amount)), c => c.Deeds[(int)deed], amount));
        foreach (var (skill, level) in k.NeedsSkills) needs.Add(Reach($"Know {SkillLink(skill)}{(level > 1 ? $" at level {level}" : "")}", c => c.Find(skill)?.Level ?? 0, level));
        if (k.Attuned != "") needs.Add(Attuned(k.Attuned));
        if (k.Wields != "") needs.Add(new Need($"Hold a weapon of the kind \"{Words.Plain(k.Wields)}\"", c => c.Equipped(ItemSlot.Weapon)?.Def.Kind == k.Wields ? 1 : 0, _ => 1, true));
        return needs;
    }

    // ------------------------------------------------------------ choosing the page

    private void ShowPage()
    {
        _live.Clear();
        Clear(_page);
        var c = Main.Selected;
        _shownFor = c == null ? default : (c.Id, c.Species.Id, c.Person?.Class?.Id ?? "", c.Alive);
        int colon = _now.Key.IndexOf(':');
        string id = _now.Key[(colon + 1)..];
        switch (_now.Key[..colon])
        {
            case "species": SpeciesPage(FindSpecies(id)!); break;
            case "skill": SkillPage(FindSkill(id)!); break;
            case "part": PartPage(C.Parts.Find(p => p.Id == id)!); break;
            case "mana": ManaPage(C.ManaKinds.Find(m => m.Id == id)!); break;
            case "biome": BiomePage(C.Biomes.Find(b => b.Id == id)!); break;
            case "place": PlacePage(C.Places.Find(p => p.Id == id)!); break;
            case "lore": Title(C.Lore.Find(l => l.Id == id)!.Name, "What people in this world believe", "", "#d8cfc0"); Write(_page, Safe(C.Lore.Find(l => l.Id == id)!.Text), 17); if (C.Lineages.Exists(l => l.Id == id)) Section("About", GroupLink(id)); break;
            case "component": ComponentPage(C.Components.Find(d => d.Id == id)!); break;
            case "trade": TradePage(C.Trades.Find(t => t.Id == id)!); break;
            case "provision": ProvisionPage(C.Provisions.Find(p => p.Id == id)!); break;
            case "riddle": ShowRiddle(id); break;
            case "mood": MoodPage(C.Moods.Find(m => m.Id == id)!); break;
            case "concept": ConceptPage(C.Concepts.Find(k => k.Id == id)!); break;
            case "item": ItemPage(C.Items.Find(i => i.Id == id)!); break;
            case "enchantment": EnchantmentPage(C.Enchantments.Find(e => e.Id == id)!); break;
            case "material": MaterialPage(C.Materials.Find(m => m.Id == id)!); break;
            case "trap": TrapPage(C.Traps.Find(t => t.Id == id)!); break;
            case "class": ClassPage(C.Classes.Find(k => k.Id == id)!); break;
            case "blood": BloodPage(C.Bloodlines.Find(b => b.Id == id)!); break;
        }
    }

    // ------------------------------------------------------------ species

    private void SpeciesPage(SpeciesDef s)
    {
        bool people = IsPeople(s), pattern = s.Pattern != null, version = s.MadeFrom != "";
        string kind = people ? "One of the peoples" : pattern ? "Undead, first body after death" : version ? $"Undead, was a {(FindSpecies(s.Origin) is { } o ? SpeciesLink(o) : s.Origin)}"
            : $"Tier {s.Tier + 1}, {GroupLink(s.Lineage)}{(s.Caste != "" ? $", {s.Caste}" : "")}";
        var head = Title(s.Name, kind, s.Description, "#ffffff", $"species:{s.Id}", s.Symbol, s.Color);
        var count = MakeLabel("", 15);
        head.AddChild(count);
        var show = MakeButton("Show one on the map", "Closes the encyclopedia and selects one of them", () =>
        {
            if (Main.World.Creatures.Find(c => c.Alive && (c.Species == s || pattern && NodeId(c.Species) == s.Id)) is not { } one) return;
            Close();
            Main.SelectById(one.Id);
        });
        show.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        head.AddChild(show);
        Live(() =>
        {
            int n = _alive.GetValueOrDefault(s.Id);
            count.Text = n > 0 ? $"{n} alive now" : _seen.Contains(s.Id) ? "Lived here once, none left" : "Never seen in this world";
            count.AddThemeColorOverride("font_color", Color.FromString(n > 0 ? Good : Dim, Colors.White));
            show.Visible = n > 0;
        });
        if (C.Lore.Find(l => l.Id == s.Lineage) is { } lore) Section(lore.Name, $"[color=#c9ccd8]{Safe(lore.Text)}[/color]");
        // The reader's own creature, if it has this form.
        var me = Reader is { } c && NodeId(c.Species) == NodeId(s) && (c.Species == s || pattern) ? c : null;
        if (me != null)
        {
            var line = MakeLabel("", 15, Good);
            _page.AddChild(line);
            Live(() => line.Text = $"Your selected creature: {me.FullName}, level {me.Level} of {me.LevelCap}");
        }

        string per = $"{Words.Num(s.HungerPerDay)} per day, stomach for {Words.Num(s.MaxEnergy)}";
        Facts(("Level cap", s.LevelCap.ToString()), ("Speed", $"{Words.Num(s.Speed)} tiles per second   [color={Dim}]Sight[/color]  {s.Sight} tiles"), ("Food needed", per), ("Life", LifeText(s)));

        double largest = _largest ??= Forms.SelectMany(f => new[] { f.Attributes.Strength, f.Attributes.Endurance, f.Attributes.Agility, f.Attributes.Magic, f.Attributes.Mind, f.Attributes.Spirit }).DefaultIfEmpty(1).Max();
        var a = s.Attributes;
        _page.AddChild(new EncyclopediaBars
        {
            Largest = largest,
            Values = [("Strength", a.Strength, Ui.C(Ui.Soft)), ("Magic", a.Magic, Ui.C(Ui.Soft)), ("Endurance", a.Endurance, Ui.C(Ui.Soft)), ("Mind", a.Mind, Ui.C(Ui.Soft)), ("Agility", a.Agility, Ui.C(Ui.Soft)), ("Spirit", a.Spirit, Ui.C(Ui.Soft))],
        });
        if (pattern)
            Write(_page, $"[color={Dim}]These are the values of a body without a past. Every species that can rise has its own version: {PatternText(s.Pattern!)}.[/color]", 14);

        var origin = version ? FindSpecies(s.Origin) : null;
        var away = s.Evolutions.Concat(pattern ? C.Species.Where(v => v.MadeFrom == s.Id).SelectMany(v => v.Evolutions) : []).Where(e => e.Target != null && (origin == null || Fits(origin, e.Origin))).Distinct().ToList();
        if (away.Count > 0) Heading("Can become");
        foreach (var e in away.OrderBy(e => e.Target!.Tier))
            PathCard(SpeciesLink(e.Target!), $"species:{e.Target!.Id}", e.Target.Symbol, e.Target.Color, EvolutionNeeds(e, s, version), EvolutionNote(e, this), me != null && me.Species.Evolutions.Contains(e) && World.OriginFits(me, e) ? me : null);
        if (away.Count == 0 && !people) { Heading("Can become"); Write(_page, $"[color={Dim}]{(version ? "Nothing more. This is where its path ends." : "Nothing more. This is the end of its line.")}[/color]"); }

        var to = C.Evolutions.Where(e => e.Target == s).ToList();
        if (to.Count > 0) Heading("Comes from");
        foreach (var e in to)
        {
            var from = SourcesOf(e);
            if (from.Count == 0) continue;
            var mine = Reader is { } r && r.Species.Evolutions.Contains(e) && World.OriginFits(r, e) ? r : null;
            PathCard(Words.List(from.Select(SpeciesLink), "or"), $"species:{from[0].Id}", from[0].Symbol, from[0].Color, EvolutionNeeds(e, from.Count == 1 ? from[0] : null), EvolutionNote(e, this), mine);
        }

        Section("Food", Words.Upper(DietText(s, links: true)) + ".");
        var enemies = new List<string>();
        if (s.HatesLiving) enemies.Add("Attacks its prey even when it is not hungry.");
        if (s.Enemies.Count > 0) enemies.Add($"Attacks on sight: {Words.List(s.Enemies.Select(GroupLink))}.");
        var hunters = Forms.Where(h => h != s && h.Lineage != s.Lineage && Hunts(h, s)).GroupBy(h => h.Lineage).Select(g => g.Count() == 1 && g.Key != g.First().Id ? SpeciesLink(g.First()) : GroupLink(g.Key)).ToList();
        if (hunters.Count > 0) enemies.Add($"Hunted by {Words.List(hunters)}.");
        Section("Enemies", Points(enemies));

        Section("Leaves behind", s.Drops.Count == 0 ? "" : Words.List(s.Drops.Select(d => $"{Words.Num(d.Value)} {Link($"material:{d.Key}", (C.Materials.Find(m => m.Id == d.Key)?.Name ?? d.Key).ToLowerInvariant())}")) + $" [color={Dim}]on average[/color]");

        var skills = s.Skills.Select(id => $"{SkillLink(id)}, from the start").ToList();
        skills.AddRange(C.Skills.Where(k => k.OnlyFor.Count > 0 && Fits(s, k.OnlyFor) && !s.Skills.Contains(k.Id)).Select(k => $"{SkillLink(k.Id)} [color={Dim}]{ShortSource(k)}[/color]"));
        Section("Skills of its kind", Points(skills));
        Section("Body parts", s.Parts.Count == 0 ? "" : Words.List(s.Parts.Select(p => Link($"part:{p.Id}", p.Name.ToLowerInvariant()))));
        if (s.Colony is { } n)
            Section("Colony", $"Hatches {Name(n.Worker)} and {Name(n.Soldier)}, at most {n.MaxSize} of them. From {n.PrincessAt} on, a princess may leave to found her own nest.");
        Section("Special", Points(SpecialText(s)));
        if (!s.Undead)
        {
            var dead = C.Species.Where(v => v.Origin == s.Id && v.MadeFrom != "").ToList();
            Section("After death", dead.Count > 0 ? $"Can rise as {Words.List(dead.Select(SpeciesLink), "or")}." : "Its body never rises again.");
        }
        if (pattern)
        {
            var versions = C.Species.Where(v => v.MadeFrom == s.Id).ToList();
            Section($"Versions ({versions.Count})", string.Join('\n', versions.GroupBy(v => FindSpecies(v.Origin)?.Lineage ?? "").Select(g =>
                $"[color={Dim}]{Words.Upper(Words.Plural(Words.Plain(g.Key)))}[/color]  {string.Join(", ", g.Select(v => Link($"species:{v.Id}", FindSpecies(v.Origin)?.Name ?? v.Name)))}")));
        }
        string Name(string id) => FindSpecies(id) is { } x ? Link($"species:{id}", Words.Plural(x.Name.ToLowerInvariant())) : id;
    }
    private double? _largest;

    private static bool Hunts(SpeciesDef hunter, SpeciesDef prey)
    {
        // An entry for a single species counts more than one for its lineage.
        if (hunter.Enemies.Contains(prey.Id) || hunter.Enemies.Contains(prey.Lineage)) return true;
        return hunter.Diet.Prey.TryGetValue(prey.Id, out double own) ? own > 0 : hunter.Diet.Prey.GetValueOrDefault(prey.Lineage) > 0;
    }

    private static string PatternText(UndeadPattern p)
    {
        string Part(string name, double v) => v == 1 ? "" : $"{Words.Num(v * 100)}% {name}";
        return string.Join(", ", new[] { Part("strength", p.Strength), Part("endurance", p.Endurance), Part("agility", p.Agility), Part("magic", p.Magic), Part("mind", p.Mind), Part("spirit", p.Spirit), Part("speed", p.Speed) }.Where(t => t != "")) + " of what it had in life";
    }

    private static string LifeText(SpeciesDef s)
    {
        string text = s.Undead ? $"falls apart after about {Words.Num(s.LifespanDays)} days" : $"adult after {Words.Num(s.MaturityDays)} days, lives about {Words.Num(s.LifespanDays)} days";
        var r = s.Reproduction;
        string children = r.LitterMin == r.LitterMax ? $"{r.LitterMax}" : $"{r.LitterMin} to {r.LitterMax}";
        return r.Mode switch { "birth" => $"{text}\n[color={Dim}]Children[/color]  {children} at a time, at most every {Words.Num(r.CooldownDays)} days", "split" => $"{text}\n[color={Dim}]Children[/color]  splits in two when it is well fed", _ => text };
    }

    private string DietText(SpeciesDef s, bool links)
    {
        var d = s.Diet;
        var parts = new List<string>();
        string Group(string id) => links ? GroupLink(id) : GroupName(id);
        if (d.Moss > 0) parts.Add("eats moss");
        if (d.Corpses > 0) parts.Add(s.Scavenger ? "seeks out corpses" : "eats corpses");
        if (d.Mana > 0) parts.Add(links ? $"draws up to {Words.Num(d.Mana)} food per day from mana" : "draws food from mana");
        // Below 0.3, prey is only hunted out of need.
        var prey = d.Prey.Where(p => p.Value >= 0.3).Select(p => Group(p.Key)).ToList();
        var rare = d.Prey.Where(p => p.Value is > 0 and < 0.3).Select(p => Group(p.Key)).ToList();
        if (prey.Count > 0) parts.Add($"hunts {Words.List(prey)}");
        if (rare.Count > 0 && links) parts.Add($"when very hungry also hunts {Words.List(rare)}");
        return parts.Count == 0 ? "needs no food" : string.Join(", ", parts);
    }

    private IEnumerable<string> SpecialText(SpeciesDef s)
    {
        if (s.UsesItems) yield return "Uses weapons, armour and trinkets.";
        if (s.UsesBurrows) yield return "Small enough to hide in burrows.";
        if (s.BoundToMana > 0) yield return $"Bound to places where mana is at least {Words.Num(s.BoundToMana)}.";
        if (s.LifeDrain > 0) yield return $"Feeds on the life of its victims ({Words.Num(s.LifeDrain * 100)}% of their food value).";
        if (s.Camouflage > 0) yield return "Hard to see in dense moss.";
        if (s.ManaAffinity > 1) yield return $"Mana shapes it {Words.Num(s.ManaAffinity)} times as fast as others.";
        if (s.ManaAffinity < 1) yield return $"Mana shapes it slowly, at {Words.Num(s.ManaAffinity * 100)}% of the usual speed.";
        if (s.ElementName != "") yield return $"Takes on the look and name of its mana, for example {Safe(string.Format(s.ElementName, C.ManaKinds.FirstOrDefault()?.Name ?? "Fire"))}.";
        if (s.ArrivalWeight > 0 && C.Species.Sum(o => o.ArrivalWeight) is var all && all > 0) yield return $"About {Words.Num(Math.Round(s.ArrivalWeight / all * 100))}% of the newcomers in town.";
    }

    // ------------------------------------------------------------ skills

    private static string ShortEffect(SkillDef s)
    {
        string text = Words.Upper(Words.Effects(s.Effects));
        if (s.Rule != SkillRule.None) text = $"{World.RuleText(s.Rule)}{(text == "" ? "" : $" {text}")}";
        return s.Active == null ? OrNothing(text) : text == "" ? $"Spell: {Kind(s.Active)}" : $"Spell: {Kind(s.Active)}. {text}";
        static string Kind(ActiveDef a) => a.Kind.ToString() switch { "Bolt" => $"{(a.Element.ToString() == "None" ? "" : Words.Plain(a.Element.ToString()) + " ")}bolt", "Heal" => "heals", "RaiseDead" => "raises a corpse", var k => Words.Plain(k) };
    }

    private string ShortSource(SkillDef s)
    {
        if (s.Learn != null) return DeedText(s.Learn.Deed, s.Learn.Amount);
        if (s.Rule != SkillRule.None && !s.Gift && World.RuleSource(s.Rule) is { Length: > 0 } found) return found.TrimEnd('.');
        if (s.MergedFrom.Count > 0) return $"merged from {Words.List(s.MergedFrom.Keys.Select(id => FindSkill(id)?.Name ?? id))}";
        if (C.Skills.Find(o => o.AdvancesTo == s.Id) is { } before) return $"{before.Name} at level 10";
        if (C.Bloodlines.Find(b => b.Stages.Exists(t => t.Skill == s.Id)) is { } blood) return $"bloodline of {blood.Name}";
        if (C.ManaKinds.Find(m => m.Skill == s.Id) is { } mana) return $"attuned to {mana.Name.ToLowerInvariant()} mana";
        if (Forms.Where(f => f.Skills.Contains(s.Id)).ToList() is { Count: > 0 } born) return $"natural for {Words.Plural(born[0].Name.ToLowerInvariant())}{(born.Count > 1 ? " and others" : "")}";
        if (C.Evolutions.Find(e => e.Grants.Contains(s.Id)) is { Target: { } t }) return $"evolving into {t.Name}";
        if (C.Classes.Find(k => k.Skills.Contains(s.Id)) is { } c) return $"taught to the {c.Name}";
        return s.Gift ? "rare gift at birth" : "unknown";
    }

    /// <summary>The deeds that came with the rules have their words in Sim/SkillRules.cs.</summary>
    private static string DeedText(Deed deed, double n) => World.RuleDeed(deed, n) is { Length: > 0 } text ? text : Words.Deed(deed.ToString(), n);

    private void SkillPage(SkillDef s)
    {
        Title(s.Name, $"[color={Rar(s.Rarity)}]{s.Rarity}[/color] skill{(s.OnlyFor.Count > 0 ? $", only for {Words.List(s.OnlyFor.Select(GroupLink))}" : "")}", s.Description, Rar(s.Rarity));
        if (Reader is { } c && c.Find(s.Id) is { } known)
        {
            var line = MakeLabel("", 15, Good);
            _page.AddChild(line);
            Live(() => line.Text = $"{c.FullName} knows it at level {known.Level}, {Math.Floor(known.Progress(c) * 100):0}% of the way to the next");
        }
        if (s.Rule != SkillRule.None) Section("What it does", $"{World.RuleText(s.Rule)}\n[color={Dim}]Takes no skill slot, and nobody learns more than two of this kind.{(s.Rule == SkillRule.SecretWord ? "" : " It cannot be taught or inherited.")}{(s.Rule is SkillRule.EveryStone or SkillRule.DeadAir or SkillRule.SideCharacter or SkillRule.WrongAppraisal ? "" : " A higher level lets it happen more often.")}[/color]");
        if (s.Effects.Count > 0)
            Section("Effect", $"[color={Dim}]Per level[/color]  {Words.Effects(s.Effects)}\n[color={Dim}]At level 10[/color]  {Words.Effects(s.Effects, 10)}");
        if (s.Active is { } a)
        {
            string what = Words.Spell(a, C);
            Section("Spell", $"{what}\nCosts {Words.Num(a.Mana)} mana, and can be used again after {Words.Num(a.CooldownTicks / 10.0)} seconds.");
        }

        var ways = new List<string>();
        if (s.Learn is { } learn)
        {
            string text = $"[color=#ecd6a0]Learned[/color] by those who {Words.List(learn.Also.Select(d => DeedText(d.Key, d.Value)).Prepend(DeedText(learn.Deed, learn.Amount)))}.";
            if (learn.MinMind > 0) text += $" Needs {Words.Num(learn.MinMind)} mind.";
            if (learn.Requires.Count > 0) text += $" Needs {Words.List(learn.Requires.Select(r => $"{SkillLink(r.Key)} at level {r.Value}"))} first.";
            ways.Add(text + " Children of those who mastered it learn it faster.");
        }
        if (s.MergedFrom.Count > 0) ways.Add($"[color=#ecd6a0]Merged[/color] from {Words.List(s.MergedFrom.Select(m => $"{SkillLink(m.Key)} at level {m.Value}"))}. Those are used up.");
        foreach (var before in C.Skills.Where(o => o.AdvancesTo == s.Id)) ways.Add($"[color=#ecd6a0]Advanced[/color] from {SkillLink(before.Id)} at level 10.");
        if (s.Gift) ways.Add($"[color=#ecd6a0]Gift[/color]: very rarely, a child is born with it{(s.Rarity == Rarity.Unique ? ". Only one creature in the world can have it" : "")}.");
        if (World.RuleSource(s.Rule) is { Length: > 0 } found) ways.Add(found);
        var born = Forms.Where(f => f.Skills.Contains(s.Id)).ToList();
        if (born.Count > 0) ways.Add($"[color=#ecd6a0]Natural[/color] for {Words.List(born.Select(SpeciesLink))}.");
        foreach (var e in C.Evolutions.Where(e => e.Grants.Contains(s.Id) && e.Target != null)) ways.Add($"[color=#ecd6a0]Evolution[/color]: comes with the change from {Words.List(SourcesOf(e).Select(SpeciesLink), "or")} to {SpeciesLink(e.Target!)}.");
        foreach (var b in C.Bloodlines)
            for (int i = 0; i < b.Stages.Count; i++)
                if (b.Stages[i].Skill == s.Id) ways.Add($"[color=#ecd6a0]Bloodline[/color]: stage {i + 1} of {Link($"blood:{b.Id}", b.Name)}.");
        foreach (var m in C.ManaKinds.Where(m => m.Skill == s.Id)) ways.Add($"[color=#ecd6a0]Element[/color]: found by those attuned to {Link($"mana:{m.Id}", $"{m.Name.ToLowerInvariant()} mana")} who have at least 6 magic.");
        var taught = C.Classes.Where(k => k.Skills.Contains(s.Id)).ToList();
        if (taught.Count > 0) ways.Add($"[color=#ecd6a0]Class[/color]: taught to the {Words.List(taught.Select(k => Link($"class:{k.Id}", k.Name)))}.");
        Section("How to get it", ways.Count == 0 ? $"[color={Dim}]Nobody knows a way.[/color]" : Points(ways));
        if (s.Learn is { } l && Reader is { } r && r.Find(s.Id) == null && Fits(r.Species, s.OnlyFor))
        {
            var needs = new List<Need> { Reach(Words.Upper(DeedText(l.Deed, l.Amount)), x => x.Deeds[(int)l.Deed] * (1 + 2 * x.Affinity.GetValueOrDefault(s.Id)), l.Amount) };
            foreach (var (deed, amount) in l.Also) needs.Add(Reach(Words.Upper(DeedText(deed, amount)), x => x.Deeds[(int)deed] * (1 + 2 * x.Affinity.GetValueOrDefault(s.Id)), amount));
            if (l.MinMind > 0) needs.Add(Reach($"Have {Words.Num(l.MinMind)} mind", x => x.Mind, l.MinMind));
            foreach (var (id, level) in l.Requires) needs.Add(Reach($"Know {SkillLink(id)} at level {level}", x => x.Find(id)?.Level ?? 0, level));
            needs.Add(s.Rule == SkillRule.MakeRoom ? new Need("Have no free skill slot", x => x.SlotsUsed >= x.Slots ? 1 : 0, _ => 1, true)
                : s.Rule != SkillRule.None ? new Need("Have learned fewer than two skills of this kind", x => x.Skills.Count(k => k.Def.Rule != SkillRule.None && k.Source == SkillSource.Learned) < World.MostRules ? 1 : 0, _ => 1, true) : new Need("Have a free skill slot", x => x.SlotsUsed < x.Slots ? 1 : 0, _ => 1, true));
            PathCard(Safe(r.FullName), $"species:{r.Species.Id}", r.Species.Symbol, r.Species.Color, needs, "", r);
        }

        string training = (s.TrainedBy?.ToString() ?? (s.Active != null ? "SkillsUsed" : s.Learn?.Deed.ToString() ?? "Levels"));
        double step = s.TrainAmount > 0 ? s.TrainAmount : s.TrainedBy == null && s.Active == null && s.Learn != null ? s.Learn.Amount : training == "Levels" ? 1 : 10;
        var trained = Enum.Parse<Deed>(training);
        Section("Training", $"Grows by {(World.RuleDoing(trained) is { Length: > 0 } doing ? doing : Words.Doing(training))}. For level 2 it must {DeedText(trained, step)}, and every further level takes more. The highest level is 10.");

        var uses = new List<string>();
        if (s.AdvancesTo != "") uses.Add($"Becomes {SkillLink(s.AdvancesTo)} at level 10.");
        foreach (var o in C.Skills.Where(o => o.MergedFrom.ContainsKey(s.Id))) uses.Add($"Level {o.MergedFrom[s.Id]} is part of {SkillLink(o.Id)}, together with {Words.List(o.MergedFrom.Keys.Where(k => k != s.Id).Select(SkillLink))}.");
        foreach (var o in C.Skills.Where(o => o.Learn?.Requires.ContainsKey(s.Id) == true)) uses.Add($"Level {o.Learn!.Requires[s.Id]} is needed to learn {SkillLink(o.Id)}.");
        foreach (var e in C.Evolutions.Where(e => e.Skills.ContainsKey(s.Id) && e.Target != null)) uses.Add($"Level {e.Skills[s.Id]} is needed to become {SpeciesLink(e.Target!)}.");
        foreach (var k in C.Classes.Where(k => k.NeedsSkills.ContainsKey(s.Id))) uses.Add($"Level {k.NeedsSkills[s.Id]} is needed for the class {Link($"class:{k.Id}", k.Name)}.");
        var made = C.Items.Where(i => i.CraftedWith == s.Id).OrderBy(i => i.CraftLevel).ToList();
        if (made.Count > 0) uses.Add($"Lets it make {Words.List(made.Select(i => $"{Link($"item:{i.Id}", i.Name.ToLowerInvariant())} (level {i.CraftLevel})"))}.");
        Section("Leads to", Points(uses));
    }

    // ------------------------------------------------------------ body parts and mana

    private void PartPage(PartDef p)
    {
        Title(p.Name, "Body part, improved with biomass from food", "");
        if (Reader is { } c && c.Species.Parts.Contains(p))
        {
            var line = MakeLabel("", 15, Good);
            _page.AddChild(line);
            Live(() => line.Text = $"{c.FullName}: level {c.Part(p.Id)?.Level ?? 0}{(c.Part(p.Id)?.Chosen.Select(m => m.Name).ToList() is { Count: > 0 } m ? $", {string.Join(", ", m)}" : "")}");
        }
        Section("Effect", $"[color={Dim}]Per level[/color]  {OrNothing(Words.Effects(p.Effects))}\n[color={Dim}]At level {p.MaxLevel}[/color]  {OrNothing(Words.Effects(p.Effects, p.MaxLevel))}");
        Section("Growth", $"Whoever often lives by {Words.Doing(p.GrowsWith.ToString())} tends to improve this part. Each level costs one more biomass than the one before, starting with {Words.Num(World.PartCost(0))}. The highest level is {p.MaxLevel}.");
        foreach (var level in p.Mutations.GroupBy(m => m.At).OrderBy(g => g.Key))
            Section($"Mutations at level {level.Key}{(level.Count() > 1 ? ", one of these" : "")}", Points(level.Select(m =>
            {
                var paths = C.Evolutions.Where(e => e.Mutation == m.Id && e.Target != null).Select(e => SpeciesLink(e.Target!)).ToList();
                string who = m.Bravery >= 0.3 ? " Chosen by the brave." : m.Bravery <= -0.3 ? " Chosen by the timid." : "";
                return $"[color=#c996ff]{Safe(m.Name)}[/color]  {OrNothing(Words.Effects(m.Effects))}.{who}{(paths.Count > 0 ? $" Opens the way to {Words.List(paths)}." : "")}";
            })));
        var used = C.Evolutions.Where(e => e.Parts.ContainsKey(p.Id) && e.Target != null).Select(e => $"Level {e.Parts[p.Id]} is needed to become {SpeciesLink(e.Target!)}.");
        Section("Evolutions", Points(used));
        var owners = Forms.Where(s => s.Parts.Contains(p)).GroupBy(s => s.Lineage).Select(g => g.Count() == C.Lineages.Find(l => l.Id == g.Key).Members.Count(m => m.MadeFrom == "") ? $"All {GroupLink(g.Key)}" : Words.List(g.Select(SpeciesLink)));
        Section("Who has it", Points(owners));
    }

    private static string HomeText(BiomeDef b) => b.Home.Count == 0 ? "nobody" : string.Join(", ", b.Home);

    private void PlacePage(PlaceDef p)
    {
        Title(p.Name, "A special place in the dungeon", p.Description, p.Color, $"place:{p.Id}", "\u25c6", p.Color);
        Section("What happens there", Inspector.RuleText(p.Rule));
        if (p.Effects.Count > 0) Section(p.Rule == PlaceRule.Throne ? "For the keeper of the floor" : "Everyone inside", Words.Effects(p.Effects));
        var facts = new List<string>();
        if (p.FromFloor > 1) facts.Add($"Never above floor {p.FromFloor}.");
        if (p.Biomes.Count > 0) facts.Add($"Most often in: {Words.List(p.Biomes.Where(b => C.Biomes.Exists(x => x.Id == b)).Select(b => Link($"biome:{b}", C.Biomes.Find(x => x.Id == b)!.Name)))}.");
        if (p.MossGrowth > 1) facts.Add($"Moss grows {Words.Num(p.MossGrowth)} times as fast.");
        if (p.Chests > 0) facts.Add(p.Chests == 1 ? "There is a chest inside." : $"There are {p.Chests} chests inside.");
        if (p.Guards.Count > 0) facts.Add($"May be guarded by: {Words.List(p.Guards.Select(FindSpecies).OfType<SpeciesDef>().Select(SpeciesLink), "or")}.");
        facts.Add(p.Cost > 0 ? $"A dungeon core can build it for {Words.Num(p.Cost)} mana." : "No core can build one.");
        Section("Where", Points(facts));
        var all = Main.World.Places.Where(x => x.Def == p).ToList();
        Section("In this world", all.Count == 0 ? "None that anybody knows of." : Points(all.Select(x => $"{Link($"site:{x.Id}", Words.Upper(x.Name))}, {Main.World.FloorText(Main.World.FloorOf(x.Y))}")));
    }

    private void MoodPage(MoodDef m)
    {
        Title(m.Name, "A mood that comes over a whole floor", m.Description, m.Color, $"mood:{m.Id}", "\u25c6", m.Color);
        if (m.Effects.Count > 0) Section("Everyone on the floor", Words.Effects(m.Effects));
        if (m.LikedBy.Count > 0) Section("Those who like it", $"{Words.List(m.LikedBy.Where(id => C.Lineages.Exists(l => l.Id == id) || FindSpecies(id) != null).Select(GroupLink))}\n{Words.Effects(m.LikedEffects)}");
        var facts = new List<string> { $"Lasts about {Words.Num(m.Days)} {(m.Days == 1 ? "day" : "days")}." };
        if (m.MossGrowth != 1) facts.Add($"Moss grows {Words.Num(m.MossGrowth)} times as fast.");
        facts.Add(m.Rule switch { MoodRule.Quake => "Rock breaks open and closes elsewhere.", MoodRule.Truce => "Nobody hunts anybody.", MoodRule.Bloom => "Everyone can have young at once.", MoodRule.Riches => "Lost things lie on the ground.", MoodRule.Restless => "The dead get up again.", MoodRule.Flight => "Many leave for other floors.", MoodRule.Change => "Everyone comes closer to the next evolution.", _ => "" });
        if (m.FromFloor > 1) facts.Add($"Never above floor {m.FromFloor}.");
        Section("What it does", Points(facts));
        Section("In this world", $"Has happened {(Main.World.MoodCount.GetValueOrDefault(m.Id) is var n && n == 1 ? "once" : $"{n} times")}.{(Main.World.Moods.Find(x => x.Def == m) is { } now ? $" It lies on {Link($"floor:{now.Floor}", Main.World.Floors[now.Floor].Name)} right now." : "")}");
    }

    private void ConceptPage(ConceptDef k)
    {
        Title(k.Name, "A concept, and the one spirit that is all of it", k.Description, k.Color, $"concept:{k.Id}", "\u25c6", k.Color);
        Section("Every part of it, once for each tier", OrNothing(Words.Effects(k.Effects)));
        Section("What it knows by itself", Points(k.Skills.Select((s, i) => $"{SkillLink(s)}, from tier {i + 2} on")));
        Section("Where its parts are found", Points(k.Mana.Where(m => C.ManaKinds.Exists(x => x.Id == m)).Select(m => Link($"mana:{m}", $"{ManaName(m)} mana")).Concat(k.Biomes.Where(b => C.Biomes.Exists(x => x.Id == b)).Select(b => Link($"biome:{b}", C.Biomes.Find(x => x.Id == b)!.Name)))));
        if (k.Seeks.Count > 0) Section("Whom it offers a contract", Points(k.Seeks.Select(d => Words.Upper(Words.Deed(d.Key.ToString(), d.Value)))));
        if (k.Price is { } price) Section("The price of a contract", $"{Safe(price.Text)}{(price.Effects.Count > 0 ? $"\n[color={Dim}]{Words.Effects(price.Effects)}[/color]" : "")}");
        var where = MakeLabel("", 15);
        _page.AddChild(where);
        Live(() => { int n = Main.World.Creatures.Count(c => c.Alive && c.Concept == k); where.Text = n == 0 ? "No part of it is here now" : $"{n} {(n == 1 ? "part" : "parts")} of it in this world now"; });
    }

    private void BiomePage(BiomeDef b)
    {
        Title(b.Name, "A landscape of the dungeon", b.Description, "#d8cfc0", $"biome:{b.Id}", "\u25c6", "#d8cfc0");
        Section("Everyone who does not belong here", OrNothing(Words.Effects(b.Effects)));
        var place = new List<string>();
        if (b.MossGrowth != 1) place.Add($"Moss grows {(b.MossGrowth > 1 ? "faster" : "slower")}, at {Words.Num(b.MossGrowth * 100)}% of the usual speed.");
        if (b.Mana > 0) place.Add("The mana is a little denser than elsewhere on the same floor.");
        place.Add(b.Shape switch { "halls" => "Rooms with straight walls and doors, not caves.", "honeycomb" => "Rooms with six walls, side by side, and doors in most of them.", "tunnels" => "Long pipes that wind around each other, with a few great halls.",
            "pillars" => "One wide space, full of columns.", "canyon" => "Long ridges, with gaps to slip through.", "shelves" => "Rows and rows of shelves, with a crossing now and then.", _ => "" });
        if (b.FromFloor > 1) place.Add($"Rarely seen above floor {b.FromFloor}.");
        Section("The place itself", Points(place));
        Section("At home here", Points(C.Lineages.Where(l => l.Members.Exists(b.IsHome)).Select(l => GroupLink(l.Id)).Distinct()));
        Section("What that means", "Those who belong here settle here first, have young more often, and do not mind what the place does to others.");
        var where = MakeLabel("", 15);
        _page.AddChild(where);
        var floors = Enumerable.Range(0, Main.World.Floors.Count).Where(z => !(Main.World.HasTown && z == 0) && Main.World.BiomesOf(z).Contains(b)).Select(z => $"{Main.World.Floors[z].Name} (floor {Main.World.FloorNumber(z)})").ToList();
        where.Text = floors.Count > 0 ? $"In this world: {string.Join(", ", floors)}" : "Not found in this world yet";
    }

    private void ManaPage(ManaDef m)
    {
        Title($"{m.Name} mana", "A kind of mana. It flows around its ley lines", m.Description, m.Color, $"mana:{m.Id}", "\u25c6", m.Color);
        if (Reader is { } c && c.Attunement == m)
        {
            var line = MakeLabel("", 15, Good);
            _page.AddChild(line);
            Live(() => line.Text = $"{c.FullName} is attuned to it, {Math.Floor(c.AttunementStrength * 100):0}%");
        }
        string attuned = OrNothing(Words.Effects(m.Attuned));
        Section("Effects", $"[color={Dim}]Everyone who stands in it[/color]  {OrNothing(Words.Effects(m.Effects))}\n[color={Dim}]Undead who stand in it[/color]  {OrNothing(Words.Effects(m.UndeadEffects))}\n[color={Dim}]Those attuned to it, everywhere[/color]  {attuned}");
        var place = new List<string>();
        if (m.MossGrowth != 1) place.Add($"Moss grows {(m.MossGrowth > 1 ? "faster" : "slower")}, at {Words.Num(m.MossGrowth * 100)}% of the usual speed.");
        if (m.HarmPerDay > 0) place.Add($"Hurts everyone who is not attuned: {Words.Num(m.HarmPerDay * 100)}% of the health per day.");
        if (m.UndeadHarmPerDay > 0) place.Add($"Hurts undead: {Words.Num(m.UndeadHarmPerDay * 100)}% of the health per day.");
        if (m.Rising <= 0) place.Add("Corpses do not rise here."); else if (m.Rising != 1) place.Add($"Corpses rise {Words.Num(m.Rising)} times as often.");
        Section("The place itself", Points(place));
        Section("Becoming attuned", $"Whoever spends about {Words.Num(Main.World.Def.AttuneDays)} days in it becomes attuned, sooner where mana is dense. Children inherit a part of it.{(m.Skill != "" ? $" With at least 6 magic, the attuned discover {SkillLink(m.Skill)}." : "")}");
        var living = MakeLabel("", 15);
        _page.AddChild(living);
        Live(() => living.Text = Main.World.Creatures.Count(x => x.Attunement == m) is var n && n > 0 ? $"{n} creatures are attuned to it now" : "Nobody is attuned to it now");
        Section("Opens the way to", Points(C.Evolutions.Where(e => e.Target != null && (e.Attuned == m.Id || e.Attuned == "any")).DistinctBy(e => e.Target).Select(e => $"{SpeciesLink(e.Target!)}{(e.Attuned == "any" ? $" [color={Dim}]any kind of mana[/color]" : "")}")
            .Concat(C.Classes.Where(k => k.Attuned == m.Id || k.Attuned == "any").Select(k => $"{Link($"class:{k.Id}", k.Name)} [color={Dim}]class{(k.Attuned == "any" ? ", any kind of mana" : "")}[/color]"))));
    }

    // ------------------------------------------------------------ items

    private string RecipeText(ItemDef i, bool links) => Words.List(i.Recipe.Select(r =>
    {
        string name = (C.Materials.Find(m => m.Id == r.Key)?.Name ?? r.Key).ToLowerInvariant();
        return $"{r.Value} {(links ? Link($"material:{r.Key}", name) : name)}";
    }));

    private static string EnchantmentEffect(EnchantmentDef e)
    {
        string mend = e.RepairPerDay > 0 ? $"mends {Words.Num(e.RepairPerDay * 100)}% of its condition per day" : "", rest = Words.Effects(e.Effects);
        return mend == "" ? OrNothing(rest) : rest == "" ? mend : $"{mend}, {rest}";
    }

    private void ItemPage(ItemDef i)
    {
        Title(i.Name, $"[color={Rar(i.Rarity)}]{i.Rarity}[/color] {Words.Slot(i.Slot)}{(i.Kind != "" ? $", {Words.Plain(i.Kind)}" : "")}", i.Description, Rar(i.Rarity), $"item:{i.Id}", i.Name == "" ? "?" : i.Name[..1], Rar(i.Rarity));
        Facts(("Effect", OrNothing(Words.Effects(i.Effects))), ("Reach", i.Range > 1 ? $"shoots {i.Range} tiles far" : ""), ("Worth", $"about {Words.Num(i.Value)} gold"), ("Durability", $"{Words.Num(i.Durability)} uses until it breaks. A smith can repair it before that."));
        var ways = new List<string>();
        if (i.Recipe.Count > 0)
        {
            string recipe = RecipeText(i, true);
            if (i.CraftedWith != "") ways.Add($"[color=#ecd6a0]By hand[/color] from {recipe}, with {SkillLink(i.CraftedWith)} at level {Math.Max(1, i.CraftLevel)}.");
            if (i.SmithMakes) ways.Add($"[color=#ecd6a0]By the smith[/color] in town from {recipe}, once the smith is good enough (level {Math.Max(1, i.CraftLevel)}).");
        }
        else if (i.CraftedWith != "") ways.Add($"[color=#ecd6a0]By hand[/color] with {SkillLink(i.CraftedWith)}.");
        if (i.InChests) ways.Add($"[color=#ecd6a0]Chests[/color] of the dungeon. {(i.Rarity >= Rarity.Rare ? "The deeper the floor, the better the chance." : "")}".Trim());
        if (ways.Count == 0) ways.Add("Nobody can make it, and no chest holds it. It must come from something extraordinary.");
        Section("Where it comes from", Points(ways));
        var classes = C.Classes.Where(k => i.Kind != "" && (i.Slot == ItemSlot.Weapon ? k.Weapons : i.Slot == ItemSlot.Armor ? k.Armors : []).Contains(i.Kind)).ToList();
        PartsOf(i);
        Section("Classes that use it", string.Join(", ", classes.Select(k => Link($"class:{k.Id}", k.Name))));
        var start = C.Classes.Where(k => k.StartItems.Contains(i.Id)).ToList();
        Section("Carried from the start by", string.Join(", ", start.Select(k => Link($"class:{k.Id}", k.Name))));
        var fitting = C.Enchantments.Where(e => e.Slots.Count == 0 || e.Slots.Contains(i.Slot)).ToList();
        Section("Possible enchantments", string.Join(", ", fitting.Select(e => Link($"enchantment:{e.Id}", e.Name))));
    }

    private void EnchantmentPage(EnchantmentDef e)
    {
        Title(Words.Upper(e.Name), $"[color={Rar(e.Rarity)}]{e.Rarity}[/color] enchantment", e.Description, Rar(e.Rarity));
        Facts(("Effect", EnchantmentEffect(e)), ("Fits on", e.Slots.Count == 0 ? "weapons, armour and trinkets" : Words.List(e.Slots.Select(Words.Slot), "or")));
        Section("Where it comes from", Points(["Items in the chests of the dungeon sometimes carry one, more often on deeper floors.", "The enchanter in town adds one for gold.", "An item can carry two at most."]));
        Section("Items it fits", string.Join(", ", C.Items.Where(i => e.Slots.Count == 0 || e.Slots.Contains(i.Slot)).Select(i => Link($"item:{i.Id}", i.Name))));
    }

    private string FromText(MaterialDef m)
    {
        var lines = Forms.Where(s => s.Drops.ContainsKey(m.Id)).GroupBy(s => s.Lineage).Select(g => GroupName(g.Key)).ToList();
        return lines.Count > 0 ? $"from {Words.List(lines)}" : "found in the rock";
    }

    private void MaterialPage(MaterialDef m)
    {
        Title(m.Name, "Material", m.Description, "#ffffff", $"material:{m.Id}", m.Name == "" ? "?" : m.Name[..1]);
        Facts(("Usual price", $"{Words.Num(m.Value)} gold"));
        if (Main.World.Town != null)
        {
            var now = MakeLabel("", 15);
            _page.AddChild(now);
            Live(() => { if (Main.World.Town is { } t) now.Text = $"In {t.Name} today: {m.Value * t.PriceFactor(m.Id):0.0} gold, {t.Stock.GetValueOrDefault(m.Id)} in stock"; });
        }
        // Digging can also uncover ore and crystals; that rule is part of the simulation, not of the content.
        var from = Forms.Where(s => s.Drops.ContainsKey(m.Id)).OrderByDescending(s => s.Drops[m.Id]).Select(s => $"{SpeciesLink(s)} [color={Dim}]{Words.Num(s.Drops[m.Id])} on average[/color]").ToList();
        if (m.Id is "iron_ore" or "mana_crystal") from.Insert(0, "Sometimes found when digging through rock.");
        Section("Where it comes from", from.Count == 0 ? $"[color={Dim}]Nobody leaves it behind.[/color]" : Points(from));
        Section("Used for", Points(C.Items.Where(i => i.Recipe.ContainsKey(m.Id)).OrderBy(i => i.Value).Select(i => $"{Link($"item:{i.Id}", i.Name)} [color={Dim}]{Safe(RecipeText(i, false))}[/color]")
            .Concat(C.Components.Where(d => d.Slot != "body" && d.Material == m.Id).Select(d => $"{Link($"component:{d.Id}", d.Slot == "grip" ? $"Grip of {d.Name}" : $"Heart: {d.Name}")} [color={Dim}]{Safe(Words.Effects(d.Effects))}[/color]"))
            .Concat(C.Provisions.Where(p => p.Recipe.ContainsKey(m.Id)).OrderBy(p => p.Level).Select(p => $"{Link($"provision:{p.Id}", p.Name)} [color={Dim}]{Safe(WhatItDoes(p))}[/color]"))));
    }

    private static string TrapText(TrapDef t) => t.Effect.ToString() switch
    {
        "Damage" => $"wounds with power {Words.Num(t.Power)}", "Poison" => $"poisons with power {Words.Num(t.Power)}", "Fire" => $"burns with power {Words.Num(t.Power)}",
        "Snare" => "holds its victim in place", var e => $"{Words.Plain(e)}, power {Words.Num(t.Power)}",
    };

    private void TrapPage(TrapDef t)
    {
        Title(t.Name, "Trap, set by the dungeon", "", "#ffffff", $"trap:{t.Id}", "^", t.Color);
        Facts(("Effect", TrapText(t)), ("Appears", t.FromFloor <= 1 ? "on every floor" : $"from floor {t.FromFloor} on"), ("Works again after", $"{Words.Num(t.RearmDays)} days"), ("Price for the core", $"{Words.Num(t.Cost)} mana"));
        Section("Skills that help", string.Join(", ", C.Skills.Where(s => s.Effects.Keys.Any(k => k.ToString() == "TrapSense")).Select(s => SkillLink(s.Id))));
    }

    // ------------------------------------------------------------ classes and bloodlines

    private void ClassPage(ClassDef k)
    {
        var head = Title(k.Name, $"[color={Rar(k.Rarity)}]{k.Rarity}[/color] class of tier {k.Tier}", k.Description, Rar(k.Rarity), $"class:{k.Id}", k.Name == "" ? "?" : k.Name[..1], Rar(k.Rarity));
        var count = MakeLabel("", 15);
        head.AddChild(count);
        Live(() =>
        {
            int n = _aliveClasses.GetValueOrDefault(k.Id), rose = Main.World.ClassStats.GetValueOrDefault(k.Id);
            count.Text = $"{(n == 0 ? "Nobody has it now" : n == 1 ? "1 adventurer has it now" : $"{n} adventurers have it now")}{(rose > 0 ? $", {rose} advanced to it so far" : "")}";
            count.AddThemeColorOverride("font_color", Color.FromString(n > 0 ? Good : Dim, Colors.White));
        });
        var c = Reader?.Person?.Class != null ? Reader : null;
        var mine = c?.Person!.Class == k ? c : null;
        if (mine != null)
        {
            var line = MakeLabel("", 15, Good);
            _page.AddChild(line);
            Live(() => line.Text = $"Your selected adventurer: {mine.FullName}, level {mine.Level} of {mine.LevelCap}");
        }
        else if (c != null && c.Person!.Mastered.Contains(k)) _page.AddChild(MakeLabel($"Mastered by {c.FullName}", 15, Good));
        Facts(("Level cap", k.LevelCap.ToString()), ("Effect", OrNothing(Words.Effects(k.Effects))),
            ("Place in a party", k.Role switch { "front" => "stands in front", "back" => "fights from behind", "healer" => "heals the others", var r => Words.Plain(r) }),
            ("Weapons", Words.List(k.Weapons.Distinct().Select(Words.Plain))), ("Armour", Words.List(k.Armors.Distinct().Select(Words.Plain))),
            ("Learns", Words.List(k.Skills.Select(SkillLink))), ("Starts with", Words.List(k.StartItems.Select(i => Link($"item:{i}", (C.Items.Find(x => x.Id == i)?.Name ?? i).ToLowerInvariant())))));

        var from = C.Classes.Where(o => o.Options.Contains(k)).ToList();
        if (k.Options.Count > 0) Heading("Can advance to");
        foreach (var next in k.Options.OrderBy(n => n.Rarity))
            PathCard($"{Link($"class:{next.Id}", next.Name)}  [color={Rar(next.Rarity)}][font_size=14]{Words.Rarity(next.Rarity)}[/font_size][/color]", $"class:{next.Id}", next.Name[..1], Rar(next.Rarity), ClassNeeds(next, k), "", mine);
        if (k.Options.Count == 0) { Heading("Can advance to"); Write(_page, $"[color={Dim}]Nothing more. This is the summit.[/color]"); }
        Heading("Comes from");
        if (from.Count == 0) Write(_page, k.Weight > 0 ? "Newcomers in town can already have this class." : $"[color={Dim}]Nobody knows a way.[/color]");
        else
        {
            // The demands are the same for every class before it, so they are listed once.
            var reader = c != null && from.Contains(c.Person!.Class!) ? c : null;
            var source = reader?.Person!.Class;
            var needs = from.Count == 1 || source != null ? ClassNeeds(k, source ?? from[0]) : ClassNeeds(k, null);
            if (from.Count > 1 && source == null) needs[0] = needs[0] with { Text = $"Master one of these classes: {Words.List(from.Select(f => $"{Link($"class:{f.Id}", f.Name)} (level {f.LevelCap})"), "or")}" };
            PathCard(Words.List(from.Select(f => Link($"class:{f.Id}", f.Name)), "or"), $"class:{from[0].Id}", from[0].Name[..1], Rar(from[0].Rarity), needs, "", reader);
        }
        Section("What stays", $"[color={Dim}]Advancing starts the level again at 1 and raises the level cap. Attributes and skills stay, and so does a part of the effects of every mastered class.[/color]");
    }

    private void BloodPage(BloodlineDef b)
    {
        Title(Words.Upper(b.Name), $"Bloodline of the {Words.List(b.OnlyFor.Select(GroupLink))}", b.Description, "#ff9d7a");
        var now = MakeLabel("", 15);
        _page.AddChild(now);
        Live(() => now.Text = Main.World.Bloodlines.Find(l => l.Name == b.Name) is not { } line ? "Does not exist in this world" : line.Ended ? "The last carrier is gone" : $"{line.Living} carriers alive, at most {Math.Max(line.Peak, line.Living)} so far");
        for (int i = 0; i < b.Stages.Count; i++)
        {
            var stage = b.Stages[i];
            var skill = FindSkill(stage.Skill);
            Section($"Stage {i + 1}", $"{SkillLink(stage.Skill)}  [color={Dim}]{(skill == null ? "" : ShortEffect(skill))} per level[/color]\nAwakens in those who {Words.Deed(stage.Deed.ToString(), stage.Amount)}{(i > 0 ? " after the stage before" : "")}. The blood must be at least {Words.Num(stage.MinBlood * 100)}% pure, and thin blood needs more.");
        }
        Section("How it is passed on", $"[color={Dim}]Children of two carriers have strong blood. With a partner from outside, the blood gets thinner. Very rarely it runs strong again in a late descendant.[/color]");
    }
}
