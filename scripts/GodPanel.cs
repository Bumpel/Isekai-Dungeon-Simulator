using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;
using IsekaiSim;

namespace IsekaiDungeon;

/// <summary>The hands of a god: tools for the map on the left, and a workshop for beings of your own.</summary>
public partial class GodPanel : Control
{
    private const string Dim = Ui.Dim, Gold = Ui.Ink, Red = Ui.Bad, Green = Ui.Good;
    private static readonly Color Back = Ui.Surface with { A = 1 };
    private static readonly Look Plain = new(0.45f, 0.4f, 3, Colors.White, 0);

    public Main Main = null!;
    /// <summary>Called when a kind of creature has appeared that did not live here before.</summary>
    public Action? LineagesChanged, Opened;
    public bool IsOpen => _panel.Visible;

    /// <summary>What a tool needs: a tile, a creature, a creature that is looked at first, or nothing.</summary>
    private enum Aim { Tile, Creature, Chosen, Now, Setting }

    private sealed class Tool
    {
        public string Group = "", Name = "", Icon = "", Text = "", Verb = "Do it";
        public GodPower Power;
        public Aim Aim;
        public Action Options = () => { };
        public Func<int, int, Creature?, GodAnswer> Do = (_, _, _) => default;
        public Func<int> Radius = () => 0;
    }

    private readonly List<Tool> _tools = [];
    private Tool? _tool;
    private string _group = "Create";
    /// <summary>A being that waits for its place on the map.</summary>
    private Blueprint? _placing;
    private Creature? _placingSketch, _carried;

    // What was chosen last. Kept when another tool is used in between.
    private string _species = "goblin", _skill = "", _item = "", _rune = "", _trap = "", _mana = "", _blood = "", _gift = "", _name = "", _target = "", _lost = "";
    private string _site = "", _mood = "", _trade = "smith";
    private int _tradeLevel = 5;
    private ItemSlot _partOf = ItemSlot.Weapon;
    private string _part = "fire";
    private int _level = 1, _skillLevel = 1, _radius = 2, _coreMana = 500, _count = 1, _reach = 3;
    private double _wave = 0.7;
    private bool _only;
    private string _land = "moss";
    private CheckButton _free = null!;
    private double _strength = 0.4, _days = 5, _power = 40, _biomass = 10, _coreHealth = 0.25;
    private bool _everywhere;
    private Temper _temper;

    private PanelContainer _panel = null!;
    private HBoxContainer _groups = null!;
    private GridContainer _grid = null!;
    private Label _about = null!, _answer = null!, _faith = null!;
    private VBoxContainer _options = null!, _lasting = null!;
    private Button _do = null!, _limit = null!;
    private double _age;
    private string _lastingShown = "?";

    /// <summary>True while a click on the map belongs to a tool.</summary>
    public bool Active => _placing != null || _panel.Visible && _tool is { Aim: Aim.Tile or Aim.Creature or Aim.Chosen };

    private World World => Main.World;
    private Content Content => Main.Content;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        FillTools();
        BuildPanel();
        BuildWorkshop();
        ShowGroup("Create");
    }

    // ---------------------------------------------------------------- small helpers

    private static Label Text(string text, int size = 14, string color = "#ffffff", bool wrap = false)
    {
        var l = new Label { Text = text };
        l.AddThemeFontSizeOverride("font_size", size);
        l.AddThemeColorOverride("font_color", Color.FromString(color, Colors.White));
        if (wrap) { l.AutowrapMode = TextServer.AutowrapMode.WordSmart; l.SizeFlagsHorizontal = SizeFlags.ExpandFill; l.CustomMinimumSize = new Vector2(40, 0); }
        return l;
    }

    private static Button Push(string text, string tip, Action action)
    {
        var b = new Button { Text = text, TooltipText = tip, FocusMode = FocusModeEnum.None };
        b.Pressed += action;
        return b;
    }

    private PanelContainer Window(float l, float t, float r, float b, float x0, float y0, float x1, float y1)
    {
        var p = new PanelContainer { AnchorLeft = l, AnchorTop = t, AnchorRight = r, AnchorBottom = b, OffsetLeft = x0, OffsetTop = y0, OffsetRight = x1, OffsetBottom = y1 };
        var style = Ui.Box(Ui.Surface with { A = 0.98f }, 18, 14, 4);
        p.AddThemeStyleboxOverride("panel", style);
        AddChild(p);
        return p;
    }

    /// <summary>For the most important buttons.</summary>
    private static void Gild(Button b)
    {
        b.AddThemeStyleboxOverride("normal", Ui.Box(Ui.Raised, 12, 8));
        b.AddThemeStyleboxOverride("hover", Ui.Box(Ui.Raised with { A = 0.17f }, 12, 8));
        b.AddThemeStyleboxOverride("pressed", Ui.Box(Ui.Raised with { A = 0.24f }, 12, 8));
        b.AddThemeColorOverride("font_color", Ui.C(Ui.Ink));
    }

    private static void Clear(Node box) { foreach (var c in box.GetChildren()) { box.RemoveChild(c); c.QueueFree(); } }

    private static HBoxContainer Row(string name, params Control[] parts)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 8);
        var l = Text(name, 13, Dim);
        l.CustomMinimumSize = new Vector2(96, 0);
        row.AddChild(l);
        foreach (var p in parts) row.AddChild(p);
        return row;
    }

    /// <summary>A slider with its value behind it.</summary>
    private static HBoxContainer Slide(string name, double low, double high, double step, double value, Func<double, string> show, Action<double> set, string tip = "")
    {
        var s = new HSlider { MinValue = low, MaxValue = high, Step = step, SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ShrinkCenter, Scrollable = false, FocusMode = FocusModeEnum.None, CustomMinimumSize = new Vector2(80, 0), TooltipText = tip };
        s.SetValueNoSignal(value);
        var l = Text(show(value), 13);
        l.CustomMinimumSize = new Vector2(62, 0);
        l.HorizontalAlignment = HorizontalAlignment.Right;
        s.ValueChanged += v => { l.Text = show(v); set(v); };
        return Row(name, s, l);
    }

    /// <summary>A short list that opens on click.</summary>
    private static OptionButton Choice(IEnumerable<(string Id, string Text)> entries, string chosen, Action<string> set)
    {
        var o = new OptionButton { FocusMode = FocusModeEnum.None, SizeFlagsHorizontal = SizeFlags.ExpandFill, ClipText = true, CustomMinimumSize = new Vector2(80, 0) };
        var ids = new List<string>();
        foreach (var (id, text) in entries) { o.AddItem(text); if (id == chosen) o.Selected = ids.Count; ids.Add(id); }
        if (ids.Count > 0 && !ids.Contains(chosen)) { o.Selected = 0; set(ids[0]); }
        o.ItemSelected += i => set(ids[(int)i]);
        return o;
    }

    private static string RarityHex(Rarity r) => "#" + Hud.ColorOf(r).ToHtml(false);
    private Texture2D? Icon(string id) => id != "" && Main.Sprites.Has(id) ? Main.Sprites.Icon(id, Plain) : null;

    /// <summary>A long list with a search field. Entries without an id are headings.</summary>
    private sealed partial class Picker : VBoxContainer
    {
        public sealed record Entry(string Id, string Text, string Color = Ui.Soft, Texture2D? Icon = null, string Tip = "", bool Off = false);
        private readonly LineEdit _search = new() { PlaceholderText = "Search", ClearButtonEnabled = true };
        private readonly ItemList _list = new() { FocusMode = FocusModeEnum.None, SizeFlagsVertical = SizeFlags.ExpandFill, FixedIconSize = new Vector2I(22, 22), TextureFilter = TextureFilterEnum.Nearest };
        private List<Entry> _all = [];
        private readonly List<string> _ids = [];
        private string _chosen = "";
        public Action<string> Chosen = _ => { };

        public static Picker With(IEnumerable<Entry> entries, string chosen, Action<string> set, float height = 220)
        {
            var p = new Picker { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill };
            p._list.CustomMinimumSize = new Vector2(120, height);
            p.AddChild(p._search);
            p.AddChild(p._list);
            p._search.TextChanged += _ => p.Fill();
            p._list.ItemSelected += i => { p._chosen = p._ids[(int)i]; if (p._chosen != "") p.Chosen(p._chosen); };
            p.Chosen = set;
            p.Show(entries, chosen);
            return p;
        }

        public void Show(IEnumerable<Entry> entries, string chosen) { (_all, _chosen) = (entries.ToList(), chosen); Fill(); }

        private void Fill()
        {
            string wanted = _search.Text.Trim();
            _list.Clear();
            _ids.Clear();
            Entry? heading = null;
            foreach (var e in _all)
            {
                if (e.Id == "") { heading = e; continue; }
                if (wanted != "" && !e.Text.Contains(wanted, StringComparison.OrdinalIgnoreCase) && heading?.Text.Contains(wanted, StringComparison.OrdinalIgnoreCase) != true) continue;
                if (heading != null) { Add(heading, true); heading = null; }
                Add(e, false);
                if (e.Id != _chosen) continue;
                _list.Select(_ids.Count - 1);
            }
            if (_ids.Count == 0) Add(new Entry("", "Nothing found", Dim), true);
            Callable.From(() => { if (IsInstanceValid(_list) && _list.IsAnythingSelected()) _list.EnsureCurrentIsVisible(); }).CallDeferred();
        }

        private void Add(Entry e, bool head)
        {
            int i = _list.AddItem(e.Text, e.Icon, !head && !e.Off);
            _list.SetItemCustomFgColor(i, Color.FromString(head ? Gold : e.Off ? "#6b6e78" : e.Color, Colors.White));
            _list.SetItemTooltip(i, e.Tip);
            _ids.Add(head ? "" : e.Id);
        }
    }

    // ---- What can be chosen ----

    private string TierText(SpeciesDef s) => $"{s.Name}{(s.Tier > 0 ? $"   tier {s.Tier + 1}" : "")}";

    private IEnumerable<Picker.Entry> SpeciesEntries(int tier = 0)
    {
        foreach (var (id, members) in Content.Lineages)
        {
            var some = members.Where(m => m.Pattern == null && (tier == 0 || m.Tier + 1 == tier)).OrderBy(m => m.Origin != "").ThenBy(m => m.Tier).ToList();
            if (some.Count == 0) continue;
            yield return new Picker.Entry("", id == "people" ? "People" : members[0].Undead ? "Undead" : id.Capitalize());
            foreach (var s in some) yield return new Picker.Entry(s.Id, TierText(s), Ui.Soft, Icon(s.Id), s.Description);
        }
    }

    private IEnumerable<Picker.Entry> SkillEntries(SpeciesDef? body, Func<SkillDef, bool>? only = null)
    {
        foreach (var group in Content.Skills.Where(s => only == null || only(s)).GroupBy(s => s.Rarity).OrderBy(g => g.Key))
        {
            yield return new Picker.Entry("", group.Key.ToString());
            // What does not fit stands at the end of its group.
            foreach (var (s, problem) in group.Select(s => (s, body == null ? null : World.SkillProblem(body, s))).OrderBy(e => e.Item2 != null).ThenBy(e => e.s.Name, StringComparer.Ordinal))
            {
                yield return new Picker.Entry(s.Id, s.Name, RarityHex(s.Rarity), null, problem ?? s.Description, problem != null);
            }
        }
    }

    private IEnumerable<Picker.Entry> ItemEntries()
    {
        foreach (var group in Content.Items.GroupBy(i => i.Slot).OrderBy(g => g.Key))
        {
            yield return new Picker.Entry("", group.Key switch { ItemSlot.Weapon => "Weapons", ItemSlot.Armor => "Armour", _ => "Trinkets" });
            foreach (var i in group.OrderBy(i => i.Rarity).ThenBy(i => i.Name, StringComparer.Ordinal))
                yield return new Picker.Entry(i.Id, i.Name, RarityHex(i.Rarity), Icon($"item_{i.Id}") ?? Icon($"item_{i.Slot.ToString().ToLowerInvariant()}"), $"{i.Rarity}. {i.Description}");
        }
    }

    // ---------------------------------------------------------------- the tools

    private void FillTools()
    {
        void Add(string group, string name, string icon, GodPower power, Aim aim, string text, Func<int, int, Creature?, GodAnswer> act, Action? options = null, Func<int>? radius = null, string verb = "Do it") =>
            _tools.Add(new Tool { Group = group, Name = name, Icon = icon, Power = power, Aim = aim, Text = text, Do = act, Options = options ?? (() => { }), Radius = radius ?? (() => 0), Verb = verb });
        void Opt(Control c) => _options.AddChild(c);
        void Radius(int most) => Opt(Slide("Size", 0, most, 1, _radius = Math.Min(_radius, most), v => v == 0 ? "1 tile" : $"{2 * v + 1:0} wide", v => _radius = (int)v));
        void Floor() => Opt(Row("Where", Choice([("here", "Only the floor on the screen"), ("all", "Everywhere")], _everywhere ? "all" : "here", v => _everywhere = v == "all")));
        int Z() => _everywhere ? -1 : Main.Floor;

        Add("Create", "Creature", "goblin", GodPower.Create, Aim.Tile, "Puts a grown creature on the map. People join the guild, queens bring their colony. For everything else use the workshop above.",
            (x, y, _) => World.CreateMany(Quick(), x, y, _count), () =>
            {
                Opt(Picker.With(SpeciesEntries(), _species, id => _species = id, 170));
                Opt(Slide("How many", 1, 100, 1, _count, v => $"{v:0}", v => _count = (int)v));
                Opt(Slide("Level", 1, World.Almighty ? Blueprint.HighestLevel : 75, 1, _level, v => $"{v:0}", v => _level = (int)v));
                Opt(Row("Extra skill", Choice(SkillEntries(null).Select(e => (e.Id, e.Id == "" ? $"--- {e.Text} ---" : e.Text)).Prepend(("", "none")).Where(e => e.Item1 != "" || e.Item2 == "none"), _skill, id => _skill = id)));
                Opt(Slide("Skill level", 1, 10, 1, _skillLevel, v => $"{v:0}", v => _skillLevel = (int)v));
            });
        Add("Create", "Chest", "chest_closed", GodPower.Chest, Aim.Tile, "A chest for whoever finds it first. Monsters with hands like treasure too.",
            (x, y, _) => World.CreateChest(x, y, _item, _rune), () =>
            {
                Opt(Picker.With(ItemEntries().Prepend(new("surprise", "A surprise", Gold)), _item == "" ? "surprise" : _item, id => _item = id == "surprise" ? "" : id, 200));
                Opt(Row("Enchantment", Choice(Content.Enchantments.Select(e => (e.Id, $"{e.Name} ({e.Rarity.ToString().ToLowerInvariant()})")).Prepend(("", "none")), _rune, id => _rune = id)));
            });
        Add("Create", "Trap", "trap_spike_pit", GodPower.Trap, Aim.Tile, "A trap on a free tile. Those who grew up on this floor will mostly notice it.",
            (x, y, _) => World.CreateTrap(_trap, x, y), () => Opt(Row("Kind", Choice(Content.Traps.Select(t => (t.Id, t.Name)), _trap, id => _trap = id))));
        Add("Create", "New soul", "item_sage_eye", GodPower.Reincarnate, Aim.Creature, "Somebody who already lives suddenly remembers a life in another world. It will think, learn fast, and keep a gift.",
            (_, _, c) => World.GiveSoul(c!, _gift), () => Opt(Row("Gift", Choice(GiftChoices(null), _gift, id => _gift = id))));
        Add("Create", "Souls", "wraith", GodPower.Reincarnate, Aim.Setting, "A setting of this world: how often souls from another world find their own way here, into a newborn or a newcomer.",
            (_, _, _) => default, () => Opt(Row("How often", Choice([("0", "Never"), ("0.3", "Once in some years"), ("1", "About once a year"), ("4", "Several times a year"), ("20", "All the time")],
                Nearest(World.SoulsPerYear, [0, 0.3, 1, 4, 20]), v => World.SoulsPerYear = double.Parse(v, System.Globalization.CultureInfo.InvariantCulture)))));

        Add("Bless", "Heal", "icon_heal", GodPower.Heal, Aim.Creature, "Health, food and mana. Ends poison, plague and curses.", (_, _, c) => World.Heal(c!));
        Add("Bless", "Level up", "item_lucky_coin", GodPower.Level, Aim.Creature, "Raises the level, up to the limit of the form or class.", (_, _, c) => World.GiveLevels(c!, _level), () => Opt(Slide("Levels", 1, 20, 1, _level = Math.Min(_level, 20), v => $"+{v:0}", v => _level = (int)v)));
        Add("Bless", "Give skill", "item_mana_ring", GodPower.Skill, Aim.Creature, "A skill as a gift. The body must be able to hold it, and unique skills have one holder.",
            (_, _, c) => _skill == "" ? new GodAnswer(false, "Choose a skill first") : World.GiveSkill(c!, _skill, _skillLevel), () =>
            {
                Opt(Picker.With(SkillEntries(null), _skill, id => _skill = id, 190));
                Opt(Slide("Level", 1, 10, 1, _skillLevel, v => $"{v:0}", v => _skillLevel = (int)v));
            });
        Add("Bless", "Change a part", "item_moon_pendant", GodPower.Enchant, Aim.Creature, "Another heart or another grip for what it carries. The thing keeps its name and its history.",
            (_, _, c) => World.ChangePart(c!, _partOf, _part), () =>
            {
                Opt(Row("On its", Choice([("Weapon", "weapon"), ("Armor", "armour"), ("Trinket", "trinket")], _partOf.ToString(), id => _partOf = Enum.Parse<ItemSlot>(id))));
                Opt(Row("Part", Choice(Content.Components.Where(d => d.Slot != "body").Select(d => (d.Id, d.Slot == "grip" ? $"Grip of {d.Name}" : $"Heart: {d.Name}")), _part, id => _part = id)));
            });
        Add("Bless", "Teach a trade", "trade_smith", GodPower.Skill, Aim.Creature, "Smithing, alchemy, runes or cooking, as if they had done it for years.",
            (_, _, c) => World.TeachTrade(c!, _trade, _tradeLevel), () =>
            {
                Opt(Row("Trade", Choice(Content.Trades.Select(t => (t.Id, t.Name)), _trade, id => _trade = id)));
                Opt(Slide("Level", 1, 20, 1, _tradeLevel, v => $"{v:0}", v => _tradeLevel = (int)v));
            });
        Add("Bless", "Evolve", "cocoon", GodPower.Evolve, Aim.Chosen, "Click a creature to see what it can become. It evolves at once, even if it has not earned it yet.",
            (_, _, c) => World.Evolve(c!, _target), () =>
            {
                var c = Main.Selected;
                var ways = c?.Species.Evolutions.Where(e => e.Target != null && World.OriginFits(c, e)).GroupBy(e => e.To).Select(g => g.OrderByDescending(e => World.CanEvolve(c, e)).First()).ToList() ?? [];
                if (c == null) { Opt(Text("Nobody is selected.", 13, Dim)); return; }
                if (ways.Count == 0) { Opt(Text($"{c.FullName} cannot evolve any further.", 13, Dim, true)); return; }
                Opt(Picker.With(ways.Select(e => new Picker.Entry(e.To, $"{TierText(e.Target!)}{(World.CanEvolve(c, e) ? "   earned" : "")}", World.CanEvolve(c, e) ? Green : Ui.Soft, Icon(e.To), e.Target!.Description)).Prepend(new("chance", "Let chance decide", Gold)), "chance", id => _target = id == "chance" ? "" : id, 150));
                _target = "";
            }, verb: "Evolve");
        Add("Bless", "Biomass", "mat_slime_gel", GodPower.Biomass, Aim.Creature, "Raw material for a better body. The creature decides what it grows.", (_, _, c) => World.GiveBiomass(c!, _biomass), () => Opt(Slide("Amount", 5, 100, 5, _biomass, v => $"{v:0}", v => _biomass = v)));
        Add("Bless", "Bloodline", "item_heart_amulet", GodPower.Bloodline, Aim.Creature, "Wakes the next power in its blood. Whoever has no special blood receives some, and passes it on.",
            (_, _, c) => World.AwakenBloodline(c!, _blood), () => Opt(Row("Blood", Choice(Content.Bloodlines.Select(b => (b.Id, b.Name.Capital())).Prepend(("", "Its own, or what fits")), _blood, id => _blood = id))));
        Add("Bless", "Element", "mana_fire_0", GodPower.Attune, Aim.Creature, "Makes a kind of mana a part of it.", (_, _, c) => World.AttuneTo(c!, _mana == "pure" ? "" : _mana), () => Opt(Row("Mana", Choice(Content.ManaKinds.Select(m => (m.Id, m.Name)), _mana, id => _mana = id))));
        Add("Bless", "Give item", "item_iron_sword", GodPower.GiveItem, Aim.Creature, "Puts something into its hands. What it held before falls down.", (_, _, c) => _item == "" ? new GodAnswer(false, "Choose an item first") : World.GiveItem(c!, _item), () => Opt(Picker.With(ItemEntries(), _item, id => _item = id)));
        Add("Bless", "Enchant", "item_ember_staff", GodPower.Enchant, Aim.Creature, "Writes magic into what it carries.", (_, _, c) => World.EnchantItems(c!, _rune), () => Opt(Row("Magic", Choice(Content.Enchantments.Select(e => (e.Id, e.Name)).Prepend(("", "Let chance decide")), _rune, id => _rune = id))));
        Add("Bless", "Repair", "sign_smithy", GodPower.Repair, Aim.Creature, "Everything it carries is like new.", (_, _, c) => World.RepairItems(c!));
        Add("Bless", "Name", "sign_guild", GodPower.Name, Aim.Creature, "A name from a god is a gift: the first one makes its bearer stronger.", (_, _, c) => World.NameCreature(c!, _name), () =>
        {
            var e = new LineEdit { Text = _name, PlaceholderText = "A name nobody has carried yet", MaxLength = 24, SizeFlagsHorizontal = SizeFlags.ExpandFill };
            e.TextChanged += t => _name = t;
            Opt(Row("Name", e));
        });
        Add("Bless", "Strengthen", "item_pathfinder_charm", GodPower.Strengthen, Aim.Creature, "Almost half as strong again, for some days.", (_, _, c) => World.Strengthen(c!, _days), Days);
        Add("Bless", "Carry", "icon_carry", GodPower.Carry, Aim.Tile, "Click somebody, then the place. You can change the floor in between.", CarryClick);
        Add("Bless", "Resurrect", "item_potion", GodPower.Resurrect, Aim.Tile, "Click a dead body. The same creature lives again, with all it knew and carried.", (x, y, _) => World.Resurrect(x, y));

        Add("Curse", "Smite", "item_flame_blade", GodPower.Smite, Aim.Tile, "Lightning. Hurts everyone around the place, even in burrows.", (x, y, _) => World.Smite(x, y, _radius, _power), () => { Radius(6); Opt(Slide("Force", 5, 500, 5, _power, v => $"{v:0}", v => _power = v)); }, () => _radius);
        Add("Curse", "Poison", "icon_poison", GodPower.Poison, Aim.Creature, "Nearly deadly. A strong or lucky one survives it.", (_, _, c) => World.PoisonCreature(c!));
        Add("Curse", "Weaken", "icon_flee", GodPower.Weaken, Aim.Creature, "Takes almost half of its strength, for some days.", (_, _, c) => World.Weaken(c!, _days), Days);
        Add("Curse", "Forget", "icon_sleep", GodPower.Forget, Aim.Chosen, "Click a creature and choose which skill it loses. What it did to learn it is forgotten too.",
            (_, _, c) => _lost == "" ? new GodAnswer(false, "Choose a skill first") : World.TakeSkill(c!, _lost), () =>
            {
                _lost = "";
                if (Main.Selected is not { } c) { Opt(Text("Nobody is selected.", 13, Dim)); return; }
                if (c.Skills.Count == 0) { Opt(Text($"{c.FullName} knows nothing it could forget.", 13, Dim, true)); return; }
                Opt(Picker.With(c.Skills.OrderByDescending(s => s.Def.Rarity).Select(s => new Picker.Entry(s.Def.Id, $"{s.Def.Name} {s.Level}", RarityHex(s.Def.Rarity), null, s.Def.Description)), "", id => _lost = id, 160));
            }, verb: "Take it away");
        Add("Curse", "Break", "held_axe", GodPower.BreakItems, Aim.Creature, "Breaks everything it carries.", (_, _, c) => World.BreakItems(c!));
        Add("Curse", "Undead", "human_skeleton", GodPower.RaiseUndead, Aim.Tile, "Click a dead body. Something will stand up.", (x, y, _) => World.RaiseUndead(x, y));

        Add("Land", "Open", "cave_floor_0", GodPower.OpenRock, Aim.Tile, "Turns rock into open ground, starting from a cave. The outer walls hold.", (x, y, _) => World.OpenRock(x, y, _radius), () => Radius(World.Almighty ? 24 : 8), () => _radius);
        Add("Land", "Close", "cave_rock_0", GodPower.CloseRock, Aim.Tile, "Lets rock grow. Never on top of somebody, and never so that a part of the floor is cut off.", (x, y, _) => World.CloseRock(x, y, _radius), () => Radius(World.Almighty ? 24 : 8), () => _radius);
        Add("Land", "Mana", "mana_water_0", GodPower.Mana, Aim.Tile, "Bends a ley line. Mana changes what grows here and who lives here.", (x, y, _) => World.ShapeMana(x, y, _radius, _mana, _strength), () =>
        {
            Radius(14);
            Opt(Row("Kind", Choice(Content.ManaKinds.Select(m => (m.Id, m.Name)).Prepend(("pure", "Pure mana")).Prepend(("", "Leave as it is")), _mana, id => _mana = id)));
            Opt(Slide("Strength", -1, 1, 0.1, _strength, v => $"{v:+0.0;-0.0;0}", v => _strength = v));
        }, () => _radius);
        Add("Land", "Moss", "moss_3", GodPower.Moss, Aim.Tile, "Food for the small ones.", (x, y, _) => World.ShapeMoss(x, y, _radius, 0.6), () => Radius(14), () => _radius);
        Add("Land", "Wither", "moss_1", GodPower.Moss, Aim.Tile, "Takes the moss away.", (x, y, _) => World.ShapeMoss(x, y, _radius, -0.6), () => Radius(14), () => _radius);

        Add("Land", "Biome", "prop_fern_0", GodPower.Moss, Aim.Tile, "Turns the ground into another landscape. Who is at home there will come, and stay.", (x, y, _) => World.ShapeLand(x, y, _radius, _land), () =>
        {
            Radius(World.Almighty ? 40 : 14);
            Opt(Row("Landscape", Choice(Content.Biomes.Select(b => (b.Id, b.Name)), _land, id => _land = id)));
        }, () => _radius);
        Add("Land", "Place", "place_star_window", GodPower.OpenRock, Aim.Tile, "Builds a special place: a library, an arena, a door to somewhere else.", (x, y, _) => World.MakePlace(x, y, _site), () =>
        {
            if (!Content.Places.Exists(p => p.Id == _site)) _site = Content.Places.FirstOrDefault()?.Id ?? "";
            Opt(Row("What", Choice(Content.Places.Select(p => (p.Id, p.Name)), _site, id => _site = id)));
        }, () => 5);
        Add("Land", "Unmake", "fx_burst_1", GodPower.Smite, Aim.Tile, "Takes creatures out of the world: no bodies, no grief, no memory.", (x, y, _) => World.Unmake(x, y, _radius, _only && Main.Selected is { } like ? like.Species.Id : ""), () =>
        {
            Radius(World.Almighty ? 40 : 8);
            Opt(Row("Who", Choice([("all", "Everybody there"), ("same", Main.Selected is { } c ? $"Only {c.Species.Name.ToLowerInvariant()}, like the selected one" : "Only the kind that is selected")], _only ? "same" : "all", v => _only = v == "same")));
            if (Main.Selected is { Alive: true } kind) Opt(Push($"Unmake every {kind.Species.Name.ToLowerInvariant()} of this world", "All of them, on every floor", () => Say(World.UnmakeKind(kind.Species.Id))));
        }, () => _radius);

        Add("Core", "Feed", "core_5", GodPower.CoreMana, Aim.Now, "Mana for the dungeon core. It will know what to do with it.", (_, _, _) => World.ChangeCoreMana(_coreMana), () => Opt(Slide("Mana", 100, World.Almighty ? 100000 : 10000, 100, _coreMana, v => $"{v:0}", v => _coreMana = (int)v)), verb: "Feed the core");
        Add("Core", "Drain", "core_1", GodPower.CoreMana, Aim.Now, "Drinks from the dungeon core.", (_, _, _) => World.ChangeCoreMana(-_coreMana), () => Opt(Slide("Mana", 100, 10000, 100, _coreMana, v => $"{v:0}", v => _coreMana = (int)v)), verb: "Drain the core");
        Add("Core", "Mend", "item_potion", GodPower.CoreHealth, Aim.Now, "Closes cracks in the dungeon core.", (_, _, _) => World.ChangeCoreHealth(_coreHealth), () => Opt(Slide("Health", 0.05, 1, 0.05, _coreHealth, v => $"{v:P0}", v => _coreHealth = v)), verb: "Mend the core");
        Add("Core", "Crack", "held_pickaxe", GodPower.CoreHealth, Aim.Now, "Hurts the dungeon core. One crack too many destroys it.", (_, _, _) => World.ChangeCoreHealth(-_coreHealth), () => Opt(Slide("Damage", 0.05, 1, 0.05, _coreHealth, v => $"{v:P0}", v => _coreHealth = v)), verb: "Crack the core");
        Add("Core", "Character", "mat_mana_crystal", GodPower.CoreTemper, Aim.Now, "Decides what the core likes to spend its mana on.", (_, _, _) => World.ChangeTemper(_temper), TemperOption, verb: "Change its character");
        Add("Core", "New floor", "stairs_down", GodPower.CoreFloor, Aim.Now, "The next floor opens below everything else, at once and for free. The core sinks into it.", (_, _, _) => World.GrowFloor(), verb: "Grow a floor now");
        Add("Core", "Shatter", "trap_fire_rune", GodPower.CoreShatter, Aim.Now, "Ends the core. The dungeon slowly loses its mana and begins to die.", (_, _, _) => World.ShatterTheCore(), verb: "Shatter the core");
        Add("Core", "New core", "dungeon_core", GodPower.CoreForm, Aim.Now, "Gives a dungeon without a core a new heart.", (_, _, _) => World.FormCore(_temper), TemperOption, verb: "Let a core form");

        Add("World", "Plague", "plague_rat", GodPower.Plague, Aim.Now, "Spreads from body to body for about a week. Some survive.", (_, _, _) => World.Unleash(GodPower.Plague, Z()), Floor, verb: "Let it break out");
        Add("World", "Famine", "field_0", GodPower.Famine, Aim.Now, "The moss withers for five days. The small starve first, then those who eat them.", (_, _, _) => World.Unleash(GodPower.Famine, Z()), Floor, verb: "Let it wither");
        Add("World", "Storm", "mana_wind_0", GodPower.ManaStorm, Aim.Now, "Three days of lightning. Afterwards the ley lines are somewhere else.", (_, _, _) => World.Unleash(GodPower.ManaStorm, Z()), Floor, verb: "Raise the storm");
        Add("World", "Quake", "cave_wall_1", GodPower.Earthquake, Aim.Now, "Rock falls, walls burst open, and it trembles again for two days.", (_, _, _) => World.Unleash(GodPower.Earthquake, Z()), Floor, verb: "Shake the earth");
        Add("World", "Mana wave", "mana_dark_0", GodPower.ManaStorm, Aim.Now, "Mana wells up at the bottom and climbs like a tide. The strong rise with it.", (_, _, _) => World.CallWave(_wave, Math.Min(_reach, World.Floors.Count - 1)), () =>
        {
            Opt(Slide("Strength", 0.1, 1.2, 0.05, _wave, v => World.WaveName(v), v => _wave = v));
            Opt(Slide("Rises to", 0, World.Floors.Count - 1, 1, Math.Min(_reach, World.Floors.Count - 1), v => World.FloorText((int)v), v => _reach = (int)v));
        }, verb: "Let it rise");
        Add("World", "Mood", "mood_glow_bloom", GodPower.Blessings, Aim.Now, "Something comes over a whole floor for some days: darkness, flowers, a truce, a restless night.", (_, _, _) => World.CallMood(_mood, Z()), () =>
        {
            Floor();
            if (!Content.Moods.Exists(m => m.Id == _mood)) _mood = Content.Moods.FirstOrDefault()?.Id ?? "";
            Opt(Row("What", Choice(Content.Moods.Select(m => (m.Id, m.Name)), _mood, id => _mood = id)));
        }, verb: "Let it come");
        Add("World", "Stampede", "dire_rat", GodPower.Stampede, Aim.Now, "The monsters of the first floor go mad and storm the town. It will survive, but not everybody in it.", (_, _, _) => World.StartStampede(), verb: "Drive them up");
        Add("World", "Blessings", "water_0", GodPower.Blessings, Aim.Now, "Two days of warm rain. It heals, lets everything grow, and leaves some gifts.", (_, _, _) => World.Unleash(GodPower.Blessings, Z()), Floor, verb: "Let it rain");
        Add("World", "Heroes", "human", GodPower.Heroes, Aim.Now, "Four masters walk into the town and go down. If a demon lord lives, they come for its head.", (_, _, _) => World.SummonHeroes(), verb: "Call them");
        Add("World", "Demon", "lich", GodPower.DemonLord, Aim.Now, "One terrible creature of a kind that lives here awakes on the deepest floor. Everybody will feel it.", (_, _, _) => World.AwakenDemonLord(_target), () =>
        {
            _target = "";
            Opt(Row("Who", Choice(World.DemonForms().Select(s => (s.Id, s.Name)).Prepend(("", "Let chance decide")), "", id => _target = id)));
        }, verb: "Awaken it");

        void Days() => Opt(Slide("Days", 1, 40, 1, _days, v => $"{v:0}", v => _days = v));
        void TemperOption() => Opt(Row("Character", Choice(Enum.GetValues<Temper>().Select(t => (((int)t).ToString(), World.TemperText(t).Capital())), ((int)_temper).ToString(), v => _temper = (Temper)int.Parse(v))));
    }

    /// <summary>The quick way to a creature: a kind, a level and perhaps a skill.</summary>
    private Blueprint Quick()
    {
        var b = new Blueprint { Species = _species, Level = _level, Unbound = World.Almighty };
        if (_skill != "") b.Skills.Add(new BlueprintSkill { Id = _skill, Level = _skillLevel });
        return b;
    }

    /// <summary>True for tools that go on working while the mouse is drawn over the map.</summary>
    public bool Paints => Active && _placing == null && _tool is { Aim: Aim.Tile, Group: "Land" };

    private static string Nearest(double value, double[] steps) => steps.MinBy(s => Math.Abs(s - value)).ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>The strong gifts. Those the body cannot hold are left out.</summary>
    private IEnumerable<(string, string)> GiftChoices(SpeciesDef? body) => Content.Skills.Where(g => g.Gift && g.Rarity >= Rarity.Rare && (body == null || World.SkillProblem(body, g) == null))
        .OrderBy(g => g.Rarity).ThenBy(g => g.Name, StringComparer.Ordinal).Select(g => (g.Id, $"{g.Name} ({g.Rarity.ToString().ToLowerInvariant()})")).Prepend(("", "none"));

    private GodAnswer CarryClick(int x, int y, Creature? hit)
    {
        if (_carried is not { Alive: true })
        {
            if (hit == null) return new GodAnswer(false, "Click a creature first");
            _carried = hit;
            Main.Select(hit);
            return new GodAnswer(true, $"You hold {hit.FullName}. Where to?");
        }
        var a = World.Carry(_carried, x, y);
        if (a.Done) _carried = null;
        return a;
    }

    // ---------------------------------------------------------------- the panel

    private void BuildPanel()
    {
        _panel = Window(0, 0, 0, 1, Hud.Edge + Hud.FloorsWidth + 8, Hud.Edge + Hud.Row + 8, Hud.Edge + Hud.FloorsWidth + 8 + 392, -Hud.Edge);
        _panel.Visible = false;
        var box = new VBoxContainer();
        box.AddThemeConstantOverride("separation", 6);
        _panel.AddChild(box);
        var head = new HBoxContainer();
        var title = Text("God mode", 20);
        title.AddThemeFontOverride("font", Ui.SerifBold);
        title.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        head.AddChild(title);
        _faith = Text("", 13, Gold);
        head.AddChild(_faith);
        _limit = new CheckButton { Text = "Faith", TooltipText = "Limited power: every deed costs faith. Faith grows with the number of people and in dramatic times.", FocusMode = FocusModeEnum.None };
        _limit.Toggled += on => { World.FaithLimited = on; ShowAbout(); };
        _free = new CheckButton { Text = "No limits", TooltipText = "Put anything anywhere: monsters into the town, queens into the smallest cave, any skill into any body, levels up to 200. What cannot be done as asked is done as near as possible.", FocusMode = FocusModeEnum.None };
        _free.Toggled += on => { World.Almighty = on; Settings.Almighty = on; Choose(_tool); if (_workshop.Visible) { _b.Unbound = on; ShowTab(); } };
        head.AddChild(_free);
        head.AddChild(_limit);
        head.AddChild(SignButton.Make(Sign.Close, "Key: H", Toggle));
        box.AddChild(head);

        var workshop = Push("Create your own being", "Any monster or person, with looks, skills, equipment and a soul of your choice", OpenWorkshop);
        workshop.CustomMinimumSize = new Vector2(0, 44);
        workshop.AddThemeFontSizeOverride("font_size", 17);
        workshop.Icon = Icon("cocoon");
        workshop.ExpandIcon = true;
        workshop.TextureFilter = TextureFilterEnum.Nearest;
        Gild(workshop);
        box.AddChild(workshop);

        _groups = new HBoxContainer();
        _groups.AddThemeConstantOverride("separation", 3);
        foreach (var g in new[] { "Create", "Bless", "Curse", "Land", "Core", "World" })
        {
            var b = Push(g, "", () => ShowGroup(g));
            b.ToggleMode = true;
            b.Name = g;
            b.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            b.AddThemeFontSizeOverride("font_size", 13);
            _groups.AddChild(b);
        }
        box.AddChild(_groups);
        _grid = new GridContainer { Columns = 5 };
        _grid.AddThemeConstantOverride("h_separation", 4);
        _grid.AddThemeConstantOverride("v_separation", 4);
        box.AddChild(_grid);
        _lasting = new VBoxContainer();
        box.AddChild(_lasting);
        var without = Push("And if I had done nothing?", "Lets the same world run once more without you, and shows what would be different", () => Main.Follow("other"));
        without.AddThemeFontSizeOverride("font_size", 13);
        box.AddChild(without);
        _about = Text("", 13, Ui.Soft, true);
        box.AddChild(_about);
        var scroll = new ScrollContainer { SizeFlagsVertical = SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        _options = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill };
        scroll.AddChild(_options);
        box.AddChild(scroll);
        _do = Push("", "", DoNow);
        _do.ClipText = true;
        Gild(_do);
        box.AddChild(_do);
        _answer = Text("", 14, Gold, true);
        box.AddChild(_answer);
    }

    public void Toggle()
    {
        _panel.Visible = !_panel.Visible;
        if (_panel.Visible) Opened?.Invoke();
        if (!_panel.Visible) { PutAway(); _workshop.Visible = false; }
        else { _free.SetPressedNoSignal(World.Almighty); ShowGroup(_group); }
    }

    /// <summary>A new or loaded world: nothing from the old one may stay in the hand.</summary>
    public void WorldChanged()
    {
        _carried = null;
        _placing = null;
        _answer.Text = "";
        _lastingShown = "?";
        _limit.SetPressedNoSignal(World.FaithLimited);
        World.Almighty = Settings.Almighty;
        _free.SetPressedNoSignal(World.Almighty);
        if (World.Core != null) _temper = World.Core.Temper;
        Choose(null);
        if (_workshop.Visible) ShowTab();
    }

    private void ShowGroup(string group)
    {
        _group = group;
        foreach (var b in _groups.GetChildren().Cast<Button>()) b.SetPressedNoSignal(b.Name == group);
        Clear(_grid);
        foreach (var t in _tools.Where(t => t.Group == group))
        {
            var b = new Button
            {
                Text = t.Name, TooltipText = t.Text, FocusMode = FocusModeEnum.None, ToggleMode = true, Icon = Icon(t.Icon), ExpandIcon = true, IconAlignment = HorizontalAlignment.Center, VerticalIconAlignment = VerticalAlignment.Top,
                CustomMinimumSize = new Vector2(71, 58), ClipText = true, TextureFilter = TextureFilterEnum.Nearest,
            };
            b.AddThemeFontSizeOverride("font_size", 11);
            b.SetMeta("tool", t.Name);
            b.Pressed += () => Choose(_tool == t ? null : t);
            _grid.AddChild(b);
        }
        Choose(null);
    }

    private void Choose(Tool? tool)
    {
        _tool = tool;
        _placing = null;
        _carried = null;
        foreach (var b in _grid.GetChildren().Cast<Button>()) b.SetPressedNoSignal(tool != null && b.GetMeta("tool").AsString() == tool.Name);
        ShowOptions();
        ShowAbout();
    }

    private void ShowOptions()
    {
        Clear(_options);
        _tool?.Options();
    }

    private void ShowAbout()
    {
        _about.Text = _placing != null ? $"Click the place for {(_placing.Name != "" ? _placing.Name : "your being")}. Hold Shift to place more than one. Escape puts it away."
            : _tool == null ? "Choose a tool. Escape puts it away."
            : _tool.Text + (World.FaithLimited && _tool.Aim != Aim.Setting ? $" Usually costs about {World.GodCost(_tool.Power):0.#} faith." : "");
        _do.Visible = _placing == null && _tool is { Aim: Aim.Now or Aim.Creature or Aim.Chosen };
        ShowTarget();
    }

    private Creature? _shownTarget;
    private void ShowTarget()
    {
        _shownTarget = Main.Selected;
        if (_tool == null || !_do.Visible) return;
        _do.Disabled = _tool.Aim != Aim.Now && Main.Selected is not { Alive: true };
        _do.Text = _tool.Aim == Aim.Now ? _tool.Verb : Main.Selected is { Alive: true } c ? $"{(_tool.Aim == Aim.Chosen ? _tool.Verb : _tool.Name)}: {c.FullName}" : "Click a creature on the map";
    }

    private void Say(GodAnswer a)
    {
        _answer.Text = a.Text;
        _answer.AddThemeColorOverride("font_color", Color.FromString(a.Done ? Gold : Red, Colors.White));
    }

    private void DoNow()
    {
        if (_tool == null || _tool.Aim is Aim.Creature or Aim.Chosen && Main.Selected is not { Alive: true }) return;
        Act(_tool, 0, 0, Main.Selected);
    }

    private void Act(Tool tool, int x, int y, Creature? c)
    {
        int floors = World.Floors.Count, lineages = Main.LivingLineages.Count;
        Main.Other.Before(World, tool.Name.ToLowerInvariant());
        var a = tool.Do(x, y, c);
        Say(a);
        if (!a.Done) return;
        // Show who came out of it, except where many clicks follow each other.
        if (tool.Power is GodPower.Create or GodPower.RaiseUndead or GodPower.Resurrect or GodPower.Heroes or GodPower.DemonLord && World.LastCreated is { Alive: true } born)
        {
            if (tool.Aim == Aim.Now) Main.SelectById(born.Id); else Main.Select(born);
        }
        if (tool.Aim == Aim.Chosen) ShowOptions();
        if (World.Floors.Count > floors) Main.ShowFloor(World.Floors.Count - 1);
        if (Main.LivingLineages.Count != lineages) LineagesChanged?.Invoke();
        _lastingShown = "?";
        ShowTarget();
    }

    /// <summary>World coordinates; y includes the floors above. True if the click belonged to a tool.</summary>
    public bool HandleMapClick(int x, int y, Creature? hit)
    {
        if (!Active) return false;
        if (_placing != null) { PlaceBeing(x, y); return true; }
        var tool = _tool!;
        if (tool.Aim == Aim.Tile) { Act(tool, x, y, hit); return true; }
        if (hit == null) { Say(new GodAnswer(false, "Nobody is there. Click a creature")); return true; }
        bool other = Main.Selected != hit;
        Main.Select(hit);
        if (tool.Aim == Aim.Chosen) { if (other) ShowOptions(); ShowTarget(); return true; } // choose first, then the button
        Act(tool, x, y, hit);
        return true;
    }

    private void PlaceBeing(int x, int y)
    {
        int lineages = Main.LivingLineages.Count;
        Main.Other.Before(World, "a being of your own");
        var a = World.CreateBeing(_placing!, x, y);
        Say(a);
        if (!a.Done) return;
        if (Main.LivingLineages.Count != lineages) LineagesChanged?.Invoke();
        if (World.LastCreated is { } born) { Main.SelectById(born.Id); Main.Following = true; }
        if (Input.IsKeyPressed(Key.Shift)) { Main.Following = false; return; }
        _placing = null;
        ShowAbout();
    }

    /// <summary>Puts away what is in the hand. False if it was empty.</summary>
    private bool PutAway()
    {
        if (_placing == null && _tool == null) return false;
        Choose(null);
        return true;
    }

    public override void _UnhandledKeyInput(InputEvent e)
    {
        if (e is not InputEventKey { Pressed: true, Echo: false } key) return;
        bool used = false;
        if (key.Keycode == Key.H) { Toggle(); used = true; }
        else if (key.Keycode == Key.Escape && _workshop.Visible) { _workshop.Visible = false; used = true; }
        else if (key.Keycode == Key.Escape && _panel.Visible) used = PutAway();
        if (used) GetViewport().SetInputAsHandled();
    }

    /// <summary>A click beside a text field ends typing, so that the keys belong to the game again.</summary>
    public override void _Input(InputEvent e)
    {
        if (e is InputEventMouseButton { Pressed: true } b && GetViewport().GuiGetFocusOwner() is LineEdit edit && IsAncestorOf(edit) && !edit.GetGlobalRect().HasPoint(b.Position)) edit.ReleaseFocus();
        if (e is InputEventKey { Pressed: true, Keycode: Key.Escape } && GetViewport().GuiGetFocusOwner() is LineEdit typing && IsAncestorOf(typing)) { typing.ReleaseFocus(); GetViewport().SetInputAsHandled(); }
    }

    public override void _Process(double delta)
    {
        if (_picture.IsVisibleInTree()) _picture.QueueRedraw();
        // Only as tall as needed while no tool with settings is chosen.
        _panel.AnchorBottom = _options.GetChildCount() > 0 ? 1 : 0;
        _panel.OffsetBottom = _options.GetChildCount() > 0 ? -Hud.Edge : _panel.OffsetTop + _panel.GetCombinedMinimumSize().Y;
        _age += delta;
        if (_age < 0.25 || !_panel.Visible) return;
        _age = 0;
        _faith.Text = World.FaithLimited ? $"{World.Faith:0} of {World.MostFaith:0}" : "";
        if (_shownTarget != Main.Selected)
        {
            if (_tool?.Aim == Aim.Chosen) ShowOptions();
            ShowTarget();
        }
        ShowLasting();
    }

    /// <summary>What a god has set in motion and what still goes on.</summary>
    private void ShowLasting()
    {
        var now = _group == "World" ? World.Calamities.ToList() : [];
        string Line(Calamity k) => $"{World.CalamityName(k.Kind)[2..].Trim().Capital()}, {(k.Floor < 0 ? "everywhere" : World.FloorText(k.Floor))}{(k.Retreating ? ", running home" : $", {Math.Max(0, (k.Until - World.TickCount) / (double)World.Def.TicksPerDay):0.0} days left")}";
        string all = string.Join("\n", now.Select(Line));
        if (all == _lastingShown) return;
        _lastingShown = all;
        Clear(_lasting);
        foreach (var k in now)
        {
            var row = new HBoxContainer();
            var l = Text(Line(k), 13, Gold);
            l.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            l.ClipText = true;
            row.AddChild(l);
            if (!k.Retreating) row.AddChild(Push("End it", "", () => { Say(World.Calm(k.Kind)); _lastingShown = "?"; }));
            _lasting.AddChild(row);
        }
    }

    // ---------------------------------------------------------------- on the map

    /// <summary>Shows where a click would work. The map passes the tile under the mouse and a way to place tiles on the screen.</summary>
    public void DrawPreview(MapView map, Vector2I tile, Func<float, float, Vector2> place)
    {
        if (!Active || tile.X < 0 || tile.Y < 0 || tile.X >= World.W || tile.Y >= World.H || World.FloorOf(tile.Y) != map.Floor) return;
        float zoom = map.Zoom;
        var middle = place(tile.X, tile.Y);
        var box = Vector2.One * zoom;
        if (_placing != null || _tool is { Aim: Aim.Tile })
        {
            int radius = _placing != null ? 0 : _tool!.Radius();
            bool rock = _tool?.Power == GodPower.OpenRock && _placing == null;
            foreach (int t in World.GodArea(tile.X, tile.Y, radius))
            {
                bool fits = World.Almighty && !rock || World.Rock[t] == rock || _tool?.Power == GodPower.Mana && _placing == null;
                map.DrawRect(new Rect2(place(t % World.W, t / World.W) - box / 2, box), fits ? new Color(1, 0.9f, 0.5f, 0.28f) : new Color(1, 0.35f, 0.3f, radius == 0 ? 0.4f : 0.12f));
            }
            map.DrawRect(new Rect2(middle - box / 2, box), new Color(1, 0.95f, 0.7f, 0.9f), false, 1.5f);
            if (_placingSketch != null && _placing != null) CreatureArt.Draw(Main.Sprites, map, _placingSketch, middle, Math.Max(zoom, 18), 0.75f, 1, false);
            if (_carried != null) CreatureArt.Draw(Main.Sprites, map, _carried, middle, zoom, 0.6f, 1, false);
            return;
        }
        // For creatures: a hand's width around the mouse.
        map.DrawArc(middle, Math.Max(zoom * 0.9f, 10), 0, Mathf.Tau, 24, _tool!.Group == "Curse" ? new Color(1, 0.45f, 0.4f, 0.9f) : new Color(1, 0.9f, 0.5f, 0.9f), 1.5f);
    }

    /// <summary>The sign of a soul from another world: a small star beside the head.</summary>
    public static void DrawStar(CanvasItem target, Vector2 middle, float tile)
    {
        float r = Math.Clamp(tile * 0.3f, 3, 11);
        var p = middle + new Vector2(-tile * 0.5f, -tile * 0.6f);
        var points = new Vector2[8];
        for (int i = 0; i < 8; i++) points[i] = p + Vector2.FromAngle(i * Mathf.Pi / 4 - Mathf.Pi / 2) * (i % 2 == 0 ? r : r * 0.36f);
        target.DrawCircle(p, r * 1.05f, new Color(0.45f, 0.75f, 1, 0.25f));
        target.DrawColoredPolygon(points, new Color(0.82f, 0.95f, 1));
    }

    // ================================================================ the workshop

    private PanelContainer _workshop = null!;
    private Blueprint _b = new();
    private Creature? _sketch;
    private readonly Rng _dice = new((ulong)DateTime.Now.Ticks); // only for ideas, the world has its own
    private Control _picture = null!;
    private RichTextLabel _facts = null!;
    private Label _problem = null!, _notes = null!;
    private LineEdit _beingName = null!, _beingTitle = null!;
    private Button _placeIt = null!, _soul = null!;
    private HBoxContainer _tabs = null!;
    private VBoxContainer _page = null!;
    private string _tab = "Kind";
    private int _tier;

    /// <summary>Where creations are kept. Can be changed for tests.</summary>
    public static string Folder = ProjectSettings.GlobalizePath("user://creations");

    private SpeciesDef Kind => Content.Species.Find(s => s.Id == _b.Species) ?? Content.Species[0];

    private void BuildWorkshop()
    {
        // Darkens everything behind it, because nothing else can be done while it is open.
        var shade = new ColorRect { Color = new Color(0, 0, 0, 0.55f), MouseFilter = MouseFilterEnum.Stop, Visible = false };
        shade.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(shade);
        _workshop = Window(0.5f, 0.5f, 0.5f, 0.5f, -560, -370, 560, 370);
        _workshop.VisibilityChanged += () => shade.Visible = _workshop.Visible;
        _workshop.Visible = false;
        var box = new VBoxContainer();
        box.AddThemeConstantOverride("separation", 8);
        _workshop.AddChild(box);
        var head = new HBoxContainer();
        var title = Text("Create your own being", 20);
        title.AddThemeFontOverride("font", Ui.SerifBold);
        title.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        head.AddChild(title);
        head.AddChild(Push("Surprise me", "A completely random being", () => Take(World.RandomBlueprint(_dice))));
        head.AddChild(Push("Another of this kind", "Keeps the kind and rolls everything else", () => Take(World.RandomBlueprint(_dice, _b.Species))));
        head.AddChild(Push("Ordinary", "Keeps the kind and makes it an average one", () => Take(Average(_b.Species))));
        head.AddChild(SignButton.Make(Sign.Close, "Key: Escape", () => _workshop.Visible = false));
        box.AddChild(head);

        var middle = new HBoxContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
        middle.AddThemeConstantOverride("separation", 14);
        box.AddChild(middle);
        var left = new VBoxContainer { CustomMinimumSize = new Vector2(300, 0) };
        left.AddThemeConstantOverride("separation", 6);
        middle.AddChild(left);
        _picture = new Control { ClipContents = true, CustomMinimumSize = new Vector2(300, 190), TextureFilter = TextureFilterEnum.Nearest };
        _picture.Draw += DrawBeing;
        left.AddChild(_picture);
        left.AddChild(Push("New hair, clothes and patterns", "Rolls the details of its looks", () => { _b.Look = _dice.Between(1, 999_999); Changed(); }));
        _beingName = new LineEdit { PlaceholderText = "Chosen by nature", MaxLength = 24, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _beingName.TextChanged += t => { _b.Name = t; Changed(); };
        left.AddChild(Row("Name", _beingName));
        _beingTitle = new LineEdit { PlaceholderText = "none, or: Brave", MaxLength = 30, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _beingTitle.TextChanged += t => { _b.Title = t; Changed(); };
        left.AddChild(Row("Title", _beingTitle));
        _soul = new CheckButton { Text = "Isekai: a soul from another world", FocusMode = FocusModeEnum.None, TooltipText = "It remembers another life, can think and speak, learns fast, and brings a gift" };
        _soul.Toggled += on => { _b.Isekai = on; if (on && _b.Gift == "") _b.Gift = _dice.Pick(GiftChoices(Kind).Skip(1).Select(g => g.Item1).DefaultIfEmpty("").ToList()); if (on) _tab = "Soul"; ShowTab(); };
        left.AddChild(_soul);
        _facts = new RichTextLabel { BbcodeEnabled = true, SizeFlagsVertical = SizeFlags.ExpandFill, FocusMode = FocusModeEnum.None };
        _facts.AddThemeFontSizeOverride("normal_font_size", 13);
        left.AddChild(_facts);

        var right = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        right.AddThemeConstantOverride("separation", 8);
        middle.AddChild(right);
        _tabs = new HBoxContainer();
        _tabs.AddThemeConstantOverride("separation", 3);
        foreach (var t in new[] { "Kind", "Looks", "Talents", "Skills", "Body", "Equipment", "Powers", "Life", "Soul", "Collection" })
        {
            var b = Push(t, "", () => { _tab = t; ShowTab(); });
            b.ToggleMode = true;
            b.Name = t;
            b.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            _tabs.AddChild(b);
        }
        right.AddChild(_tabs);
        var scroll = new ScrollContainer { SizeFlagsVertical = SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        _page = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill };
        _page.AddThemeConstantOverride("separation", 7);
        scroll.AddChild(_page);
        right.AddChild(scroll);

        _notes = Text("", 13, "#ffb851", true);
        box.AddChild(_notes);
        var foot = new HBoxContainer();
        foot.AddThemeConstantOverride("separation", 8);
        _problem = Text("", 14, Red, true);
        foot.AddChild(_problem);
        foot.AddChild(Push("Save to collection", "Keeps this being for other worlds", SaveBeing));
        _placeIt = Push("Place it in the world", "Then click on the map", () =>
        {
            _placing = _b.Clone();
            _placingSketch = World.Sketch(Content, _placing);
            _tool = null;
            foreach (var b in _grid.GetChildren().Cast<Button>()) b.SetPressedNoSignal(false);
            Clear(_options);
            _workshop.Visible = false;
            _panel.Visible = true;
            _answer.Text = "";
            ShowAbout();
        });
        _placeIt.CustomMinimumSize = new Vector2(190, 38);
        _placeIt.AddThemeFontSizeOverride("font_size", 16);
        Gild(_placeIt);
        foot.AddChild(_placeIt);
        box.AddChild(foot);
    }

    public void OpenWorkshop()
    {
        _panel.Visible = true;
        Choose(null);
        if (_b.Species == "" || !Content.Species.Exists(s => s.Id == _b.Species)) Take(World.RandomBlueprint(_dice)); else ShowTab();
        _workshop.Visible = true;
    }

    private Blueprint Average(string speciesId)
    {
        var s = Content.Species.Find(o => o.Id == speciesId) ?? Content.Species[0];
        var b = new Blueprint { Species = s.Id, Female = true, AgeDays = s.MaturityDays * 1.05, Shade = 0.45, Hue = 0.4, Look = _dice.Between(1, 999_999), Size = 1, Growth = 1, Strength = 1, Endurance = 1, Agility = 1, Magic = 1, Mind = 1, Spirit = 1, Bravery = 0.5, Curiosity = 0.5, Sociability = 0.5 };
        if (s.Lineage == "people" && Content.Classes.Find(k => k.Tier == 1) is { } k) (b.Class, b.Gold, b.Motive) = (k.Id, 40, "gold");
        return b;
    }

    private void Take(Blueprint b)
    {
        _b = b;
        _notes.Text = "";
        ShowTab();
    }

    /// <summary>Keeps what fits and tells what does not.</summary>
    private void ChangeKind(string id)
    {
        if (id == _b.Species) return;
        bool wasPerson = Kind.Lineage == "people";
        _b.Species = id;
        _b.AgeDays = Kind.MaturityDays * 1.05;
        if (Kind.Lineage == "people" && !wasPerson) { var a = Average(id); (_b.Class, _b.Gold, _b.Motive) = (a.Class, a.Gold, a.Motive); }
        if (Kind.Lineage != "people") (_b.Class, _b.Motive) = ("", "");
        if (Kind.Lineage == "people" || Kind.Undead) _b.CoreRank = 0;
        if (_b.Home is "town" or "colony") _b.Home = "";
        var notes = _b.Clean(Content);
        _notes.Text = notes.Count == 0 ? "" : $"Left out: {string.Join(". ", notes)}";
        Changed();
    }

    /// <summary>Something has been changed: new picture, new numbers.</summary>
    private void Changed()
    {
        _b.Unbound = World.Almighty;
        _sketch = World.Sketch(Content, _b);
        _picture.QueueRedraw();
        string? no = World.BeingProblem(_b);
        _problem.Text = no ?? "";
        _placeIt.Disabled = no != null;
        var c = _sketch;
        var s = c.Species;
        string Dimmed(string t) => $"[color={Dim}]{t}[/color]";
        string sex = s.Caste != "" || s.Reproduction.Mode == "split" ? "" : c.Female ? "Female " : "Male ";
        _facts.Text = $"{(c.Adult ? "" : "Young ")}{sex}{c.Kind}, tier {c.Rung}\n{(c.Person?.Class is { } k ? $"{k.Name} of rank {c.Person.RankName}\n" : "")}Level {c.Level} of {c.LevelCap}\n"
            + $"{Dimmed("Strength")} {c.Strength:0.0}  {Dimmed("Endurance")} {c.Endurance:0.0}  {Dimmed("Agility")} {c.Agility:0.0}\n{Dimmed("Magic")} {c.Magic:0.0}  {Dimmed("Mind")} {c.Mind:0.0}  {Dimmed("Spirit")} {c.Spirit:0.0}\n"
            + $"{Dimmed("Health")} {c.MaxHp:0}  {Dimmed("Mana")} {c.MaxMp:0}  {Dimmed("Threat")} {c.Threat:0}\n"
            + (c.Skills.Count > 0 ? $"{Dimmed("Skills")} {string.Join(", ", c.Skills.OrderByDescending(o => o.Def.Rarity).Select(o => $"[color={RarityHex(o.Def.Rarity)}]{o.Def.Name}[/color] {o.Level}"))}\n" : "")
            + (c.Items.Count > 0 ? $"{Dimmed("Carries")} {string.Join(", ", c.Items.Select(i => $"[color={RarityHex(i.Def.Rarity)}]{i.FullName}[/color]"))}" : "");
    }

    private void DrawBeing()
    {
        var all = new Rect2(Vector2.Zero, _picture.Size);
        _picture.DrawRect(all, Ui.Sunken);
        _picture.DrawRect(all, _b.Isekai ? new Color(0.55f, 0.82f, 1, 0.7f) : new Color(1, 1, 1, 0.12f), false, 2);
        if (_sketch == null) return;
        float grown = (float)((0.5 + 0.5 * _sketch.Maturity) * Math.Clamp(_sketch.Genes.Size, 0.6, 1.6));
        var middle = all.GetCenter() + new Vector2(0, 8);
        if (_sketch.Attunement != null) _picture.DrawCircle(middle, 78, Color.FromString(_sketch.Attunement.Color, Colors.White) with { A = 0.05f + 0.1f * (float)_sketch.AttunementStrength });
        if (!CreatureArt.Draw(Main.Sprites, _picture, _sketch, middle, 84, 1, grown, false))
            _picture.DrawString(ThemeDB.FallbackFont, middle + new Vector2(-30, 40), _sketch.Species.Symbol, HorizontalAlignment.Left, -1, 110, Color.FromString(_sketch.Species.Color, Colors.White));
        if (_b.Isekai) DrawStar(_picture, middle + new Vector2(-40, -28), 60);
    }

    private void ShowTab()
    {
        foreach (var b in _tabs.GetChildren().Cast<Button>())
        {
            b.Visible = b.Name != "Life" || Kind.Lineage == "people" || Kind.Caste != "";
            if (b.Name == _tab && !b.Visible) _tab = "Kind";
        }
        foreach (var b in _tabs.GetChildren().Cast<Button>()) b.SetPressedNoSignal(b.Name == _tab);
        if (_beingName.Text != _b.Name) _beingName.Text = _b.Name;
        if (_beingTitle.Text != _b.Title) _beingTitle.Text = _b.Title;
        _soul.SetPressedNoSignal(_b.Isekai);
        Clear(_page);
        switch (_tab)
        {
            case "Kind": KindPage(); break;
            case "Looks": LooksPage(); break;
            case "Talents": TalentPage(); break;
            case "Skills": SkillPage(); break;
            case "Body": BodyPage(); break;
            case "Equipment": ItemPage(); break;
            case "Powers": PowerPage(); break;
            case "Life": LifePage(); break;
            case "Soul": SoulPage(); break;
            default: CollectionPage(); break;
        }
        Changed();
    }

    private void Put(Control c) => _page.AddChild(c);
    private static string Percent(double v) => $"{v:P0}";

    private void KindPage()
    {
        var picker = Picker.With(SpeciesEntries(_tier), _b.Species, id => { ChangeKind(id); ShowTab(); }, 330);
        Put(Row("Tier", Choice(new[] { ("0", "All tiers") }.Concat(Enumerable.Range(1, 5).Select(t => (t.ToString(), $"Only tier {t}"))), _tier.ToString(), v => { _tier = int.Parse(v); picker.Show(SpeciesEntries(_tier), _b.Species); })));
        Put(picker);
        Put(Text(Kind.Description, 13, Dim, true));
        int cap = _b.Unbound ? Blueprint.HighestLevel : Content.Classes.Find(k => k.Id == _b.Class)?.LevelCap ?? Kind.LevelCap;
        Put(Slide("Level", 1, cap, 1, _b.Level, v => $"{v:0} of {cap}", v => { _b.Level = (int)v; Changed(); }));
        if (Kind.Caste == "" && Kind.Reproduction.Mode != "split") Put(Row("Sex", Choice([("f", "Female"), ("m", "Male")], _b.Female == false ? "m" : "f", v => { _b.Female = v == "f"; Changed(); })));
        double year = World.Def.DaysPerYear, low = Kind.Lineage == "people" ? Kind.MaturityDays : 0;
        Put(Slide("Age", low, Kind.LifespanDays * 0.95, Math.Max(0.5, Kind.LifespanDays / 200), _b.AgeDays ?? Kind.MaturityDays, v => v > 5 * year ? $"{v / year:0} years" : $"{v:0} days", v => { _b.AgeDays = v; Changed(); }, $"Grown up after {Kind.MaturityDays:0} days, lives about {Kind.LifespanDays:0}"));
    }

    private void LooksPage()
    {
        Put(Slide("Shade", 0, 1, 0.01, _b.Shade ?? 0.45, Percent, v => { _b.Shade = v; Changed(); }, "Light or dark skin, fur or slime"));
        Put(Slide("Hue", 0, 1, 0.01, _b.Hue ?? 0.4, Percent, v => { _b.Hue = v; Changed(); }, "The colour itself, where the kind has several"));
        Put(Slide("Size", 0.7, 1.6, 0.05, _b.Size ?? 1, Percent, v => { _b.Size = v; Changed(); }, "Large bodies are stronger and need more food"));
        Put(Push("New hair, clothes and patterns", "", () => { _b.Look = _dice.Between(1, 999_999); Changed(); }));
        Put(Text("Children inherit shade, hue and size. Hair, clothes and patterns belong to this one alone.", 13, Dim, true));
        Put(new HSeparator());
        Put(Text("Character", 15));
        Put(Slide("Bravery", 0, 1, 0.01, _b.Bravery ?? 0.5, v => v < 0.33 ? "timid" : v < 0.67 ? "careful" : "brave", v => { _b.Bravery = v; Changed(); }));
        Put(Slide("Curiosity", 0, 1, 0.01, _b.Curiosity ?? 0.5, v => v < 0.33 ? "settled" : v < 0.67 ? "watchful" : "curious", v => { _b.Curiosity = v; Changed(); }));
        Put(Slide("Company", 0, 1, 0.01, _b.Sociability ?? 0.5, v => v < 0.33 ? "solitary" : v < 0.67 ? "calm" : "social", v => { _b.Sociability = v; Changed(); }));
    }

    private void TalentPage()
    {
        Put(Text("100 % is normal for its kind. Up to 160 % of strength, endurance and agility is passed on to children.", 13, Dim, true));
        void Talent(string name, double low, double? value, Action<double> set, string tip) => Put(Slide(name, low, _b.Highest, 0.05, value ?? 1, Percent, v => { set(v); Changed(); }, tip));
        Talent("Strength", Blueprint.Least, _b.Strength, v => _b.Strength = v, "Damage, and digging");
        Talent("Endurance", Blueprint.Least, _b.Endurance, v => _b.Endurance = v, "Health and resistance");
        Talent("Agility", Blueprint.Least, _b.Agility, v => _b.Agility = v, "Hitting and dodging");
        Talent("Magic", 1, _b.Magic, v => _b.Magic = v, "Spells and mana");
        Talent("Mind", 1, _b.Mind, v => _b.Mind = v, "Learning, tools and free skill slots");
        Talent("Spirit", 1, _b.Spirit, v => _b.Spirit = v, "Mana, and strength of will");
        Put(Slide("Growth", 0.6, 1.6, 0.05, _b.Growth ?? 1, Percent, v => { _b.Growth = v; Changed(); }, "How much every level is worth"));
    }

    private void SkillPage()
    {
        var chosen = new VBoxContainer();
        Put(Text($"Chosen skills, {_b.Skills.Count} of {_b.SkillRoom}", 15));
        Put(chosen);
        foreach (var x in _b.Skills)
        {
            var def = Content.Skills.Find(s => s.Id == x.Id)!;
            var row = Slide(def.Name, 1, 10, 1, x.Level, v => $"level {v:0}", v => { x.Level = (int)v; Changed(); }, def.Description);
            var label = (Label)row.GetChild(0);
            label.CustomMinimumSize = new Vector2(170, 0);
            label.AddThemeColorOverride("font_color", Hud.ColorOf(def.Rarity));
            row.AddChild(Push("Remove", "", () => { _b.Skills.Remove(x); ShowTab(); }));
            chosen.AddChild(row);
        }
        if (_b.Skills.Count == 0) chosen.AddChild(Text("None yet. What its kind can do by nature comes by itself.", 13, Dim));
        Put(new HSeparator());
        Put(Text("Click to add. Grey ones do not fit this body or already have a holder.", 13, Dim, true));
        var own = Kind.SkillDefsPublic(Content);
        Put(Picker.With(SkillEntries(Kind, s => s.Id != World.SoulSkill && !own.Contains(s.Id) && !_b.Skills.Exists(x => x.Id == s.Id)), "", id =>
        {
            if (_b.Skills.Count >= _b.SkillRoom) { _notes.Text = "No more skills fit into this head."; return; }
            _b.Skills.Add(new BlueprintSkill { Id = id, Level = 1 });
            ShowTab();
        }, 300));
    }

    private void BodyPage()
    {
        if (_b.Unbound)
        {
            // A god without limits borrows from other bodies.
            var more = Content.Parts.Where(p => !Kind.Parts.Contains(p) && !_b.Parts.Exists(x => x.Id == p.Id)).OrderBy(p => p.Name, StringComparer.Ordinal).Select(p => (p.Id, p.Name)).Prepend(("", "choose"));
            Put(Row("Borrow a part", Choice(more, "", id => { if (id == "") return; _b.Parts.Add(new BlueprintPart { Id = id, Level = 1 }); Callable.From(ShowTab).CallDeferred(); })));
        }
        else if (Kind.Parts.Count == 0) { Put(Text($"{Kind.Name} cannot reshape its body.", 14, Dim)); return; }
        foreach (var def in Kind.Parts.Concat(_b.Unbound ? _b.Parts.Select(x => Content.Parts.Find(p => p.Id == x.Id)).OfType<PartDef>().Where(p => !Kind.Parts.Contains(p)) : []).ToList())
        {
            var part = _b.Parts.Find(p => p.Id == def.Id);
            Put(Slide(def.Name, 0, def.MaxLevel, 1, part?.Level ?? 0, v => v == 0 ? "natural" : $"level {v:0}", v =>
            {
                part = _b.Parts.Find(p => p.Id == def.Id);
                if (v == 0) { if (part != null) _b.Parts.Remove(part); }
                else if (part == null) _b.Parts.Add(part = new BlueprintPart { Id = def.Id, Level = (int)v }); else part.Level = (int)v;
                part?.Mutations.RemoveAll(m => def.Mutations.Find(o => o.Id == m)!.At > (int)v);
                Callable.From(ShowTab).CallDeferred(); // other mutations may be possible now
            }));
            if (part == null) continue;
            foreach (var step in def.Mutations.Where(m => m.At <= part.Level).GroupBy(m => m.At))
                Put(Row($"   at {step.Key}", Choice(step.Select(m => (m.Id, m.Name)).Prepend(("", "no mutation")), part.Mutations.Find(m => step.Any(o => o.Id == m)) ?? "", id =>
                {
                    part.Mutations.RemoveAll(m => step.Any(o => o.Id == m));
                    if (id != "") part.Mutations.Add(id);
                    Changed();
                })));
        }
    }

    private void ItemPage()
    {
        if (!Kind.UsesItems && !_b.Unbound) { Put(Text($"{Kind.Name} has no hands for weapons and armour.", 14, Dim)); return; }
        var k = Content.Classes.Find(c => c.Id == _b.Class);
        if (_b.Items.Count == 0 && k != null) Put(Text("Without a choice it brings the usual things of its class.", 13, Dim, true));
        foreach (var slot in Enum.GetValues<ItemSlot>())
        {
            Put(Text(slot switch { ItemSlot.Weapon => "Weapon", ItemSlot.Armor => "Armour", _ => "Trinket" }, 15));
            var item = _b.Items.Find(i => Content.Items.Find(d => d.Id == i.Id)?.Slot == slot);
            var pick = Choice(Content.Items.Where(i => i.Slot == slot && (k == null || _b.Unbound || World.Suits(k, i))).OrderBy(i => i.Rarity).ThenBy(i => i.Name, StringComparer.Ordinal).Select(i => (i.Id, $"{i.Name} ({i.Rarity.ToString().ToLowerInvariant()})")).Prepend(("", "nothing")), item?.Id ?? "", id =>
            {
                _b.Items.RemoveAll(i => Content.Items.Find(d => d.Id == i.Id)?.Slot == slot);
                if (id != "") _b.Items.Add(new BlueprintItem { Id = id, Quality = item?.Quality ?? 1, Enchantments = item?.Enchantments ?? [] });
                ShowTab();
            });
            Put(Row("Item", pick));
            if (item == null) continue;
            Put(Slide("Quality", 0.5, 2, 0.05, item.Quality, v => v < 0.8 ? "poor" : v > 1.25 ? $"fine {v:P0}" : Percent(v), v => { item.Quality = v; Changed(); }));
            var runes = Content.Enchantments.Where(e => e.Slots.Count == 0 || e.Slots.Contains(slot)).Select(e => (e.Id, $"{e.Name} ({e.Rarity.ToString().ToLowerInvariant()})")).Prepend(("", "none")).ToList();
            for (int n = 0; n < 2; n++)
            {
                string now = item.Enchantments.ElementAtOrDefault(n) ?? "", other = item.Enchantments.ElementAtOrDefault(1 - n) ?? "";
                if (n == 1 && item.Enchantments.Count == 0) break;
                Put(Row(n == 0 ? "Enchantment" : "And", Choice(runes.Where(r => r.Item1 == "" || r.Item1 != other), now, id =>
                {
                    item.Enchantments.Remove(now);
                    if (id != "") item.Enchantments.Add(id);
                    ShowTab();
                })));
            }
        }
    }

    private void PowerPage()
    {
        if (Kind.Conceptual)
        {
            Put(Text("Concept", 15));
            Put(Row("Part of", Choice(Content.Concepts.Select(k => (k.Id, k.Name)).Prepend(("", "chance decides")), _b.Concept, id => { _b.Concept = id; ShowTab(); })));
            if (Content.Concepts.Find(k => k.Id == _b.Concept) is { } idea) Put(Text(idea.Description, 13, Dim, true));
            Put(new HSeparator());
        }
        Put(Text("Element", 15));
        Put(Row("Mana", Choice(Content.ManaKinds.Select(m => (m.Id, m.Name)).Prepend(("", "none")), _b.Mana, id => { _b.Mana = id; ShowTab(); })));
        if (_b.Mana != "") Put(Slide("Strength", 0.1, 1, 0.05, _b.ManaStrength, Percent, v => { _b.ManaStrength = v; Changed(); }));
        Put(new HSeparator());
        Put(Text("Bloodline", 15));
        var lines = Content.Bloodlines.Where(b => Content.Matches(Kind, b.OnlyFor)).ToList();
        if (lines.Count == 0) Put(Text($"No known bloodline flows in {Kind.Name}.", 13, Dim));
        else
        {
            Put(Row("Blood", Choice(lines.Select(b => (b.Id, b.Name.Capital())).Prepend(("", "ordinary")), _b.Bloodline, id => { _b.Bloodline = id; ShowTab(); })));
            if (lines.Find(b => b.Id == _b.Bloodline) is { } line)
            {
                Put(Slide("Purity", 0.1, 1, 0.05, _b.BloodStrength, Percent, v => { _b.BloodStrength = v; Changed(); }));
                Put(Slide("Awake", 0, line.Stages.Count, 1, _b.BloodStage, v => v == 0 ? "asleep" : $"stage {v:0}", v => { _b.BloodStage = (int)v; Changed(); }));
                Put(Text(line.Description, 13, Dim, true));
            }
        }
        if ((Kind.Lineage == "people" || Kind.Undead) && !_b.Unbound) return;
        Put(new HSeparator());
        Put(Text("Monster core", 15));
        string[] names = ["none", "faint", "dim", "clear", "bright", "radiant", "sovereign"];
        Put(Slide("Core", 0, 6, 1, _b.CoreRank, v => names[(int)v], v => { _b.CoreRank = (int)v; Changed(); }));
    }

    private void LifePage()
    {
        bool person = Kind.Lineage == "people";
        var homes = person ? new[] { ("", "The guild of the town, if there is one"), ("wild", "Alone in the wild") } : new[] { ("", Kind.Colony != null ? "Founds a colony of its own" : "The nearest colony, if there is one"), ("wild", "Alone in the wild") };
        Put(Row("Lives in", Choice(homes, _b.Home == "wild" ? "wild" : "", id => { _b.Home = id; ShowTab(); })));
        if (!person) return;
        Put(Row("Class", Choice(Content.Classes.OrderBy(k => k.Tier).ThenBy(k => k.Name, StringComparer.Ordinal).Select(k => (k.Id, $"Tier {k.Tier}: {k.Name}")), _b.Class, id =>
        {
            _b.Class = id;
            var notes = _b.Clean(Content);
            _notes.Text = notes.Count == 0 ? "" : $"Left out: {string.Join(". ", notes)}";
            ShowTab();
        })));
        if (Content.Classes.Find(k => k.Id == _b.Class) is { } now)
        {
            Put(Text(now.Description, 13, Dim, true));
            Put(Slide("Level", 1, _b.Unbound ? Blueprint.HighestLevel : now.LevelCap, 1, _b.Level, v => $"{v:0} of {(_b.Unbound ? Blueprint.HighestLevel : now.LevelCap)}", v => { _b.Level = (int)v; Changed(); }));
        }
        if (_b.Home == "wild") { Put(Text("Lives as a hermit: no guild, no gold, and dinner has to be hunted.", 13, Dim, true)); return; }
        Put(Row("Rank", Choice(Enumerable.Range(0, 7).Select(r => (r.ToString(), World.RankName(r))), _b.Rank.ToString(), v => { _b.Rank = int.Parse(v); Changed(); })));
        Put(Slide("Gold", 0, 5000, 10, _b.Gold ?? 40, v => $"{v:0}", v => { _b.Gold = v; Changed(); }));
        var motive = new LineEdit { Text = _b.Motive, PlaceholderText = "gold, fame, revenge ...", MaxLength = 40, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        motive.TextChanged += t => _b.Motive = t;
        Put(Row("Came for", motive));
    }

    private void SoulPage()
    {
        if (!_b.Isekai)
        {
            Put(Text("Switch on \"Isekai\" on the left to give this body a soul from another world.\n\nIt will remember another life, think in words, learn twice as fast and be able to use tools. It carries a gift, its story stands in its life, and a small star marks it on the map.", 14, Ui.Soft, true));
            return;
        }
        if (Kind.Undead) Put(Text("Even a dead body can be a home, if nobody else wants it.", 13, Dim, true));
        Put(Text("The gift", 15));
        Put(Picker.With(SkillEntries(Kind, s => s.Gift && s.Rarity >= Rarity.Rare).Prepend(new("no", "No gift. It is hard enough", Dim)), _b.Gift == "" ? "no" : _b.Gift, id => { _b.Gift = id == "no" ? "" : id; Changed(); }, 260));
        Put(Text("What does it remember?", 15));
        var story = new LineEdit { Text = _b.Story, PlaceholderText = "Leave empty and fate will write the story", MaxLength = 300, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        story.TextChanged += t => _b.Story = t;
        Put(story);
    }

    // ---- The collection ----

    private string _file = "", _sure = "";

    private static List<string> Files() => Directory.Exists(Folder) ? Directory.GetFiles(Folder, "*.json").OrderBy(f => Path.GetFileNameWithoutExtension(f), StringComparer.OrdinalIgnoreCase).ToList() : [];

    private void SaveBeing()
    {
        string name = _b.Name != "" ? _b.Name : _sketch?.Kind ?? "Being";
        if (_b.Title != "") name += $" the {_b.Title}";
        name = string.Concat(name.Split(Path.GetInvalidFileNameChars())).Trim(' ', '.');
        if (name == "") name = "Being";
        try
        {
            Directory.CreateDirectory(Folder);
            string file = Path.Combine(Folder, name + ".json");
            string text = _b.ToJson();
            // Never replace a different being that has the same name.
            for (int i = 2; File.Exists(file) && File.ReadAllText(file) != text; i++) file = Path.Combine(Folder, $"{name} {i}.json");
            File.WriteAllText(file, text);
            _file = file;
            _notes.Text = $"Saved as {Path.GetFileNameWithoutExtension(file)}.";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { _notes.Text = $"Saving failed: {e.Message}"; }
        if (_tab == "Collection") ShowTab();
    }

    private void Read(string text)
    {
        var b = Blueprint.FromJson(text, Content, out var notes);
        if (b != null) { _b = b; _tab = "Kind"; ShowTab(); }
        _notes.Text = b == null ? $"{notes[0]}." : notes.Count > 0 ? $"Left out: {string.Join(". ", notes)}." : "";
    }

    private void LoadBeing(string file)
    {
        try
        {
            if (new FileInfo(file).Length > 200_000) { _notes.Text = "This file is far too large for one being."; return; }
            Read(File.ReadAllText(file));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { _notes.Text = $"It cannot be read: {e.Message}"; }
    }

    private void CollectionPage()
    {
        var files = Files();
        if (!files.Contains(_file)) _file = files.FirstOrDefault() ?? "";
        if (files.Count == 0) Put(Text("Nothing here yet. \"Save to collection\" keeps the being you are working on.", 14, Dim, true));
        else Put(Picker.With(files.Select(f => new Picker.Entry(f, Path.GetFileNameWithoutExtension(f), Tip: f)), _file, f => { (_file, _sure) = (f, ""); }, 380));
        var row = new HBoxContainer();
        var load = Push("Load", "", () => LoadBeing(_file));
        var delete = Push(_sure != "" && _sure == _file ? "Really delete?" : "Delete", "Moves the file to the recycle bin", () =>
        {
            if (_sure != _file) { _sure = _file; ShowTab(); return; }
            _sure = "";
            var error = OS.MoveToTrash(_file);
            _notes.Text = error == Error.Ok ? $"{Path.GetFileNameWithoutExtension(_file)} is in the recycle bin." : $"Deleting failed: {error}";
            ShowTab();
        });
        load.Disabled = delete.Disabled = _file == "";
        row.AddChild(load);
        row.AddChild(delete);
        row.AddChild(Push("Open folder", Folder, () => { Directory.CreateDirectory(Folder); OS.ShellOpen(Folder); }));
        Put(row);
        Put(new HSeparator());
        Put(Text("Share a being by sending its file, or as text:", 13, Dim, true));
        var share = new HBoxContainer();
        share.AddChild(Push("Copy as text", "Puts the being you are working on into the clipboard", () => { DisplayServer.ClipboardSet(_b.ToJson()); _notes.Text = "Copied. Paste it wherever you like."; }));
        share.AddChild(Push("Paste from text", "Reads a being from the clipboard", () => Read(DisplayServer.ClipboardGet())));
        Put(share);
    }

    // ---------------------------------------------------------------- checking without a person

    /// <summary>For screenshots: "workshop", or the name of a tool.</summary>
    public void Demo(string what)
    {
        _panel.Visible = true;
        if (what.StartsWith("workshop"))
        {
            OpenWorkshop();
            if (what.Split(':') is { Length: > 1 } parts) { if (parts.Length > 2) Take(World.RandomBlueprint(new Rng(5), parts[2])); _tab = parts[1]; if (_tab == "Soul") { _b.Isekai = true; } ShowTab(); }
            return;
        }
        if (_tools.Find(t => t.Name == what) is not { } tool) return;
        ShowGroup(tool.Group);
        Choose(tool);
    }

    /// <summary>Uses the panel like a player would. Returns what went wrong.</summary>
    public List<string> SelfTest()
    {
        var wrong = new List<string>();
        void Check(bool ok, string what) { if (!ok) wrong.Add(what); }
        string home = Folder;
        Folder = Path.Combine(Path.GetTempPath(), "isekai_creations_" + Guid.NewGuid().ToString("N"));
        bool free = World.Almighty;
        World.Almighty = false; // the rules of nature are what is tested here
        try
        {
            foreach (var t in _tools) { ShowGroup(t.Group); Choose(t); Check(t.Icon == "" || Main.Sprites.Has(t.Icon), $"no picture {t.Icon}"); }
            Choose(null);
            Check(!Active, "nothing chosen, but active");
            int n = 0;
            foreach (var id in Content.Species.Where(s => s.Pattern == null).Select(s => s.Id))
            {
                Take(World.RandomBlueprint(_dice, id));
                // All pages of all kinds at once would need more memory than most computers have: every page is only freed after the frame.
                if (n++ % 15 == 0) foreach (var tab in _tabs.GetChildren().Cast<Button>().Select(b => b.Name.ToString()).ToList()) { _tab = tab; ShowTab(); }
                Check(_problem.Text == "", $"{id}: {_problem.Text}");
            }
            Take(World.RandomBlueprint(_dice, "ogre"));
            _b.Name = "Panel Test";
            SaveBeing();
            SaveBeing();
            Check(Files().Count == 1, "saving twice makes two files");
            string kept = _b.ToJson();
            ChangeKind("rat");
            Check(_b.Items.Count == 0 && _problem.Text == "", "a rat keeps the club of an ogre");
            LoadBeing(_file);
            Check(_b.ToJson() == kept, "loading changes a being");
            Read("{ nonsense");
            Check(_notes.Text != "" && _b.ToJson() == kept, "a broken text replaces the being");
            _placeIt.EmitSignal(BaseButton.SignalName.Pressed);
            Check(Active && !_workshop.Visible, "placing does not start");
            int tile = Enumerable.Range(World.W * World.FloorHeight, 9000).First(i => !World.Rock[i]);
            HandleMapClick(tile % World.W, tile / World.W, null);
            Check(Main.Selected?.Name == "Panel Test" && Main.Following && !Active, "the being is not selected and followed");
        }
        catch (Exception e) { wrong.Add(e.ToString()); }
        finally { if (Directory.Exists(Folder)) Directory.Delete(Folder, true); Folder = home; World.Almighty = free; }
        return wrong;
    }
}

internal static class GodPanelTools
{
    public static string Capital(this string s) => s == "" ? s : char.ToUpperInvariant(s[0]) + s[1..];
    /// <summary>Ids of the skills a kind has by nature.</summary>
    public static HashSet<string> SkillDefsPublic(this SpeciesDef s, Content content) => s.Skills.Where(id => content.Skills.Exists(k => k.Id == id)).ToHashSet();
}
