using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Godot;
using IsekaiSim;

namespace IsekaiDungeon;

/// <summary>
/// Everything that lies on top of the map. Only four quiet things are always there: the clock, the menu, the list of floors
/// and the last great events. The rest opens on demand: a card for whatever is selected, and one window at a time.
/// </summary>
public partial class Hud : Control
{
    public const float Edge = 12, Row = 40, FloorsWidth = 178;

    public Main Main = null!;
    public Encyclopedia Book = null!;

    private Label _date = null!, _message = null!;
    private Button _pause = null!, _next = null!, _alive = null!, _town = null!;
    private readonly List<(Button Button, double Speed)> _speeds = [];
    private VBoxContainer _floors = null!;
    private RichTextLabel _news = null!;
    private Control _newsArea = null!;
    private Inspector _card = null!;
    private PanelContainer _menu = null!;
    private Button _menuButton = null!;
    private readonly List<GameWindow> _windows = [];
    private double _age = 1, _messageTime;
    private int _floorsShown = -1;

    public static Color ColorOf(Rarity r) => Ui.C(Ui.RarityHex(r));

    /// <summary>The part of the screen that a floor may fill.</summary>
    public Rect2 FreeArea
    {
        get
        {
            float right = _card is { Visible: true } ? Inspector.Width + 2 * Edge : Edge;
            return new Rect2(Edge, Edge, Size.X - Edge - right, Size.Y - 2 * Edge);
        }
    }

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        BuildNews();
        BuildClock();
        BuildFloors();
        BuildTop();
        AddChild(_card = new Inspector { Main = Main });
        foreach (var w in new GameWindow[] { new FindWindow(), new WelcomeWindow(), new ReturnWindow(), new NewsWindow(), new MeanwhileWindow(), new OtherWorldWindow(), new PeoplesWindow(), new ChronicleWindow(), new TownWindow(), new LoadWindow(), new NewWorldWindow(), new CardsWindow(), new RulesWindow(), new HelpWindow() })
        {
            w.Main = Main;
            _windows.Add(w);
            AddChild(w);
        }
        _message = Ui.Text("", 14);
        _message.AddThemeStyleboxOverride("normal", Ui.Box(Ui.Surface, 14, 8, 4));
        _message.SetAnchorsPreset(LayoutPreset.CenterTop);
        _message.GrowHorizontal = GrowDirection.Both;
        _message.OffsetTop = Edge; // in the gap between clock and menu, where it covers nothing
        AddChild(_message);
        AddChild(_menu); // above the card, so that it also gets the clicks
        AddChild(Book = new Encyclopedia { Main = Main }); // last, so that it lies on top
    }

    // ---- Clock and menu ----

    private static PanelContainer Bar(params Control[] parts)
    {
        var p = Ui.Panel(6, 5);
        var row = Ui.Gap(new HBoxContainer(), 2);
        foreach (var c in parts) row.AddChild(c);
        p.AddChild(row);
        return p;
    }

    private void BuildClock()
    {
        _date = Ui.Text("", 14, Ui.Ink, Ui.SansMedium);
        _date.CustomMinimumSize = new Vector2(112, 0);
        _date.HorizontalAlignment = HorizontalAlignment.Center;
        _pause = SignButton.Make(Sign.Pause, "Pause or go on. Key: Space", () => Main.TogglePause(), true);
        var parts = new List<Control> { _date, _pause };
        foreach (var (speed, key) in new[] { (1.0, "1"), (5, "2"), (20, "3"), (100, "4") })
        {
            var b = Ui.Button($"{speed}×", $"{speed} times as fast. Key: {key}", () => Main.SetSpeed(speed), true);
            b.CustomMinimumSize = new Vector2(38, 0);
            _speeds.Add((b, speed));
            parts.Add(b);
        }
        parts.Add(_next = SignButton.Make(Sign.Next, "Run until something important happens. Key: E", () => Main.SkipToEvent(), true));
        var bar = Bar([.. parts]);
        bar.Position = new Vector2(Edge, Edge);
        AddChild(bar);
    }

    private void BuildTop()
    {
        _alive = Ui.Button("", "Who lives here, and how they are doing. Key: P", () => Open<PeoplesWindow>());
        _town = Ui.Button("Town", "Parties, quests and market. Key: T", ToggleTown);
        var bar = Bar(Ui.Button("Find", "Creatures, places and pages of the book, and who is worth a visit. Key: J or Ctrl+F", () => Find()), _alive, _town, Ui.Button("Chronicle", "Everything that has happened. Key: L", () => Open<ChronicleWindow>()), Ui.Button("Book", "All forms, skills, classes and items. Key: N", ToggleBook),
            Ui.Button("God", "Create, bless, curse and shape the land. Key: H", () => Main.God.Toggle()), _menuButton = Ui.Button("Menu", "Save, load, new world and settings", ToggleMenu));
        _menuButton.Name = "MenuButton";
        bar.SetAnchorsPreset(LayoutPreset.TopRight);
        bar.GrowHorizontal = GrowDirection.Begin;
        (bar.OffsetTop, bar.OffsetRight) = (Edge, -Edge);
        AddChild(bar);

        _menu = Ui.Panel(6, 6);
        _menu.SetAnchorsPreset(LayoutPreset.TopRight);
        _menu.GrowHorizontal = GrowDirection.Begin;
        (_menu.OffsetTop, _menu.OffsetRight) = (Edge + Row + 6, -Edge);
        _menu.Visible = false;
    }

    private void ToggleMenu()
    {
        _menu.Visible = !_menu.Visible;
        if (!_menu.Visible) return;
        Ui.Clear(_menu);
        var box = Ui.Gap(new VBoxContainer { CustomMinimumSize = new Vector2(230, 0) }, 0);
        void Entry(string text, string key, Action act, bool on = false)
        {
            var b = Ui.Button(text, "", () => { _menu.Visible = false; act(); });
            b.Alignment = HorizontalAlignment.Left;
            var k = Ui.Text(on ? "on" : key, 13, on ? Ui.Soft : Ui.Dim);
            k.SetAnchorsPreset(LayoutPreset.FullRect);
            k.OffsetRight = -9;
            k.HorizontalAlignment = HorizontalAlignment.Right;
            k.VerticalAlignment = VerticalAlignment.Center;
            b.AddChild(k);
            box.AddChild(b);
        }
        void Line() { var s = new HSeparator(); s.AddThemeConstantOverride("separation", 9); box.AddChild(s); }
        Entry("New world", "", () => Open<NewWorldWindow>());
        Entry("Save", "F5", () => Main.SaveWorld());
        Entry("Load", "F9", ToggleSaves);
        Entry("What is new", "", ShowWhatIsNew);
        Entry("This world and its rules", "", () => Open<RulesWindow>());
        Entry("Cards for a god", "", () => Open<CardsWindow>());
        Line();
        Entry("Show the whole floor", "Home", () => Main.FitView());
        Entry("Let the view find stories", "V", () => Main.Cinema.Toggle(), Main.Cinema.On);
        Entry("Mana on the map", "M", () => Main.ToggleMana(), Main.ShowsMana);
        Entry("Letters instead of pictures", "G", () => Main.ToggleLetters(), Main.Letters);
        Line();
        Entry("Larger interface", "", () => Settings.Scale(0.1f));
        Entry("Smaller interface", "", () => Settings.Scale(-0.1f));
        Entry("Full screen", "F11", Settings.ToggleFullScreen, Settings.FullScreen);
        Line();
        void Loud(string text, string tip, float now, Action<float> set)
        {
            var row = Ui.Gap(new HBoxContainer { TooltipText = tip }, 8);
            var l = Ui.Text(text, 14, Ui.Soft);
            l.CustomMinimumSize = new Vector2(92, 28);
            l.VerticalAlignment = VerticalAlignment.Center;
            var s = new HSlider { MinValue = 0, MaxValue = 1, Step = 0.05, SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ShrinkCenter, FocusMode = FocusModeEnum.None, Scrollable = false };
            s.SetValueNoSignal(now);
            s.ValueChanged += v => set((float)v);
            row.AddChild(new Control { CustomMinimumSize = new Vector2(2, 0) });
            row.AddChild(l);
            row.AddChild(s);
            row.AddChild(new Control { CustomMinimumSize = new Vector2(4, 0) });
            box.AddChild(row);
        }
        Loud("Places", "Wind, water, crickets and drops. All the way to the left is silence", Settings.Places, v => Settings.Places = v);
        Loud("Music", "Single notes, and a bell when something great has happened", Settings.Notes, v => Settings.Notes = v);
        Line();
        Entry("How to play", "F1", ShowHelp);
        Entry("Save and quit", "", () => GetTree().Root.PropagateNotification((int)NotificationWMCloseRequest));
        var version = Ui.Text($"  {Main.Version}", 12, Ui.Faint);
        version.CustomMinimumSize = new Vector2(0, 24);
        version.VerticalAlignment = VerticalAlignment.Bottom;
        box.AddChild(version);
        _menu.AddChild(box);
        _menu.ResetSize();
    }

    /// <summary>A click beside the menu closes it, as everywhere else.</summary>
    public override void _Input(InputEvent e)
    {
        if (_menu.Visible && e is InputEventMouseButton { Pressed: true } b && !_menu.GetGlobalRect().HasPoint(b.Position) && !_menuButton.GetGlobalRect().HasPoint(b.Position)) _menu.Visible = false;
    }

    // ---- Windows, one at a time ----

    private void Open<T>() where T : GameWindow
    {
        foreach (var w in _windows) if (w is T) w.Toggle(); else w.Visible = false;
        if (_windows.Exists(w => w.Visible) && Main.God.IsOpen) Main.God.Toggle();
    }

    public void ShowOther() { if (!_windows.OfType<OtherWorldWindow>().First().Visible) Open<OtherWorldWindow>(); }
    public void Other(string what) => _windows.OfType<OtherWorldWindow>().First().Do(what);

    public void CloseWindows() { foreach (var w in _windows) w.Visible = false; }
    public void ToggleBook() => Book.Toggle();

    /// <summary>Opens the finder, with a question already asked if there is one.</summary>
    public void Find(string? question = null)
    {
        var window = _windows.OfType<FindWindow>().First();
        if (question == null) { Open<FindWindow>(); return; }
        if (!window.Visible) Open<FindWindow>();
        window.Ask(question);
    }

    public void OpenSaga(int id)
    {
        var window = _windows.OfType<ChronicleWindow>().First();
        if (!window.Visible) Open<ChronicleWindow>();
        window.Read(id);
    }

    public void OpenBook(string key)
    {
        if (!Book.Visible) Book.Toggle();
        Book.Go(key);
    }
    public void ToggleSaves() => Open<LoadWindow>();
    public void ShowHelp() => Open<HelpWindow>();
    public void Welcome() => Open<WelcomeWindow>();
    public void ShowWhatIsNew() => Open<NewsWindow>();
    public void WelcomeBack() => Open<ReturnWindow>();
    public void ShowNewWorld() => Open<NewWorldWindow>();

    /// <summary>After a long time in a hurry: what has happened. Never on top of something the player is reading.</summary>
    public void Meanwhile(long since)
    {
        if (_windows.Exists(w => w.Visible) || Book.Visible || Main.God.IsOpen) return;
        if (_windows.OfType<MeanwhileWindow>().First().Tell(since)) Open<MeanwhileWindow>();
    }
    public void TogglePeoples() => Open<PeoplesWindow>();
    public void ToggleChronicle() => Open<ChronicleWindow>();
    public void ToggleTown() { if (Main.World.Town != null) Open<TownWindow>(); }

    /// <summary>Escape closes one thing at a time. True if there was something.</summary>
    public bool Back()
    {
        if (_menu.Visible) { _menu.Visible = false; return true; }
        if (_windows.Find(w => w.Visible) is { } open) { open.Visible = false; return true; }
        return false;
    }

    /// <summary>A short note at the top that disappears by itself.</summary>
    public void Say(string text, bool bad = false, double seconds = 0)
    {
        _message.Text = text;
        _message.AddThemeColorOverride("font_color", Ui.C(bad ? Ui.Bad : Ui.Ink));
        // In the gap between clock and menu, if it fits. Otherwise below, in two lines if it must be.
        float gap = GetViewportRect().Size.X - 2 * Math.Max(380, 450), wide = _message.GetThemeFont("font").GetStringSize(text, HorizontalAlignment.Left, -1, 14).X + 30;
        bool below = wide > gap;
        _message.OffsetTop = below ? Edge + Row + 10 : Edge;
        _message.AutowrapMode = wide > 640 ? TextServer.AutowrapMode.WordSmart : TextServer.AutowrapMode.Off;
        _message.CustomMinimumSize = new Vector2(wide > 640 ? 640 : 0, 0);
        _message.HorizontalAlignment = HorizontalAlignment.Center;
        _message.ResetSize();
        _messageTime = seconds > 0 ? seconds : bad ? 12 : 4;
    }

    // ---- Floors ----

    private void BuildFloors()
    {
        var panel = Ui.Panel(4, 4);
        panel.Position = new Vector2(Edge, Edge + Row + 8);
        panel.CustomMinimumSize = new Vector2(FloorsWidth, 0);
        panel.AddChild(_floors = Ui.Gap(new VBoxContainer(), 0));
        AddChild(panel);
    }

    private void ShowFloors()
    {
        var w = Main.World;
        ((Control)_floors.GetParent()).Visible = w.Floors.Count > 1;
        if (_floorsShown != w.Floors.Count)
        {
            _floorsShown = w.Floors.Count;
            Ui.Clear(_floors);
            for (int i = 0; i < w.Floors.Count; i++)
            {
                int z = i;
                bool town = w.HasTown && z == 0;
                var b = Ui.Button(town ? w.Town!.Name : w.Floors[z].Name, "", () => Main.ShowFloor(z), true);
                b.Alignment = HorizontalAlignment.Left;
                b.ClipText = true;
                foreach (string state in new[] { "normal", "hover", "pressed", "hover_pressed" })
                {
                    var box = (StyleBoxFlat)Ui.Theme.GetStylebox(state, "Button").Duplicate();
                    (box.ContentMarginLeft, box.ContentMarginTop, box.ContentMarginBottom) = (28, 3, 3);
                    b.AddThemeStyleboxOverride(state, box);
                }
                var number = Ui.Text(town ? "" : w.FloorNumber(z).ToString(), 13, Ui.Dim);
                number.SetAnchorsPreset(LayoutPreset.FullRect);
                number.OffsetRight = -(FloorsWidth - 8 - 22);
                number.HorizontalAlignment = HorizontalAlignment.Right;
                number.VerticalAlignment = VerticalAlignment.Center;
                b.AddChild(number);
                b.AddChild(new MoodSign { Main = Main, Floor = z });
                _floors.AddChild(b);
            }
            ((Control)_floors.GetParent()).ResetSize();
        }
        var creatures = new int[w.Floors.Count];
        var people = new int[w.Floors.Count];
        foreach (var c in w.Creatures) { int z = w.FloorOf(c.Y); if (c.Person != null) people[z]++; else creatures[z]++; }
        if (w.Town != null) people[0] += w.Town.Folk.Count;
        for (int z = 0; z < w.Floors.Count && z < _floors.GetChildCount(); z++)
        {
            var b = _floors.GetChild<Button>(z);
            b.SetPressedNoSignal(z == Main.Floor);
            bool heart = w.Core != null && w.FloorOf(w.Core.Y) == z;
            b.TooltipText = w.HasTown && z == 0 ? $"{people[z]} people" : $"{creatures[z]} creatures{(people[z] > 0 ? $", {people[z]} people" : "")}{(heart ? "\nThe dungeon core is here. Key: C" : "")}{(w.BoardAt(z) is { } board ? $"\nClosed by the guild because of {board.Who.FullName}" : "")}{(w.ListensToRival(z) ? $"\nListens to {w.Rival!.Body.FullName}, not to the core" : "")}{(w.MoodOf(z) is { } mood ? $"\n{mood.Def.Name}: {mood.Def.Description}" : "")}";
        }
    }

    // ---- The last great events ----

    private void BuildNews()
    {
        _newsArea = new Control { MouseFilter = MouseFilterEnum.Ignore };
        _newsArea.SetAnchorsAndOffsetsPreset(LayoutPreset.BottomWide);
        _newsArea.OffsetTop = -190;
        AddChild(_newsArea);
        var shade = new Gradient { Offsets = [0, 0.3f, 1], Colors = [new Color(0.04f, 0.038f, 0.035f, 0), new Color(0.04f, 0.038f, 0.035f, 0.72f), new Color(0.04f, 0.038f, 0.035f, 0.92f)] };
        var back = new TextureRect { Texture = new GradientTexture2D { Gradient = shade, FillFrom = Vector2.Zero, FillTo = new Vector2(0, 1), Width = 4, Height = 64 }, StretchMode = TextureRect.StretchModeEnum.Scale, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, MouseFilter = MouseFilterEnum.Ignore };
        back.SetAnchorsPreset(LayoutPreset.FullRect);
        _newsArea.AddChild(back);
        _news = Ui.Rich(id => Main.SelectById(int.Parse(id)), story: true);
        _news.FitContent = true;
        _news.AddThemeColorOverride("font_shadow_color", new Color(0, 0, 0, 0.7f));
        _news.AddThemeConstantOverride("shadow_offset_x", 0);
        _news.AddThemeConstantOverride("shadow_offset_y", 1);
        _news.ScrollActive = false;
        _news.MouseFilter = MouseFilterEnum.Pass;
        _news.SetAnchorsAndOffsetsPreset(LayoutPreset.BottomLeft);
        _news.GrowVertical = GrowDirection.Begin;
        (_news.OffsetLeft, _news.OffsetRight, _news.OffsetTop, _news.OffsetBottom) = (Edge + 6, Edge + 760, -Edge, -Edge);
        _newsArea.AddChild(_news);
    }

    private void ShowNews()
    {
        const int lines = 4;
        var log = Main.World.Chronicle;
        var last = new List<(long Tick, string Text, int Id, bool Great, bool Mine)>();
        for (int i = log.Count - 1, n = 0; i >= 0 && n < lines && i > log.Count - 4000; i--)
            if (log[i].Importance >= Importance.Major) { last.Insert(0, (log[i].Tick, log[i].Text, log[i].CreatureId, log[i].Importance == Importance.Historic, false)); n++; }
        // What happened to those the player keeps an eye on, for ten days.
        foreach (var e in Main.Watch.News.TakeLast(3)) if (Main.World.TickCount - e.Tick < 10L * Main.World.Def.TicksPerDay) last.Add((e.Tick, $"{e.Name}: {(e.Text.Length > 1 ? char.ToLowerInvariant(e.Text[0]) + e.Text[1..] : e.Text)}", e.Id, false, true));
        last = last.OrderBy(e => e.Tick).TakeLast(5).ToList();
        var sb = new StringBuilder();
        for (int i = 0; i < last.Count; i++)
        {
            // The older, the quieter.
            string color = last[i].Mine ? "#ecd6a0" : (last.Count - i) switch { 1 => Ui.Ink, 2 => "#d6d0c4", 3 => Ui.Soft, _ => "#a69f92" };
            string text = Ui.Blackened(Ui.Safe(last[i].Text));
            if (last[i].Great) text = $"[b]{text}[/b]";
            sb.Append($"[color={color}]{(last[i].Id >= 0 ? $"[url={last[i].Id}]{text}[/url]" : text)}[/color]\n");
        }
        string all = sb.ToString().TrimEnd('\n');
        if (_news.Text != all) _news.Text = all;
    }

    // ---- Keeping it up to date ----

    public void WorldChanged()
    {
        _floorsShown = -1;
        _age = 1;
        CloseWindows();
        int bad = Main.Content.Problems.Count;
        if (bad > 0) Say($"{bad} mod problem{(bad == 1 ? "" : "s")}. The chronicle lists {(bad == 1 ? "it" : "them")} at the top.", bad: true);
    }

    public override void _Process(double delta)
    {
        // The shade is as high as the text on it.
        float high = -Math.Max(130, _news.Size.Y + Edge + 64);
        if (Math.Abs(_newsArea.OffsetTop - high) > 2) _newsArea.OffsetTop = high;
        _date.Text = Main.World.DateText(Main.World.TickCount).Replace("Day", "day") + (Main.World.WaveTop is >= 0 and var top ? $"  ·  mana wave {(top == 0 ? "over the town" : $"up to {Main.World.FloorText(top)}")}" : "");
        _date.AddThemeColorOverride("font_color", Ui.C(Main.World.WaveTop >= 0 ? "#c9a8ff" : Ui.Ink));
        _pause.SetPressedNoSignal(Main.Paused);
        foreach (var (b, speed) in _speeds)
        {
            bool on = !Main.Skipping && Main.Speed == speed;
            b.SetPressedNoSignal(on);
            // An honest clock: it says so when the world is too large for the wish.
            string text = on && Main.RealSpeed > 0 && Main.RealSpeed < speed * 0.75 && speed > 5 ? $"{speed}×  ({Math.Max(1, Main.RealSpeed):0}×)" : $"{speed}×";
            if (b.Text != text) { b.Text = text; b.TooltipText = text.Contains('(') ? $"The world is so full that it only manages {Main.RealSpeed:0} times the usual speed" : $"{speed} times as fast"; }
        }
        _next.SetPressedNoSignal(Main.Skipping);
        _messageTime -= delta;
        _message.Visible = _messageTime > 0;
        _newsArea.Visible = !_windows.Exists(w => w.Visible) && !Main.God.IsOpen;
        _age += delta;
        if (_age < 0.2) return;
        _age = 0;
        _alive.Text = $"{Main.World.Creatures.Count:#,0} alive";
        _town.Visible = Main.World.Town != null;
        ShowFloors();
        Main.Watch.Look();
        Main.Rare.Look(Main.IsCheck);
        ShowNews();
        _card.Refresh();
        foreach (var w in _windows) if (w.Visible) w.Refresh();
    }
}

/// <summary>At the end of a name in the list of floors: what is going on there.</summary>
public partial class MoodSign : Control
{
    public Main Main = null!;
    public int Floor;
    public override void _Ready() { MouseFilter = MouseFilterEnum.Ignore; SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect); }
    public override void _Process(double delta) => QueueRedraw();
    public override void _Draw()
    {
        var at = new Vector2(Size.X - 12, Size.Y / 2);
        // A board across the stairs: the guild lets nobody down here.
        if (Main.World.BoardAt(Floor) != null)
        {
            var wood = Color.FromString("#b58d5a", Colors.White);
            DrawLine(at + new Vector2(-6, 3), at + new Vector2(6, -3), wood, 3);
            DrawLine(at + new Vector2(-6, -3), at + new Vector2(6, 3), wood, 3);
            at.X -= 20;
        }
        if (Main.World.MoodOf(Floor) is not { } m) return;
        if (!Main.Sprites.Draw(this, $"mood_{m.Def.Id}", at, 13, default)) DrawCircle(at, 4, Color.FromString(m.Def.Color, Colors.White));
    }
}

/// <summary>What the player has chosen, kept between games.</summary>
public static class Settings
{
    private const string File = "user://settings.cfg";
    private static Window Root => ((SceneTree)Engine.GetMainLoop()).Root;
    public static bool FullScreen => Root.Mode is Window.ModeEnum.Fullscreen or Window.ModeEnum.ExclusiveFullscreen;

    public static void Load()
    {
        var f = new ConfigFile();
        if (f.Load(File) != Error.Ok) return;
        Root.ContentScaleFactor = Mathf.Clamp((float)f.GetValue("interface", "scale", 1.0).AsDouble(), 0.7f, 2);
        if (f.GetValue("interface", "full_screen", false).AsBool()) Root.Mode = Window.ModeEnum.Fullscreen;
    }

    private static float? _places, _notes;
    private static float Volume(ref float? known, string name)
    {
        if (known is { } v) return v;
        var f = new ConfigFile();
        f.Load(File);
        return (known = Mathf.Clamp((float)f.GetValue("sound", name, 0.6).AsDouble(), 0, 1)).Value;
    }
    private static void Volume(ref float? known, string name, float value)
    {
        known = value;
        var f = new ConfigFile();
        f.Load(File);
        f.SetValue("sound", name, value);
        f.Save(File);
        Sounds.SetVolumes();
    }
    /// <summary>How loud the places are, and the music with its bells. 0 is silent.</summary>
    public static float Places { get => Volume(ref _places, "places"); set => Volume(ref _places, "places", value); }
    public static float Notes { get => Volume(ref _notes, "notes"); set => Volume(ref _notes, "notes", value); }

    private static bool? _almighty;
    /// <summary>Whether the god of this player accepts limits. No, unless they want some.</summary>
    public static bool Almighty
    {
        get
        {
            if (_almighty is { } known) return known;
            var f = new ConfigFile();
            f.Load(File);
            return (_almighty = f.GetValue("player", "almighty", true).AsBool()).Value;
        }
        set
        {
            _almighty = value;
            var f = new ConfigFile();
            f.Load(File);
            f.SetValue("player", "almighty", value);
            f.Save(File);
        }
    }

    /// <summary>True only the first time the game is started.</summary>
    public static bool FirstTime()
    {
        var f = new ConfigFile();
        f.Load(File);
        if (f.GetValue("player", "welcomed", false).AsBool()) return false;
        f.SetValue("player", "welcomed", true);
        f.Save(File);
        return true;
    }

    public static void Scale(float step) { Root.ContentScaleFactor = Mathf.Clamp(Mathf.Snapped(Root.ContentScaleFactor + step, 0.1f), 0.7f, 2); Keep(); }
    public static void ToggleFullScreen() { Root.Mode = FullScreen ? Window.ModeEnum.Windowed : Window.ModeEnum.Fullscreen; Keep(); }

    private static void Keep()
    {
        var f = new ConfigFile();
        f.Load(File);
        f.SetValue("interface", "scale", Root.ContentScaleFactor);
        f.SetValue("interface", "full_screen", FullScreen);
        f.Save(File);
    }
}
