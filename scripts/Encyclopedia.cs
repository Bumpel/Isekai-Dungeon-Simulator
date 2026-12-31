using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using IsekaiSim;
using Words = IsekaiDungeon.EncyclopediaWords;

namespace IsekaiDungeon;

/// <summary>
/// A book about everything in the world: evolution trees, skills, body parts, mana, items, classes and species.
/// All of it comes from the loaded content, so mods appear by themselves. Nothing is built before it is opened,
/// and nothing here changes the simulation.
/// </summary>
public partial class Encyclopedia : Control
{
    private enum Tab { Evolution, Skills, Parts, Mana, Items, Classes, Species }
    private static readonly string[] TabNames = ["Evolution", "Skills", "Body parts", "Mana and places", "Items and crafting", "Classes and bloodlines", "Peoples and species"];
    private readonly record struct Place(Tab Tab, string Key);

    private const string Dim = Ui.Dim, Gold = Ui.Ink, LinkColor = Ui.Link, Good = Ui.Good, Bad = Ui.Bad, Bright = Ui.Soft;
    private static readonly Color Back = Ui.Surface with { A = 1 };

    public Main Main = null!;
    private Content C => Main.Content;

    private bool _built;
    private Place _now;
    private readonly List<Place> _before = [], _after = [];
    private Button _backButton = null!, _forwardButton = null!;
    private readonly List<Button> _tabs = [];
    private LineEdit _search = null!;
    private PanelContainer _right = null!;
    private Control _left = null!, _treePane = null!;
    private HFlowContainer _chips = null!, _origins = null!;
    private Label _originText = null!;
    private EncyclopediaTree _tree = null!;
    private Label _legend = null!;
    private readonly Dictionary<string, Tree> _lists = [];
    private Tree _results = null!;
    private ScrollContainer _scroll = null!;
    private VBoxContainer _page = null!;
    private readonly List<Action> _live = [];
    private double _age;
    private bool _choosing;   // set while a list entry is selected by code

    // ------------------------------------------------------------ opening and closing

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;
        Visible = false;
    }

    public void Toggle()
    {
        if (Visible) { Close(); return; }
        if (!_built) Build();
        Visible = true;
        _age = 0;
        Observe();
        // Start with whatever is selected in the game, otherwise where the reader left off.
        string wish = Main.Selected is not { Alive: true } c ? _now.Key ?? "" : c.Person?.Class is { } k ? $"class:{k.Id}" : $"species:{c.Species.Id}";
        if (wish == "") wish = $"lineage:{TreeLineages().OrderByDescending(l => l.Members.Sum(m => _alive.GetValueOrDefault(m.Id))).Select(l => l.Id).FirstOrDefault() ?? ""}"; // whoever is most at home here
        if (wish == _now.Key) { _shownFor = default; Refresh(); } else Go(wish);
    }

    private void Close()
    {
        Visible = false;
        if (_search.HasFocus()) _search.ReleaseFocus();
    }

    public override void _Input(InputEvent e)
    {
        if (!Visible) return;
        if (e is InputEventKey { Pressed: true } key)
        {
            if (key.Keycode == Key.Escape) { Close(); GetViewport().SetInputAsHandled(); }
            else if (key.CtrlPressed && key.Keycode == Key.F) { _search.GrabFocus(); _search.SelectAll(); GetViewport().SetInputAsHandled(); }
            else if (key.AltPressed && key.Keycode == Key.Left || key.Keycode == Key.Backspace && !_search.HasFocus()) { GoBack(); GetViewport().SetInputAsHandled(); }
            else if (key.AltPressed && key.Keycode == Key.Right) { GoForward(); GetViewport().SetInputAsHandled(); }
            // Before the controls get them, because they would only move the focus around.
            else if (key.Keycode == Key.Tab)
            {
                if (_search.HasFocus() && _results.Visible) _results.GrabFocus();
                else OpenTab((Tab)(((int)_now.Tab + (key.ShiftPressed ? TabNames.Length - 1 : 1)) % TabNames.Length));
                GetViewport().SetInputAsHandled();
            }
            else if (TreeShown && !_search.HasFocus() && key.Keycode is (Key.Left or Key.Right or Key.Up or Key.Down))
            {
                if (_tree.Neighbour(key.Keycode == Key.Left ? -1 : key.Keycode == Key.Right ? 1 : 0, key.Keycode == Key.Up ? -1 : key.Keycode == Key.Down ? 1 : 0) is { } id) Pick(id);
                GetViewport().SetInputAsHandled();
            }
        }
        else if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Xbutton1 }) { GoBack(); GetViewport().SetInputAsHandled(); }
        else if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Xbutton2 }) { GoForward(); GetViewport().SetInputAsHandled(); }
    }

    public override void _UnhandledKeyInput(InputEvent e)
    {
        if (!Visible || e is not InputEventKey { Pressed: true } key) return;
        bool used = true;
        switch (key.Keycode)
        {
            case Key.Pageup: _scroll.ScrollVertical -= (int)_scroll.Size.Y - 60; break;
            case Key.Pagedown: _scroll.ScrollVertical += (int)_scroll.Size.Y - 60; break;
            case Key.Home: if (TreeShown) _tree.Fit(everything: true); break;
            case Key.Plus or Key.Equal or Key.KpAdd: if (TreeShown) _tree.ZoomBy(1.2f); break;
            case Key.Minus or Key.KpSubtract: if (TreeShown) _tree.ZoomBy(1 / 1.2f); break;
            // These would change things on the map behind the book, where nobody sees it.
            case Key.F or Key.M or Key.C or Key.T or Key.G or Key.F9 or Key.Comma or Key.Period: break;
            default: used = false; break;
        }
        if (used) GetViewport().SetInputAsHandled();
    }

    private bool TreeShown => _treePane.Visible && _tree.IsVisibleInTree();

    // ------------------------------------------------------------ the frame

    private static Label MakeLabel(string text, int size = 15, string color = "#ffffff")
    {
        var l = new Label { Text = text, MouseFilter = MouseFilterEnum.Ignore };
        l.AddThemeFontSizeOverride("font_size", size);
        l.AddThemeColorOverride("font_color", Color.FromString(color, Colors.White));
        return l;
    }

    private static Button MakeButton(string text, string tip, Action action, bool toggle = false)
    {
        var b = new Button { Text = text, TooltipText = tip, FocusMode = FocusModeEnum.None, ToggleMode = toggle };
        b.AddThemeFontSizeOverride("font_size", 15);
        b.Pressed += action;
        return b;
    }

    private void Build()
    {
        _built = true;
        var panel = new PanelContainer { MouseFilter = MouseFilterEnum.Stop };
        panel.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        (panel.OffsetLeft, panel.OffsetTop, panel.OffsetRight, panel.OffsetBottom) = (Hud.Edge, Hud.Edge, -Hud.Edge, -Hud.Edge);
        var style = Ui.Box(Back, 20, 16, 4);
        panel.AddThemeStyleboxOverride("panel", style);
        AddChild(panel);
        var box = new VBoxContainer();
        box.AddThemeConstantOverride("separation", 10);
        panel.AddChild(box);

        var head = new HBoxContainer();
        head.AddThemeConstantOverride("separation", 6);
        var title = MakeLabel("Book of the world", 20, Gold);
        title.AddThemeFontOverride("font", Ui.SerifBold);
        title.CustomMinimumSize = new Vector2(150, 0);
        head.AddChild(title);
        head.AddChild(_backButton = MakeButton("Back", "Keys: Backspace, or Alt and Left", GoBack));
        head.AddChild(_forwardButton = MakeButton("Forward", "Key: Alt and Right", GoForward));
        head.AddChild(new Control { CustomMinimumSize = new Vector2(8, 0), MouseFilter = MouseFilterEnum.Ignore });
        for (int i = 0; i < TabNames.Length; i++)
        {
            var tab = (Tab)i;
            var b = MakeButton(TabNames[i], "", () => OpenTab(tab), true);
            _tabs.Add(b);
            head.AddChild(b);
        }
        head.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore });
        _search = new LineEdit { PlaceholderText = "Search everything", ClearButtonEnabled = true, CustomMinimumSize = new Vector2(250, 0), TooltipText = "Names, descriptions and effects. Keys: Ctrl and F" };
        _search.AddThemeFontSizeOverride("font_size", 15);
        _search.TextChanged += _ => ShowResults();
        _search.TextSubmitted += _ => OpenFirstResult();
        head.AddChild(_search);
        head.AddChild(SignButton.Make(Sign.Close, "Key: Escape", Close));
        box.AddChild(head);

        var body = new HBoxContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
        body.AddThemeConstantOverride("separation", 12);
        box.AddChild(body);
        _left = new MarginContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, ClipContents = true };
        body.AddChild(_left);

        var pane = new VBoxContainer();
        pane.AddThemeConstantOverride("separation", 8);
        _treePane = pane;
        _left.AddChild(pane);
        _chips = Flow(pane);
        _origins = Flow(pane);
        _originText = MakeLabel("", 14, Dim);
        _originText.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        pane.AddChild(_originText);
        _tree = new EncyclopediaTree { SizeFlagsVertical = SizeFlags.ExpandFill, Picked = Pick };
        pane.AddChild(_tree);
        var foot = new HBoxContainer();
        foot.AddThemeConstantOverride("separation", 6);
        _legend = MakeLabel("", 13, Dim);
        _legend.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _legend.ClipText = true;
        foot.AddChild(_legend);
        foot.AddChild(MakeButton(" - ", "Smaller. Key: -", () => _tree.ZoomBy(1 / 1.2f)));
        foot.AddChild(MakeButton(" + ", "Larger. Key: +", () => _tree.ZoomBy(1.2f)));
        foot.AddChild(MakeButton("Whole tree", "Key: Home", () => _tree.Fit(everything: true)));
        pane.AddChild(foot);

        _results = MakeList(("Found", 30), ("Kind", 22), ("About", 48));
        _left.AddChild(_results);

        _right = new PanelContainer();
        var paper = Ui.Box(Ui.Raised with { A = 0.035f }, 16, 14);
        paper.ContentMarginRight = 6;
        _right.AddThemeStyleboxOverride("panel", paper);
        body.AddChild(_right);
        _scroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        _right.AddChild(_scroll);
        var margin = new MarginContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        margin.AddThemeConstantOverride("margin_right", 10);
        _scroll.AddChild(margin);
        _page = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _page.AddThemeConstantOverride("separation", 8);
        margin.AddChild(_page);
    }

    private static HFlowContainer Flow(Container parent)
    {
        var f = new HFlowContainer();
        f.AddThemeConstantOverride("h_separation", 6);
        f.AddThemeConstantOverride("v_separation", 6);
        parent.AddChild(f);
        return f;
    }

    private Tree MakeList(params (string Title, int Share)[] columns)
    {
        var t = new Tree
        {
            Columns = columns.Length, HideRoot = true, ColumnTitlesVisible = true, SelectMode = Tree.SelectModeEnum.Row, AllowSearch = false,
            SizeFlagsVertical = SizeFlags.ExpandFill, TextureFilter = TextureFilterEnum.LinearWithMipmaps,
        };
        t.AddThemeFontSizeOverride("font_size", 15);
        t.AddThemeFontSizeOverride("title_button_font_size", 14);
        t.AddThemeConstantOverride("v_separation", 7);
        t.AddThemeConstantOverride("h_separation", 8);
        t.AddThemeConstantOverride("item_margin", 14);
        t.AddThemeConstantOverride("draw_guides", 0);
        for (int i = 0; i < columns.Length; i++)
        {
            t.SetColumnTitle(i, columns[i].Title);
            t.SetColumnTitleAlignment(i, HorizontalAlignment.Left);
            t.SetColumnExpand(i, true);
            t.SetColumnExpandRatio(i, columns[i].Share);
            t.SetColumnClipContent(i, true);
        }
        t.CreateItem();
        t.ItemSelected += () =>
        {
            if (_choosing || t.GetSelected()?.GetMetadata(0).AsString() is not { Length: > 0 } key) return;
            Go(key, _results == t ? null : _now.Tab, keepResults: _results == t);
        };
        return t;
    }

    private static TreeItem Group(Tree list, string title, string color = Gold)
    {
        var g = list.CreateItem(list.GetRoot());
        g.SetText(0, title);
        g.SetCustomColor(0, Color.FromString(color, Colors.White));
        for (int i = 0; i < list.Columns; i++) { g.SetSelectable(i, false); g.SetCustomBgColor(i, new Color(1, 1, 1, 0.045f)); }
        return g;
    }

    private static TreeItem Row(Tree list, TreeItem? parent, string key, string color, params string[] texts)
    {
        var r = list.CreateItem(parent ?? list.GetRoot());
        r.SetMetadata(0, key);
        r.SetCustomColor(0, Color.FromString(color, Colors.White));
        for (int i = 0; i < texts.Length; i++)
        {
            r.SetText(i, texts[i]);
            r.SetAutowrapMode(i, TextServer.AutowrapMode.WordSmart);
            if (i > 0) { r.SetCustomColor(i, Ui.C(Ui.Dim)); r.SetTooltipText(i, texts[i]); }
        }
        return r;
    }

    private static Texture2D? _blank;

    private readonly Queue<(TreeItem Row, string Key)> _waiting = [];

    /// <summary>Long lists open at once and get their pictures a moment later. An empty picture keeps the names in line.</summary>
    private void Picture(TreeItem row, string key)
    {
        row.SetIcon(0, _blank ??= ImageTexture.CreateFromImage(Image.CreateEmpty(64, 64, false, Image.Format.Rgba8)));
        row.SetIconMaxWidth(0, 26);
        _waiting.Enqueue((row, key));
    }

    private (Tree? List, Vector2 Scroll, Vector2 Size) _settled;
    private int _drawAgain;

    /// <summary>Godot only knows how high a wrapped row is after drawing it once. So new rows are drawn a second time.</summary>
    private void SettleRows()
    {
        var list = _results.Visible ? _results : _lists.Values.FirstOrDefault(l => l.Visible);
        if (list == null) return;
        var state = (list, list.GetScroll(), list.Size);
        if (state != _settled) (_settled, _drawAgain) = (state, 3);
        if (_drawAgain-- > 0) list.QueueRedraw();
    }

    private void HangPictures()
    {
        ulong start = Time.GetTicksUsec();
        while (_waiting.Count > 0 && Time.GetTicksUsec() - start < 4000)
        {
            var (row, key) = _waiting.Dequeue();
            if (IsInstanceValid(row) && OnePicture(key) is { } picture) row.SetIcon(0, picture);
        }
    }

    // ------------------------------------------------------------ moving around

    private void GoBack()
    {
        if (_before.Count == 0) return;
        _after.Add(_now);
        var to = _before[^1];
        _before.RemoveAt(_before.Count - 1);
        Open(to);
    }

    private void GoForward()
    {
        if (_after.Count == 0) return;
        _before.Add(_now);
        var to = _after[^1];
        _after.RemoveAt(_after.Count - 1);
        Open(to);
    }

    /// <summary>Opens the page of a thing, for example "skill:stealth" or "species:rat".</summary>
    public void Go(string key) => Go(key, null);

    private void Go(string key, Tab? tab, bool keepResults = false)
    {
        // A lineage stands for its first form, and a mutation for its body part.
        if (key.StartsWith("lineage:"))
        {
            var members = C.Lineages.Find(l => l.Id == key[8..]).Members;
            if (members == null || members.Count == 0) return;
            key = $"species:{NodeId(members[0])}";
        }
        if (key.StartsWith("mutation:") && C.Parts.Find(p => p.Mutations.Exists(m => m.Id == key[9..])) is { } owner) key = $"part:{owner.Id}";
        if (!Exists(key)) return;
        var to = new Place(tab ?? TabOf(key), key);
        if (to != _now && _now.Key != null)
        {
            _before.Add(_now);
            if (_before.Count > 200) _before.RemoveAt(0);
            _after.Clear();
        }
        Open(to, keepResults);
    }

    private void Pick(string node)
    {
        if (_treeOf != "bloodlines") Go(_treeOf == "classes" ? $"class:{node}" : $"species:{node}", _now.Tab);
        else if (int.TryParse(node["stage".Length..], out int i) && C.Bloodlines.Find(b => $"blood:{b.Id}" == _now.Key) is { } line && i < line.Stages.Count) Go($"skill:{line.Stages[i].Skill}");
    }

    private bool Exists(string key)
    {
        int colon = key.IndexOf(':');
        if (colon < 0) return false;
        string id = key[(colon + 1)..];
        return key[..colon] switch
        {
            "species" => FindSpecies(id) != null, "skill" => FindSkill(id) != null, "part" => C.Parts.Exists(p => p.Id == id), "mana" => C.ManaKinds.Exists(m => m.Id == id), "biome" => C.Biomes.Exists(b => b.Id == id), "concept" => C.Concepts.Exists(k => k.Id == id), "place" => C.Places.Exists(p => p.Id == id), "mood" => C.Moods.Exists(m => m.Id == id), "component" => C.Components.Exists(d => d.Id == id), "trade" => C.Trades.Exists(t => t.Id == id), "provision" => C.Provisions.Exists(p => p.Id == id), "lore" => C.Lore.Exists(l => l.Id == id), "riddle" => id is "clues" or "chair",
            "item" => C.Items.Exists(i => i.Id == id), "enchantment" => C.Enchantments.Exists(e => e.Id == id), "material" => C.Materials.Exists(m => m.Id == id),
            "trap" => C.Traps.Exists(t => t.Id == id), "class" => C.Classes.Exists(k => k.Id == id), "blood" => C.Bloodlines.Exists(b => b.Id == id), _ => false,
        };
    }

    private Tab TabOf(string key) => key[..key.IndexOf(':')] switch
    {
        "skill" => Tab.Skills, "part" => Tab.Parts, "mana" or "biome" or "concept" or "place" or "mood" or "lore" or "riddle" => Tab.Mana, "class" or "blood" => Tab.Classes, "species" =>
            _now.Tab == Tab.Species && _now.Key != null || IsPeople(FindSpecies(key[8..])!) ? Tab.Species : Tab.Evolution, _ => Tab.Items,
    };

    private readonly Dictionary<Tab, string> _lastOf = [];

    private void OpenTab(Tab tab)
    {
        if (_search.Text != "") { _search.Text = ""; ShowResults(); }
        string? key = _lastOf.GetValueOrDefault(tab) ?? tab switch
        {
            Tab.Evolution => TreeLineages().Select(l => $"species:{NodeId(l.Members[0])}").FirstOrDefault(),
            Tab.Skills => C.Skills.OrderBy(s => s.Rarity).Select(s => $"skill:{s.Id}").FirstOrDefault(),
            Tab.Parts => C.Parts.Select(p => $"part:{p.Id}").FirstOrDefault(),
            Tab.Mana => C.ManaKinds.Select(m => $"mana:{m.Id}").FirstOrDefault(),
            Tab.Items => C.Items.Select(i => $"item:{i.Id}").FirstOrDefault(),
            Tab.Classes => C.Classes.OrderBy(k => k.Tier).Select(k => $"class:{k.Id}").FirstOrDefault() ?? C.Bloodlines.Select(b => $"blood:{b.Id}").FirstOrDefault(),
            _ => C.Species.Where(IsPeople).Concat(C.Species).Select(s => $"species:{NodeId(s)}").FirstOrDefault(),
        };
        if (key != null) Go(key, tab);
        for (int i = 0; i < _tabs.Count; i++) _tabs[i].SetPressedNoSignal(i == (int)_now.Tab);
    }

    private void Open(Place to, bool keepResults = false)
    {
        _now = to;
        _lastOf[to.Tab] = to.Key;
        if (!keepResults && _search.Text != "") _search.Text = "";
        _backButton.Disabled = _before.Count == 0;
        _forwardButton.Disabled = _after.Count == 0;
        for (int i = 0; i < _tabs.Count; i++) _tabs[i].SetPressedNoSignal(i == (int)to.Tab);
        ShowLeft();
        ShowPage();
        _scroll.ScrollVertical = 0;
    }

    private void ShowLeft()
    {
        bool searching = _search.Text.Trim() != "";
        string id = _now.Key[(_now.Key.IndexOf(':') + 1)..];
        bool blood = _now.Key.StartsWith("blood:");
        bool tree = !searching && (_now.Tab == Tab.Evolution || _now.Tab == Tab.Classes);
        string list = searching || tree ? "" : _now.Tab.ToString();
        _results.Visible = searching;
        _treePane.Visible = tree;
        foreach (var (name, l) in _lists) l.Visible = name == list;
        _right.CustomMinimumSize = new Vector2(tree ? 500 : 620, 0);
        if (tree)
        {
            if (_now.Tab == Tab.Classes) ShowClassTree(blood ? "" : id); else ShowEvolutionTree(FindSpecies(id)!);
            return;
        }
        if (list == "") return;
        if (!_lists.TryGetValue(list, out var shown))
        {
            shown = _now.Tab switch { Tab.Skills => BuildSkillList(), Tab.Parts => BuildPartList(), Tab.Mana => BuildManaList(), Tab.Items => BuildItemList(), _ => BuildSpeciesList() };
            _lists[list] = shown;
            _left.AddChild(shown);
        }
        Choose(shown, _now.Key);
        UpdateLists();
    }

    private void Choose(Tree list, string key)
    {
        if (list.GetSelected()?.GetMetadata(0).AsString() == key) return;
        for (var item = list.GetRoot()?.GetFirstChild(); item != null; item = item.GetNextInTree())
        {
            if (item.GetMetadata(0).AsString() != key) continue;
            _choosing = true;
            for (var p = item.GetParent(); p != null; p = p.GetParent()) p.Collapsed = false;
            item.Select(0);
            // Only after the list has got its size.
            Callable.From(() => { if (list.GetSelected() is { } chosen) list.ScrollToItem(chosen, centerOnItem: true); }).CallDeferred();
            _choosing = false;
            return;
        }
        list.DeselectAll();
    }

    // ------------------------------------------------------------ searching

    private sealed record Entry(string Key, string Name, string Kind, string Text, string Lower, Texture2D?[] Pictures, int Order);
    private List<Entry>? _index;

    private List<Entry> Index()
    {
        if (_index != null) return _index;
        _index = [];
        void Add(string key, string name, string kind, string text, string more = "", int order = 0) =>
            _index.Add(new Entry(key, name, kind, text, $"{text} {more} {key[(key.IndexOf(':') + 1)..].Replace('_', ' ')}".ToLowerInvariant(), [], order));
        foreach (var s in C.Species) Add($"species:{s.Id}", s.Name, s.MadeFrom != "" ? "undead version" : IsPeople(s) ? "people" : s.Tier > 0 ? "evolved form" : "form", s.Description, s.Lineage, s.MadeFrom != "" ? 1 : 0);
        foreach (var s in C.Skills) Add($"skill:{s.Id}", s.Name, $"{Words.Rarity(s.Rarity)} skill", s.Description, $"{Words.Effects(s.Effects)} {ShortSource(s)}");
        foreach (var p in C.Parts)
        {
            Add($"part:{p.Id}", p.Name, "body part", Words.Upper(Words.Effects(p.Effects)) + " per level");
            foreach (var m in p.Mutations) Add($"mutation:{m.Id}", m.Name, $"mutation of the {p.Name.ToLowerInvariant()}", Words.Upper(Words.Effects(m.Effects)));
        }
        foreach (var b in C.Biomes) Add($"biome:{b.Id}", b.Name, "landscape", b.Description, Words.Effects(b.Effects));
        foreach (var m in C.ManaKinds) Add($"mana:{m.Id}", m.Name, "kind of mana", m.Description, $"{Words.Effects(m.Effects)} {Words.Effects(m.Attuned)}");
        foreach (var i in C.Items) Add($"item:{i.Id}", i.Name, $"{Words.Rarity(i.Rarity)} {Words.Slot(i.Slot)}", i.Description, $"{Words.Effects(i.Effects)} {i.Kind}");
        foreach (var e in C.Enchantments) Add($"enchantment:{e.Id}", Words.Upper(e.Name), "enchantment", e.Description, Words.Effects(e.Effects));
        foreach (var m in C.Materials) Add($"material:{m.Id}", m.Name, "material", m.Description);
        foreach (var t in C.Traps) Add($"trap:{t.Id}", t.Name, "trap", $"Trap of the dungeon: {Words.Plain(t.Effect.ToString())}");
        foreach (var k in C.Classes) Add($"class:{k.Id}", k.Name, $"class, tier {k.Tier}", k.Description, Words.Effects(k.Effects));
        foreach (var b in C.Bloodlines) Add($"blood:{b.Id}", Words.Upper(b.Name), "bloodline", b.Description);
        return _index;
    }

    private List<Entry> Find(string text)
    {
        var words = text.ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        string whole = string.Join(' ', words);
        int Rank(Entry e)
        {
            string name = e.Name.ToLowerInvariant();
            if (name == whole) return 0;
            if (name.StartsWith(whole)) return 1;
            if (name.Contains(whole)) return name.Contains(" " + whole) ? 2 : 3;
            if (words.All(name.Contains)) return 4;
            return words.All(w => name.Contains(w) || e.Lower.Contains(w) || e.Kind.Contains(w)) ? 5 : 99;
        }
        return Index().Select(e => (Entry: e, Rank: Rank(e))).Where(e => e.Rank < 99).OrderBy(e => e.Rank).ThenBy(e => e.Entry.Order).ThenBy(e => e.Entry.Name, StringComparer.Ordinal).Select(e => e.Entry).ToList();
    }

    private void ShowResults()
    {
        string text = _search.Text.Trim();
        if (text == "") { ShowLeft(); return; }
        _results.Clear();
        _results.CreateItem();
        var found = Find(text);
        if (found.Count == 0) Group(_results, $"Nothing found for \"{text}\"", Dim);
        foreach (var e in found.Take(150))
            Picture(Row(_results, null, e.Key, "#ffffff", e.Name, Words.Upper(e.Kind), e.Text), e.Key);
        if (found.Count > 150) Group(_results, $"and {found.Count - 150} more. Type a little more to narrow it down", Dim);
        _results.ScrollToItem(_results.GetRoot());
        _settled = default;
        ShowLeft();
    }

    private void OpenFirstResult()
    {
        if (_search.Text.Trim() == "" || Find(_search.Text.Trim()).FirstOrDefault() is not { } first) return;
        _search.ReleaseFocus();
        Go(first.Key);
    }

    // ------------------------------------------------------------ what lives in the world right now

    private World? _world;
    private int _historyRead;
    private readonly HashSet<string> _seen = [];
    private readonly HashSet<string> _seenClasses = [];
    private Dictionary<string, int> _alive = [], _aliveClasses = [];
    private (int Id, string Species, string Class, bool Alive) _shownFor;

    /// <summary>Counts who lives now, and remembers who has ever lived in this world.</summary>
    private void Observe()
    {
        var w = Main.World;
        if (_world != w)
        {
            _world = w;
            _historyRead = 0;
            _seen.Clear();
            _seenClasses.Clear();
            _shownFor = default;
        }
        for (; _historyRead < w.History.Count; _historyRead++)
        {
            var row = w.History[_historyRead];
            for (int i = 0; i < row.Length && i < C.Species.Count; i++) if (row[i] > 0) _seen.Add(C.Species[i].Id);
        }
        foreach (var id in w.EvolutionStats.Keys) _seen.Add(id);
        foreach (var id in w.ClassStats.Keys) _seenClasses.Add(id);
        _alive = [];
        _aliveClasses = [];
        foreach (var c in w.Creatures)
        {
            if (!c.Alive) continue;
            _alive[c.Species.Id] = _alive.GetValueOrDefault(c.Species.Id) + 1;
            _seen.Add(c.Species.Id);
            if (c.InLife != null) _seen.Add(c.InLife.Id);
            if (c.Person?.Class is not { } k) continue;
            _aliveClasses[k.Id] = _aliveClasses.GetValueOrDefault(k.Id) + 1;
            _seenClasses.Add(k.Id);
            foreach (var old in c.Person.Mastered) _seenClasses.Add(old.Id);
        }
        // All versions of a pattern count for the pattern.
        foreach (var (id, n) in _alive.ToList())
            if (FindSpecies(id) is { MadeFrom: not "" } s) { _alive[NodeId(s)] = _alive.GetValueOrDefault(NodeId(s)) + n; _seen.Add(NodeId(s)); }
        foreach (var s in C.Species) if (s.MadeFrom != "" && _seen.Contains(s.Id)) _seen.Add(NodeId(s));
    }

    public override void _Process(double delta)
    {
        if (!Visible) return;
        if (_waiting.Count > 0) HangPictures();
        SettleRows();
        _age += delta;
        if (_age < 0.5) return;
        _age = 0;
        Refresh();
    }

    /// <summary>Twice a second while open: new numbers in place. The page itself is only rebuilt when another creature is selected.</summary>
    private void Refresh()
    {
        Observe();
        var c = Main.Selected;
        var state = c == null ? default : (c.Id, c.Species.Id, c.Person?.Class?.Id ?? "", c.Alive);
        if (state != _shownFor)
        {
            int at = _scroll.ScrollVertical;
            ShowPage();
            Callable.From(() => _scroll.ScrollVertical = at).CallDeferred();
        }
        else foreach (var update in _live) update();
        if (_treePane.Visible) UpdateTree();
        UpdateLists();
    }

    private Creature? Reader => Main.Selected is { Alive: true } c ? c : null;

    // ------------------------------------------------------------ looking things up

    private Dictionary<string, SpeciesDef>? _speciesById;
    private Dictionary<string, SkillDef>? _skillsById;
    private SpeciesDef? FindSpecies(string id) => (_speciesById ??= C.Species.ToDictionary(s => s.Id)).GetValueOrDefault(id);
    private SkillDef? FindSkill(string id) => (_skillsById ??= C.Skills.ToDictionary(s => s.Id)).GetValueOrDefault(id);

    /// <summary>The place of a species in its tree. All versions of an undead pattern share one.</summary>
    private string NodeId(SpeciesDef s) => s.MadeFrom != "" && FindSpecies(s.MadeFrom) != null ? s.MadeFrom : s.Id;
    private bool IsPeople(SpeciesDef s) => !s.Undead && (s.ArrivalWeight > 0 || s.Lineage == "people");
    private IEnumerable<SpeciesDef> Forms => C.Species.Where(s => s.MadeFrom == "");
    private List<(string Id, List<SpeciesDef> Members)> TreeLineages() => C.Lineages.Where(l => !l.Members.TrueForAll(IsPeople)).OrderBy(l => GroupName(l.Id), StringComparer.OrdinalIgnoreCase).ToList();
    private static bool Fits(SpeciesDef s, List<string> ids) => ids.Count == 0 || ids.Contains(s.Id) || ids.Contains(s.Lineage);
    private List<SpeciesDef> SourcesOf(EvolutionDef e) => C.Species.Where(s => s.Evolutions.Contains(e)).Select(s => FindSpecies(NodeId(s))!).Distinct().ToList();

    private static readonly Look Usual = new(0.45f, 0.4f, 3, Colors.White, 0);
    private readonly Dictionary<string, Texture2D?[]> _pictures = [];

    /// <summary>The picture of anything, in layers. Empty if nobody has drawn it yet.</summary>
    private Texture2D?[] PicturesOf(string key)
    {
        if (_pictures.TryGetValue(key, out var known)) return known;
        int colon = key.IndexOf(':');
        string kind = key[..colon], id = key[(colon + 1)..];
        var book = Main.Sprites;
        string[] ids = [];
        if (kind == "species") ids = FindSpecies(id) is { } s && IsPeople(s) ? [id, Dressed("job_villager", id)] : [id];
        else if (kind == "class") ids = OutfitOf(id) is { } outfit && C.Species.Where(IsPeople).FirstOrDefault(p => book.Has(p.Id)) is { } body ? [body.Id, Dressed(outfit, body.Id)] : [];
        else if (kind == "item") ids = [book.Has($"item_{id}") || C.Items.Find(i => i.Id == id) is not { } item ? $"item_{id}" : $"item_{item.Slot.ToString().ToLowerInvariant()}"];
        else if (kind == "material") ids = [$"mat_{id}"];
        else if (kind == "biome") ids = [book.Has($"biome_{id}_floor_0") ? $"biome_{id}_floor_0" : "cave_floor_0", $"prop_{C.Biomes.Find(b => b.Id == id)?.Decor.FirstOrDefault()}_0"];
        else if (kind == "mana") ids = [$"mana_{id}_0"];
        else if (kind is "trap" or "place" or "mood" or "trade") ids = [$"{kind}_{id}"];
        else if (kind == "provision") ids = [$"prov_{id}"];
        else if (kind == "component") ids = [$"mat_{C.Components.Find(d => d.Id == id)?.Material}"];
        return _pictures[key] = ids.Where(book.Has).Select(i => book.Icon(i, Usual)).ToArray();
        string Dressed(string outfit, string body) => book.Has($"{outfit}.{body}") ? $"{outfit}.{body}" : outfit;
    }

    private readonly Dictionary<string, Texture2D?> _single = [];

    /// <summary>The same as one texture, for lists. A person and its clothes are put together.</summary>
    private Texture2D? OnePicture(string key)
    {
        if (_single.TryGetValue(key, out var known)) return known;
        var layers = PicturesOf(key).OfType<Texture2D>().ToList();
        if (layers.Count < 2) return _single[key] = layers.FirstOrDefault();
        int w = layers.Max(l => l.GetWidth()), h = layers.Max(l => l.GetHeight());
        var image = Image.CreateEmpty(w, h, false, Image.Format.Rgba8);
        foreach (var layer in layers)
        {
            var over = layer.GetImage();
            over.ClearMipmaps();
            image.BlendRect(over, new Rect2I(Vector2I.Zero, over.GetSize()), new Vector2I((w - over.GetWidth()) / 2, (h - over.GetHeight()) / 2));
        }
        image.GenerateMipmaps();
        return _single[key] = ImageTexture.CreateFromImage(image);
    }

    /// <summary>The outfit of a class, or that of the class it grew out of.</summary>
    private string? OutfitOf(string classId)
    {
        var open = new Queue<string>([classId]);
        var seen = new HashSet<string>();
        while (open.TryDequeue(out var id))
        {
            if (!seen.Add(id) || C.Classes.Find(k => k.Id == id) is not { } k) continue;
            string outfit = k.Outfit != "" ? k.Outfit : $"class_{k.Id}";
            if (Main.Sprites.Has(outfit)) return outfit;
            foreach (var from in k.From) open.Enqueue(from);
        }
        return null;
    }
}
