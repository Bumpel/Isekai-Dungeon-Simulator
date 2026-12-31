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
    public const float Edge = 12, Row = 40, FloorsWidth = 150;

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
        foreach (var w in new GameWindow[] { new PeoplesWindow(), new ChronicleWindow(), new TownWindow(), new LoadWindow(), new NewWorldWindow(), new RulesWindow(), new HelpWindow() })
        {
            w.Main = Main;
            _windows.Add(w);
            AddChild(w);
        }
        _message = Ui.Text("", 14);
        _message.AddThemeStyleboxOverride("normal", Ui.Box(Ui.Surface, 14, 8, 4));
        _message.SetAnchorsPreset(LayoutPreset.CenterTop);
        _message.GrowHorizontal = GrowDirection.Both;
        _message.OffsetTop = 64;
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
        var bar = Bar(_alive, _town, Ui.Button("Chronicle", "Everything that has happened. Key: L", () => Open<ChronicleWindow>()), Ui.Button("Book", "All forms, skills, classes and items. Key: N", ToggleBook),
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
        Entry("World rules", "", () => Open<RulesWindow>());
        Line();
        Entry("Show the whole floor", "Home", () => Main.FitView());
        Entry("Mana on the map", "M", () => Main.ToggleMana(), Main.ShowsMana);
        Entry("Letters instead of pictures", "G", () => Main.ToggleLetters(), Main.Letters);
        Line();
        Entry("Larger interface", "", () => Settings.Scale(0.1f));
        Entry("Smaller interface", "", () => Settings.Scale(-0.1f));
        Entry("Full screen", "F11", Settings.ToggleFullScreen, Settings.FullScreen);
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

    public void CloseWindows() { foreach (var w in _windows) w.Visible = false; }
    public void ToggleBook() => Book.Toggle();
    public void ToggleSaves() => Open<LoadWindow>();
    public void ShowHelp() => Open<HelpWindow>();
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
    public void Say(string text, bool bad = false)
    {
        _message.Text = text;
        _message.AddThemeColorOverride("font_color", Ui.C(bad ? Ui.Bad : Ui.Ink));
        _message.ResetSize();
        _messageTime = bad ? 12 : 4;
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
            b.TooltipText = w.HasTown && z == 0 ? $"{people[z]} people" : $"{creatures[z]} creatures{(people[z] > 0 ? $", {people[z]} people" : "")}{(heart ? "\nThe dungeon core is here. Key: C" : "")}{(w.ListensToRival(z) ? $"\nListens to {w.Rival!.Body.FullName}, not to the core" : "")}";
        }
    }

    // ---- The last great events ----

    private void BuildNews()
    {
        _newsArea = new Control { MouseFilter = MouseFilterEnum.Ignore };
        _newsArea.SetAnchorsAndOffsetsPreset(LayoutPreset.BottomWide);
        _newsArea.OffsetTop = -190;
        AddChild(_newsArea);
        var shade = new Gradient { Offsets = [0, 0.45f, 1], Colors = [new Color(0.04f, 0.038f, 0.035f, 0), new Color(0.04f, 0.038f, 0.035f, 0.6f), new Color(0.04f, 0.038f, 0.035f, 0.88f)] };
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
        var last = new List<ChronicleEntry>();
        var log = Main.World.Chronicle;
        for (int i = log.Count - 1; i >= 0 && last.Count < lines && i > log.Count - 4000; i--) if (log[i].Importance >= Importance.Major) last.Insert(0, log[i]);
        var sb = new StringBuilder();
        for (int i = 0; i < last.Count; i++)
        {
            // The older, the quieter.
            string color = (last.Count - i) switch { 1 => Ui.Ink, 2 => "#d6d0c4", 3 => Ui.Soft, _ => "#a69f92" };
            string text = Ui.Safe(last[i].Text);
            if (last[i].Importance == Importance.Historic) text = $"[b]{text}[/b]";
            sb.Append($"[color={color}]{(last[i].CreatureId >= 0 ? $"[url={last[i].CreatureId}]{text}[/url]" : text)}[/color]\n");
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
        _date.Text = Main.World.DateText(Main.World.TickCount).Replace("Day", "day") + (Main.World.WaveTop is >= 0 and var top ? $"  ·  mana wave {(top == 0 ? "over the town" : $"up to {Main.World.FloorText(top)}")}" : "");
        _date.AddThemeColorOverride("font_color", Ui.C(Main.World.WaveTop >= 0 ? "#c9a8ff" : Ui.Ink));
        _pause.SetPressedNoSignal(Main.Paused);
        foreach (var (b, speed) in _speeds) b.SetPressedNoSignal(!Main.Skipping && Main.Speed == speed);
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
        ShowNews();
        _card.Refresh();
        foreach (var w in _windows) if (w.Visible) w.Refresh();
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
