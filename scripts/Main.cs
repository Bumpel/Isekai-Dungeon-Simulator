using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Godot;
using IsekaiSim;

namespace IsekaiDungeon;

/// <summary>Connects the simulation with the screen: owns the world, the clock and the selection.</summary>
public partial class Main : Control
{
    public const string Version = "Alpha 0.2";
    private const double TicksPerSecond = 10; // at 1x
    private const double FrameBudgetMs = 12;  // never let the simulation freeze the window

    public World World { get; private set; } = null!;
    public Content Content { get; private set; } = null!;
    public SpriteBook Sprites { get; private set; } = null!;
    /// <summary>Letters instead of pictures, for those who like it plain.</summary>
    public bool Letters { get; private set; }
    public bool Paused => Speed == 0 && !Skipping;
    public void ToggleLetters() => Letters = !Letters;
    public Creature? Selected { get; private set; }
    public bool Following;
    public double Speed { get; private set; } = 1;
    /// <summary>Running at full speed until something important happens.</summary>
    public bool Skipping { get; private set; }
    /// <summary>Progress towards the next tick, 0 to 1. Used for smooth movement.</summary>
    public double TickFraction { get; private set; }

    private MapView _map = null!;
    private Hud _hud = null!;
    public GodPanel God { get; private set; } = null!;
    private double _pending;
    private int _skipFrom;

    public override void _Ready()
    {
        // The game is in English, so numbers are too, whatever the computer's language is.
        System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.InvariantCulture;
        _isCheck = OptionValue("--shot") != null || OS.GetCmdlineUserArgs().Contains("--check-input");
        // Loose files, so that data and mods can be edited without rebuilding the game.
        string root = OS.HasFeature("editor")
            ? ProjectSettings.GlobalizePath("res://")
            : Path.GetDirectoryName(OS.GetExecutablePath())!;
        Content = Content.Load(Path.Combine(root, "data"), OptionValue("--mods") ?? Path.Combine(root, "mods"));

        Sprites = SpriteBook.Load(Path.Combine(root, "data"), Content.Mods.Select(m => m.Folder));
        Content.Problems.AddRange(Sprites.Problems.Select(p => $"graphics: {p}"));
        Letters = OS.GetCmdlineUserArgs().Contains("--letters");
        Ui.Load(Path.Combine(root, "data"));
        GetWindow().Theme = Ui.Theme;
        DisplayServer.WindowSetTitle("Isekai Dungeon Simulator");
        if (!_isCheck) Settings.Load();
        if (OptionValue("--saves") is { } folder) Saves.Folder = folder;
        GetTree().AutoAcceptQuit = false; // save first, see _Notification
        _map = new MapView { Main = this };
        _map.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(_map);
        _hud = new Hud { Main = this };
        _hud.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(_hud);
        God = new GodPanel { Main = this, LineagesChanged = () => { }, Opened = _hud.CloseWindows };
        God.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(God);
        CreatureArt.VariantOf = c => World.LookOf(c);
        CreatureArt.JobOutfit = job => Content.Jobs.Find(j => j.Id == job) is { Outfit: not "" } j ? j.Outfit : $"job_{job}";

        var first = WorldRules.Usual;
        if (OptionValue("--size") is { } size) first.Size = Enum.Parse<FloorSize>(size, true);
        NewWorld(OptionValue("--seed") is { } s ? ulong.Parse(s) : (ulong)GD.RandRange(1, 99999), rules: first);
        if (!_isCheck && Settings.FirstTime()) { _hud.ShowHelp(); SetSpeed(1); }
        if (OptionValue("--licenses") is { } licenses) File.WriteAllText(licenses, Engine.GetLicenseText());
        if (OptionValue("--shot") is { } file) TakeShot(file);
        if (OS.GetCmdlineUserArgs().Contains("--check-input")) CheckInput();
    }

    private static string? OptionValue(string name)
    {
        var a = OS.GetCmdlineUserArgs();
        int i = Array.IndexOf(a, name);
        return i >= 0 && i + 1 < a.Length ? a[i + 1] : null;
    }

    /// <summary>True when started for a check, which must not touch the saves of the player.</summary>
    private bool _isCheck;
    private double _sinceAutosave;
    private const double AutosaveSeconds = 600;

    /// <summary>Saves on its own, unless this is a check or the world is still brand new.</summary>
    private void Autosave()
    {
        if (!_isCheck && World.TickCount > World.Def.TicksPerDay) SaveWorld(automatic: true);
    }

    public void SaveWorld(bool automatic = false)
    {
        try { _hud.Say($"Saved: {(automatic ? Saves.Autosave(World) : Saves.Save(World))}"); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { _hud.Say($"Saving failed: {e.Message}", bad: true); }
    }

    public void LoadWorld(string file)
    {
        try
        {
            ShowWorld(SaveGame.Load(Content, file));
            SetSpeed(0);
            _hud.Say($"Loaded: {Path.GetFileNameWithoutExtension(file)}. The world is paused");
        }
        catch (SaveException e) { _hud.Say($"Loading failed: {e.Message}", bad: true); }
    }

    public override void _Notification(int what)
    {
        if (what != NotificationWMCloseRequest) return;
        if (World != null) Autosave();
        GetTree().Quit();
    }

    public void NewWorld(ulong seed, string? worldId = null, WorldRules? rules = null) =>
        ShowWorld(new World(Content, seed, worldId ?? World?.Def.Id ?? OptionValue("--world") ?? "dungeon", rules ?? WorldRules.Usual));

    private void ShowWorld(World world)
    {
        World = world;
        Selected = null;
        CoreSelected = false;
        Following = false;
        Skipping = false;
        _pending = 0;
        _map.WorldChanged();
        _hud.WorldChanged();
        God.WorldChanged();
    }

    public void SetSpeed(double speed) { Speed = speed; Skipping = false; }

    public void SkipToEvent()
    {
        if (Skipping) { SetSpeed(0); return; }
        Skipping = true;
        _skipFrom = World.Chronicle.Count(e => e.Importance >= Importance.Major);
    }

    /// <summary>Lineages that have lived in this world. The others would only be noise.</summary>
    public System.Collections.Generic.List<(string Id, System.Collections.Generic.List<SpeciesDef> Members)> LivingLineages => Content.Lineages
        .Where(l => l.Members[0].Undead || World.Creatures.Any(c => c.Species.Lineage == l.Id) || World.History.Any(h => l.Members.Any(m => h[Content.Species.IndexOf(m)] > 0))).ToList();

    public bool CoreSelected { get; private set; }
    public int Floor => _map.Floor;
    public Rect2 FreeArea => _hud.FreeArea;
    public bool ShowsMana => _map.ShowMana;
    public void TogglePause() => SetSpeed(Speed > 0 || Skipping ? 0 : 1);
    public void ShowFloor(int floor) { Following = false; _map.ShowFloor(floor); }

    public void SelectCore()
    {
        Select(null);
        if (World.Core is { } core) { CoreSelected = true; _map.Reveal(core.X, core.Y); }
        else if (World.CoreRuin >= 0) { CoreSelected = true; _map.Reveal(World.CoreRuin % World.W, World.CoreRuin / World.W); }
    }

    public void Select(Creature? c)
    {
        Selected = c;
        CoreSelected = false;
        if (c == null) Following = false;
    }

    public void SelectById(int id)
    {
        if (World.FindCreature(id) is not { } c) return;
        Select(c);
        _map.Reveal(c.X, c.Y);
    }

    public void FitView() { Following = false; _map.FitView(); }
    public void ToggleMana() => _map.ShowMana = !_map.ShowMana;

    public override void _Process(double delta)
    {
        _sinceAutosave += delta;
        if (_sinceAutosave > AutosaveSeconds)
        {
            _sinceAutosave = 0;
            Autosave();
        }
        if (Skipping)
        {
            var watch = Stopwatch.StartNew();
            while (watch.Elapsed.TotalMilliseconds < FrameBudgetMs)
            {
                World.Tick();
                if (World.TickCount % 20 != 0) continue;
                if (World.Chronicle.Count(e => e.Importance >= Importance.Major) <= _skipFrom) continue;
                var ev = World.Chronicle.Last(e => e.Importance >= Importance.Major);
                SetSpeed(0);
                if (ev.CreatureId >= 0) SelectById(ev.CreatureId);
                break;
            }
            TickFraction = 1;
        }
        else if (Speed > 0)
        {
            _pending += Math.Min(delta, 0.1) * TicksPerSecond * Speed;
            var watch = Stopwatch.StartNew();
            while (_pending >= 1)
            {
                World.Tick();
                _pending -= 1;
                if (watch.Elapsed.TotalMilliseconds > FrameBudgetMs) { _pending = 0; break; }
            }
            TickFraction = _pending;
        }
        if (Following && Selected is { Alive: true } c) _map.CenterOn(c.X, c.Y);
    }

    public override void _UnhandledKeyInput(InputEvent e)
    {
        if (e is not InputEventKey { Pressed: true, Echo: false } key) return;
        switch (key.Keycode)
        {
            case Key.Space: TogglePause(); break;
            case Key.Key1: SetSpeed(1); break;
            case Key.Key2: SetSpeed(5); break;
            case Key.Key3: SetSpeed(20); break;
            case Key.Key4: SetSpeed(100); break;
            case Key.E: SkipToEvent(); break;
            case Key.F: Following = Selected != null && !Following; break;
            case Key.M: ToggleMana(); break;
            case Key.C: SelectCore(); break;
            case Key.F5: SaveWorld(); break;
            case Key.F9: _hud.ToggleSaves(); break;
            case Key.T: _hud.ToggleTown(); break;
            case Key.P: _hud.TogglePeoples(); break;
            case Key.L: _hud.ToggleChronicle(); break;
            case Key.F11: Settings.ToggleFullScreen(); break;
            case Key.F1: _hud.ShowHelp(); break;
            case Key.G: ToggleLetters(); break;
            case Key.N: _hud.ToggleBook(); break;
            case Key.Pageup or Key.Comma: ShowFloor(Floor - 1); break;
            case Key.Pagedown or Key.Period: ShowFloor(Floor + 1); break;
            case Key.Home: FitView(); break;
            case Key.Escape: if (!_hud.Back()) Select(null); break;
        }
    }

    /// <summary>Presses keys and clicks like a player would, and reports whether the game reacts.</summary>
    private async void CheckInput()
    {
        bool allOk = true;
        async System.Threading.Tasks.Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
        void Report(bool ok, string what) { allOk &= ok; GD.Print($"{(ok ? "ok  " : "FAIL")} {what}"); }
        async System.Threading.Tasks.Task Press(Key k)
        {
            GetViewport().PushInput(new InputEventKey { Keycode = k, Pressed = true });
            GetViewport().PushInput(new InputEventKey { Keycode = k, Pressed = false });
            await Frames(2);
        }
        async System.Threading.Tasks.Task Click(Vector2 at, MouseButton b = MouseButton.Left)
        {
            GetViewport().PushInput(new InputEventMouseMotion { Position = at, GlobalPosition = at });
            GetViewport().PushInput(new InputEventMouseButton { Position = at, GlobalPosition = at, ButtonIndex = b, Pressed = true });
            await Frames(1);
            GetViewport().PushInput(new InputEventMouseButton { Position = at, GlobalPosition = at, ButtonIndex = b, Pressed = false });
            await Frames(2);
        }

        await Frames(5);
        await Press(Key.Space);
        long before = World.TickCount;
        await Frames(20);
        Report(Speed == 0 && World.TickCount == before, "space pauses");
        await Press(Key.Key3);
        await Frames(20);
        Report(Speed == 20 && World.TickCount > before, "3 runs at 20x");
        await Press(Key.Space);
        var target = World.Creatures.First(c => World.FloorOf(c.Y) == 0 && !World.Creatures.Any(o => o != c && Math.Abs(o.X - c.X) < 3 && Math.Abs(o.Y - c.Y) < 3));
        await Click(_map.ScreenPosition(target));
        Report(Selected != null && Selected.X == target.X && Selected.Y == target.Y, "a click selects the creature under the mouse");
        await Press(Key.F);
        Report(Following, "F follows it");
        float zoom = _map.Zoom;
        await Click(new Vector2(500, 400), MouseButton.WheelUp);
        Report(_map.Zoom > zoom, "the wheel zooms in");
        await Press(Key.Home);
        Report(!Following, "Home shows the whole cave");
        await Press(Key.Escape);
        Report(Selected == null, "Escape clears the selection");
        await Press(Key.Pagedown);
        Report(Floor == 1, "Page Down shows the next floor");
        await Press(Key.Pageup);
        Report(Floor == 0, "Page Up goes back");
        await Press(Key.G);
        Report(Letters, "G switches to letters");
        await Press(Key.G);
        await Press(Key.T);
        await Press(Key.T);
        await Press(Key.N);
        await Frames(3);
        Report(_hud.Book.IsVisibleInTree(), "N opens the encyclopedia");
        await Press(Key.N);
        Report(!_hud.Book.Visible, "and closes it");
        await Press(Key.C);
        Report(CoreSelected && World.FloorOf(World.Core!.Y) == Floor, "C shows the dungeon core on its floor");
        await Press(Key.Escape);
        await Press(Key.Home);
        await Press(Key.M);
        Report(_map.ShowMana, "M shows mana");
        await Press(Key.E);
        Report(Skipping, "E starts running until the next event");
        for (int i = 0; i < 1500 && Skipping; i++) await Frames(1);
        Report(!Skipping && Speed == 0 && World.Chronicle.Any(e => e.Importance >= Importance.Major), "it stops at the event: " + World.Chronicle.LastOrDefault(e => e.Importance >= Importance.Major)?.Text);
        // Saving and loading, in a folder of its own.
        string home = Saves.Folder;
        Saves.Folder = Path.Combine(Path.GetTempPath(), "isekai_ui_" + Guid.NewGuid().ToString("N"));
        try
        {
            ulong print = World.Fingerprint();
            await Press(Key.F5);
            Report(Saves.All().Count == 1 && Saves.All()[0].Info != null, "F5 saves the world");
            for (int i = 0; i < 7; i++) Saves.Autosave(new World(Content, (ulong)(900 + i), "cave"));
            Report(Saves.All().Count == 6 && Saves.All().Count(e => e.Name.StartsWith("Autosave")) == 5, "autosaves are kept per world, five at most, and never replace a normal save");
            await Press(Key.Key4);
            await Frames(10);
            await Press(Key.Space);
            Report(World.Fingerprint() != print, "the world moves on");
            await Press(Key.F9);
            await Frames(3);
            var entry = FindChildren("*", "Button", true, false).Cast<Button>().FirstOrDefault(b => b.Name.ToString().StartsWith("Save") && !b.Text.StartsWith("Autosave"));
            Report(entry != null && entry.IsVisibleInTree(), "F9 lists the saves");
            if (entry != null) await Click(entry.GetGlobalRect().GetCenter());
            Report(World.Fingerprint() == print && Speed == 0, "a click on a save brings that moment back");
        }
        finally
        {
            if (Directory.Exists(Saves.Folder)) Directory.Delete(Saves.Folder, true);
            Saves.Folder = home;
        }
        foreach (var bad in God.SelfTest()) Report(false, $"god panel: {bad}");
        Report(true, "the god panel has been tried out");
        ulong seed = World.Seed;
        async System.Threading.Tasks.Task ClickButton(string text)
        {
            await Frames(3);
            var b = FindChildren("*", "Button", true, false).Cast<Button>().FirstOrDefault(b => b.IsVisibleInTree() && b.Text == text);
            Report(b != null, $"there is a button {text}");
            if (b != null) await Click(b.GetGlobalRect().GetCenter());
        }
        foreach (var k in new[] { Key.P, Key.L, Key.F1, Key.T })
        {
            await Press(k);
            await Frames(3);
            Report(FindChildren("*", "PanelContainer", true, false).OfType<GameWindow>().Count(w => w.Visible) == 1, $"{k} opens its window, and only that one");
        }
        await Press(Key.Escape);
        Report(!FindChildren("*", "PanelContainer", true, false).OfType<GameWindow>().Any(w => w.Visible), "Escape closes it");
        await ClickButton("Menu");
        await ClickButton("New world");
        await ClickButton("Begin");
        Report(World.Seed != seed && World.TickCount < 100, "Menu, New world and Begin start a new world");
        GD.Print(allOk ? "Input check passed" : "Input check FAILED");
        GetTree().Quit(allOk ? 0 : 1);
    }

    /// <summary>For checking the game without a person: -- --seed 1 --days 60 --shot file.png [--zoom 28]</summary>
    private async void TakeShot(string file)
    {
        if (OptionValue("--load") is { } old) LoadWorld(old);
        SetSpeed(0);
        long ticks = (long)(double.Parse(OptionValue("--days") ?? "10") * World.Def.TicksPerDay);
        while (World.TickCount < ticks) World.Tick();
        // --hour 21.5: go on until that time of day, and stay slow enough to see its light.
        double hour = double.Parse(OptionValue("--hour") ?? "-1");
        while (hour >= 0 && Math.Abs(World.Hour - hour) > 0.05) World.Tick();
        if (OptionValue("--species") is { } kind) Select(World.Creatures.Where(c => c.Species.Id == kind).OrderByDescending(c => c.TotalLevel).FirstOrDefault()); else
        if (OptionValue("--person") != null) Select(World.Creatures.Where(c => c.Person is { Job: "" }).OrderByDescending(c => c.Person!.Rank * 100 + c.Level).FirstOrDefault()); else
        if (OptionValue("--caste") is { } caste) Select(World.Creatures.Find(c => c.Species.Caste == caste)); else
        Select(World.Creatures.OrderByDescending(c => c.Species.Tier).ThenByDescending(c => c.Skills.Count).ThenByDescending(c => c.Level).First());
        if (OptionValue("--zoom") is { } z) { _map.ShowFloor(Selected!.Y / World.FloorHeight); _map.SetZoom(float.Parse(z)); _map.CenterOn(Selected!.X, Selected.Y); }
        if (OptionValue("--at")?.Split(',') is { Length: 2 } at) _map.CenterOn(int.Parse(at[0]), int.Parse(at[1])); // --zoom 28 --at 56,36
        if (OptionValue("--floor") is { } fl) _map.ShowFloor(int.Parse(fl));
        if (OptionValue("--citizen") is { } job) Select(World.Town?.Folk.Find(c => c.Person!.Job == job));
        if (OS.GetCmdlineUserArgs().Contains("--none")) Select(null);
        if (OptionValue("--press") is { } keys) foreach (char k in keys) { GetViewport().PushInput(new InputEventKey { Keycode = (Key)k, Pressed = true }); GetViewport().PushInput(new InputEventKey { Keycode = (Key)k, Pressed = false }); }
        if (OptionValue("--click") is { } names)
            foreach (string name in names.Split(','))
            {
                for (int i = 0; i < 20; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                FindChildren("*", "Button", true, false).Cast<Button>().FirstOrDefault(b => b.IsVisibleInTree() && b.Text.Split('\n')[0] == name)?.EmitSignal(BaseButton.SignalName.Pressed);
            }
        if (OS.GetCmdlineUserArgs().Contains("--town")) _hud.ToggleTown();
        if (OS.GetCmdlineUserArgs().Contains("--core")) SelectCore();
        if (OS.GetCmdlineUserArgs().Contains("--list-saves")) { SaveWorld(); SaveWorld(automatic: true); _hud.ToggleSaves(); }
        for (int i = 0; i < 20; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        // Then run live for a moment, to measure and to show movement.
        SetSpeed(hour >= 0 ? 1 : 20);
        ulong start = Time.GetTicksMsec();
        int frames = 0;
        while (Time.GetTicksMsec() - start < 2000) { await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); frames++; }
        GD.Print($"{frames / 2.0} frames per second at {Speed}x with {World.Creatures.Count} creatures");
        await ToSignal(RenderingServer.Singleton, RenderingServerInstance.SignalName.FramePostDraw);
        GD.Print($"frames per second {Engine.GetFramesPerSecond()}");
        GD.Print(GetViewport().GetTexture().GetImage().SavePng(file));
        GetTree().Quit();
    }
}
