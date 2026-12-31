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
    public const string Version = "Alpha 0.3";
    /// <summary>The folder with "data" and "mods".</summary>
    public string Root { get; private set; } = "";
    private const double TicksPerSecond = 10; // at 1x
    /// <summary>Never let the simulation freeze the window. Whoever asks for great speed gets fewer pictures and more world.</summary>
    private double FrameBudgetMs => Skipping || Speed >= 100 ? 30 : Speed >= 20 ? 20 : 12;
    /// <summary>How fast the world has really been in the last second. Large worlds cannot always keep up.</summary>
    public double RealSpeed { get; private set; }
    private long _speedTick;
    private double _speedTime;

    private void MeasureSpeed(double delta)
    {
        _speedTime += delta;
        if (_speedTime < 1) return;
        RealSpeed = Math.Max(0, World.TickCount - _speedTick) / _speedTime / TicksPerSecond;
        (_speedTick, _speedTime) = (World.TickCount, 0);
    }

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
    public readonly OtherWorld Other = new();
    public GodPanel God { get; private set; } = null!;
    private double _pending;
    private int _skipFrom;

    public override void _Ready()
    {
        // The game is in English, so numbers are too, whatever the computer's language is.
        System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.InvariantCulture;
        _isCheck = OptionValue("--shot") != null || OS.GetCmdlineUserArgs().Contains("--check-input");
        if (_isCheck) OtherWorld.Folder = Path.Combine(Path.GetTempPath(), "isekai_other_check");
        // Loose files, so that data and mods can be edited without rebuilding the game.
        string root = OS.HasFeature("editor")
            ? ProjectSettings.GlobalizePath("res://")
            : Path.GetDirectoryName(OS.GetExecutablePath())!;
        Content = Content.Load(Path.Combine(root, "data"), OptionValue("--mods") ?? Path.Combine(root, "mods"));
        Ui.Laws = Content.Laws;
        Ui.Decrees = Content.Decrees;
        Root = root;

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
        if (!_isCheck || OS.GetCmdlineUserArgs().Contains("--hear")) AddChild(new Sounds { Main = this });
        CreatureArt.VariantOf = c => World.LookOf(c);
        CreatureArt.JobOutfit = job => Content.Jobs.Find(j => j.Id == job) is { Outfit: not "" } j ? j.Outfit : $"job_{job}";

        var first = WorldRules.Usual;
        if (OptionValue("--size") is { } size) first.Size = Enum.Parse<FloorSize>(size, true);
        NewWorld(OptionValue("--seed") is { } s ? ulong.Parse(s) : (ulong)GD.RandRange(1, 99999), rules: first);
        if (!_isCheck && Settings.FirstTime()) { _hud.Welcome(); SetSpeed(1); }
        else if (!_isCheck && Saves.All().Exists(s => s.Info != null)) { SetSpeed(0); _hud.WelcomeBack(); }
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
    private int _skipHeard;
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
        SelectedPlace = null;
        CoreSelected = false;
        Following = false;
        Skipping = false;
        Marked.Clear();
        SelectedDead = null;
        Links = new Linker(this);
        (Watch ??= new Watch(this)).WorldChanged();
        _pending = 0;
        _map.WorldChanged();
        _hud.WorldChanged();
        God.WorldChanged();
    }

    public void SetSpeed(double speed)
    {
        // Whoever has let the years run wants to know what they have missed.
        bool fast = Speed >= 100 || Skipping;
        if (speed >= 100 && !fast) _fastSince = World.TickCount;
        Speed = speed;
        Skipping = false;
        if (fast && speed < 100 && _fastSince >= 0 && World.TickCount - _fastSince > 40L * World.Def.TicksPerDay && !_isCheck) _hud.Meanwhile(_fastSince);
        if (speed < 100) _fastSince = -1;
    }
    private long _fastSince = -1;

    public void SkipToEvent()
    {
        if (Skipping) { SetSpeed(0); return; }
        if (_fastSince < 0) _fastSince = World.TickCount;
        Skipping = true;
        _skipHeard = Watch.Heard;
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

    public Place? SelectedPlace { get; private set; }
    public Watch Watch { get; private set; } = null!;
    public Linker Links { get; private set; } = null!;
    public RareThings Rare => _rare ??= new RareThings(this);
    private RareThings? _rare;
    public bool IsCheck => _isCheck;
    /// <summary>Somebody who is dead, but not forgotten.</summary>
    public Epitaph? SelectedDead { get; private set; }
    /// <summary>Those the finder has marked on the map.</summary>
    public System.Collections.Generic.HashSet<int> Marked { get; } = [];

    public Cinema Cinema => _cinema ??= new Cinema(this);
    private Cinema? _cinema;

    /// <summary>Goes to somebody and stays with them.</summary>
    public void Show(Creature c, float zoom)
    {
        Select(c);
        _map.Approach(c.X, c.Y, zoom);
        Following = true;
    }

    public void ShowHelp() => _hud.ShowHelp();
    public void ShowNewWorld() => _hud.ShowNewWorld();
    public void ShowWhatIsNew() => _hud.ShowWhatIsNew();
    public void ShowSaves() => _hud.ToggleSaves();
    public void Tell(string text, double seconds) => _hud.Say(text, seconds: seconds);
    private int _turn;
    private Hints _hints = null!;

    /// <summary>Goes to somebody who has something ahead, and says why.</summary>
    public void ShowSomebody(bool first = false)
    {
        if (World.SomebodyToFollow(_turn++) is not { } found) { _hud.Say("At the moment everybody is busy with eating"); return; }
        string before = World.Introduce(found.Who);
        _hud.CloseWindows();
        Select(found.Who);
        _map.Approach(found.Who.X, found.Who.Y, 24);
        Following = true;
        if (Speed is 0 or > 5) SetSpeed(1);
        Tell(found.Why.Replace(before + ",", found.Who.Name + ","), 9);
        if (first) (_hints ??= new Hints(this)).Begin();
    }

    /// <summary>One of those the player cared about has died. The time stops, and the page opens.</summary>
    public void Mourn(Creature c, string how)
    {
        SetSpeed(0);
        SelectById(c.Id);
        Tell($"{c.FullName} {how}", 14);
    }

    public void ToggleWatch() { if (Selected is { Alive: true } c) _hud.Say(Watch.Toggle(c)); }

    public void SelectPlace(Place p, bool show = true)
    {
        Select(null);
        SelectedPlace = p;
        if (show) _map.Point(p.X, p.Y);
    }

    public void Select(Creature? c)
    {
        Selected = c;
        SelectedPlace = null;
        SelectedDead = null;
        CoreSelected = false;
        if (c == null) Following = false;
    }

    public void SelectById(int id)
    {
        if (World.FindCreature(id) is not { } c)
        {
            if (!World.Dead.TryGetValue(id, out var gone)) { _hud.Say("Nobody has written anything down about them"); return; }
            Select(null);
            SelectedDead = gone;
            return;
        }
        Select(c);
        _map.Reveal(c.X, c.Y);
    }

    /// <summary>Goes wherever a link leads: to a creature ("17"), a floor ("floor:3"), a spot ("tile:512"), or a page of the book ("skill:stealth").</summary>
    public void Follow(string link)
    {
        if (int.TryParse(link, out int id)) SelectById(id);
        else if (link == "core") SelectCore();
        else if (link.StartsWith("floor:")) ShowFloor(int.Parse(link[6..]));
        else if (link.StartsWith("tile:")) { int t = int.Parse(link[5..]); Following = false; _map.Point(t % World.W, t / World.W); }
        else if (link.StartsWith("site:")) { if (World.Places.Find(p => p.Id == int.Parse(link[5..])) is { } site) SelectPlace(site); }
        else if (link == "somebody") ShowSomebody();
        else if (link == "other") _hud.ShowOther();
        else if (link.StartsWith("other:")) _hud.Other(link[6..]);
        else if (link == "unmark") Marked.Clear();
        else if (link.StartsWith("mark:")) { Marked.Clear(); foreach (string n in link[5..].Split(',')) Marked.Add(int.Parse(n)); }
        else if (link.StartsWith("saga:")) _hud.OpenSaga(int.Parse(link[5..]));
        else if (link.StartsWith("find:")) _hud.Find(link[5..]);
        else _hud.OpenBook(link);
    }

    public void FitView() { Following = false; _map.FitView(); }
    public void ToggleMana() => _map.ShowMana = !_map.ShowMana;

    public override void _Process(double delta)
    {
        MeasureSpeed(delta);
        _hints?.Pass(delta);
        _cinema?.Pass(delta);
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
                Watch.Look();
                if (Watch.Heard > _skipHeard) { var heard = Watch.News[^1]; SetSpeed(0); if (heard.Id >= 0) SelectById(heard.Id); Tell($"{heard.Name}: {heard.Text}", 8); break; }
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
            case Key.F when key.CtrlPressed: _hud.Find(); break;
            case Key.Slash or Key.J: _hud.Find(); break;
            case Key.K: ToggleWatch(); break;
            case Key.V: Cinema.Toggle(); break;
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
            case Key.Escape: if (!_hud.Back()) { if (Selected == null && SelectedPlace == null && SelectedDead == null && !CoreSelected) Marked.Clear(); Select(null); } break;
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
        if (Selected == null) Select(World.Creatures.Find(c => c.Alive)); // nobody of that kind lives here
        if (OptionValue("--zoom") is { } z && Selected != null) { _map.ShowFloor(Selected!.Y / World.FloorHeight); _map.SetZoom(float.Parse(z)); _map.CenterOn(Selected!.X, Selected.Y); }
        if (OptionValue("--at")?.Split(',') is { Length: 2 } at) _map.CenterOn(int.Parse(at[0]), int.Parse(at[1])); // --zoom 28 --at 56,36
        if (OptionValue("--floor") is { } fl) _map.ShowFloor(int.Parse(fl));
        if (OptionValue("--citizen") is { } job) Select(job == "stage" ? World.Creatures.Find(World.Pretending) : job == "pupil" ? World.Creatures.FindLast(c => World.MemberOf(c) != null) : World.Town?.Folk.Find(c => job == "below" ? World.FloorOf(c.Y) > 0 : c.Person!.Job == job));
        if (OS.GetCmdlineUserArgs().Contains("--none")) Select(null);
        if (OptionValue("--press") is { } keys) foreach (char k in keys) { GetViewport().PushInput(new InputEventKey { Keycode = (Key)k, Pressed = true }); GetViewport().PushInput(new InputEventKey { Keycode = (Key)k, Pressed = false }); }
        if (OptionValue("--find") is { } question) _hud.Find(question);
        if (OS.GetCmdlineUserArgs().Contains("--clean")) { _hud.Say("", seconds: 0.01); Input.WarpMouse(new Vector2(4, 4)); }
        if (OptionValue("--card") is { } card) { Postcard.Folder = card; GD.Print("card: " + await Postcard.Make(this, Selected, null)); }
        if (OptionValue("--other") is { } days)
        {
            // One stroke of lightning, some days, and then the question.
            var hit = World.Creatures.Where(c => c.Person == null && c.Notable).MaxBy(c => c.TotalLevel)!;
            Other.Before(World, "lightning");
            World.Smite(hit.X, hit.Y, 2, 400);
            for (long t = 0; t < long.Parse(days) * World.Def.TicksPerDay; t++) World.Tick();
            Other.Ask(World);
            while (Other.Running) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            Follow("other");
        }
        if (OptionValue("--link") is { } link) Follow(link);
        if (OS.GetCmdlineUserArgs().Contains("--welcome")) _hud.Welcome();
        if (OS.GetCmdlineUserArgs().Contains("--back")) _hud.WelcomeBack();
        if (OS.GetCmdlineUserArgs().Contains("--meanwhile")) _hud.Meanwhile(0);
        if (OS.GetCmdlineUserArgs().Contains("--new")) _hud.ShowNewWorld();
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
        if (OptionValue("--closer") is { } near && Selected != null) { _map.ShowFloor(World.FloorOf(Selected.Y)); _map.SetZoom(float.Parse(near)); _map.CenterOn(Selected.X, Selected.Y); } // after loading the map has first shown everything
        // Then run live for a moment, to measure and to show movement.
        SetSpeed(hour >= 0 || OS.GetCmdlineUserArgs().Contains("--still") ? 1 : 20);
        ulong start = Time.GetTicksMsec();
        int frames = 0;
        int listen = int.Parse(OptionValue("--listen") ?? "0") * 60; // for recordings with --write-movie: so many frames of play
        for (int i = 0; i < listen; i++) { if (i % 1200 == 1199 && OptionValue("--floor") == null) _map.ShowFloor((Floor + 1) % World.Floors.Count); await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
        while (Time.GetTicksMsec() - start < 2000) { await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); frames++; }
        GD.Print($"{frames / 2.0} frames per second at {Speed}x with {World.Creatures.Count} creatures");
        await ToSignal(RenderingServer.Singleton, RenderingServerInstance.SignalName.FramePostDraw);
        GD.Print($"frames per second {Engine.GetFramesPerSecond()}");
        GD.Print(GetViewport().GetTexture().GetImage().SavePng(file));
        GetTree().Quit();
    }
}
