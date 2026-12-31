using System.Collections.Generic;
using System.Linq;
using System.Text;
using Godot;
using IsekaiSim;

namespace IsekaiDungeon;

/// <summary>The first thing anybody sees: three sentences, and somebody to follow.</summary>
public partial class WelcomeWindow : GameWindow
{
    protected override string Title => "A world that lives without you";
    protected override float Wide => 560;

    protected override void Build()
    {
        var text = Ui.Rich(Main.Follow, true);
        text.FitContent = true;
        text.ScrollActive = false;
        text.Text = Ui.Paint(Ui.Soft, "Below the small town lies a dungeon. Everybody in it has a name, a family or an appetite, and most of them have all three.\n\nThere is nothing to win. You watch, and stories happen: somebody loses a brother, finds an axe, and is a king two years later. Or not.\n\nIt is easiest to begin with one of them.");
        Box.AddChild(text);
        var row = Ui.Gap(new HBoxContainer(), 8);
        row.AddChild(Ui.Main(Ui.Button("Show me somebody", "Goes to somebody worth following", () => { Visible = false; Main.ShowSomebody(true); })));
        row.AddChild(Ui.Button("I will look around myself", "", () => Visible = false));
        row.AddChild(Ui.Spring());
        row.AddChild(Ui.Button("How everything works", "Key: F1", () => { Visible = false; Main.ShowHelp(); }));
        Box.AddChild(row);
    }

    public override void Refresh() { }
}

/// <summary>After a long run at great speed: what a returning reader should know first.</summary>
public partial class MeanwhileWindow : GameWindow
{
    protected override string Title => "Meanwhile";
    protected override float Wide => 640;
    private RichTextLabel _text = null!;
    protected override void Build() => _text = Story(true);
    public override void Refresh() { }

    /// <summary>Fills the page. False if there is nothing worth telling.</summary>
    public bool Tell(long since)
    {
        var lines = World.Meanwhile(since);
        if (lines.Count < 2) return false;
        var sb = new StringBuilder();
        string From(long t) => World.DateText(t).Replace("Day", "day");
        sb.Append(Ui.Paint(Ui.Dim, $"{From(since)} to {From(World.TickCount)}") + "\n\n");
        foreach (var (text, _) in lines) sb.Append(Ui.Paint(Ui.Soft, Main.Links.Make(text)) + "\n\n");
        _text.Text = sb.ToString().TrimEnd('\n');
        return true;
    }
}

/// <summary>One hint at a time, and only when it helps.</summary>
public sealed class Hints(Main main)
{
    private readonly Queue<(double After, string Text)> _next = [];
    private double _wait;

    public void Begin()
    {
        _next.Clear();
        _next.Enqueue((9, "The card on the right tells who it is. \"Life\" is what has happened to it so far"));
        _next.Enqueue((16, "Space stops the time, 1 to 4 set the speed. The wheel zooms, the right mouse button drags"));
        _next.Enqueue((18, "A star, key K: you will hear of everything that happens to it, and the time stops if it dies"));
        _next.Enqueue((20, "E lets the world run until something great happens. J finds everybody and everything"));
        _wait = _next.Peek().After;
    }

    public void Pass(double delta)
    {
        if (_next.Count == 0 || (_wait -= delta) > 0) return;
        main.Tell(_next.Dequeue().Text, 11);
        if (_next.Count > 0) _wait = _next.Peek().After;
    }
}

/// <summary>For those who come back: the world they left, one click away.</summary>
public partial class ReturnWindow : GameWindow
{
    protected override string Title => "Welcome back";
    protected override float Wide => 580;
    private VBoxContainer _list = null!;
    protected override void Build() => Box.AddChild(_list = Ui.Gap(new VBoxContainer(), 4));
    public override void Refresh() { }

    protected override void Opened()
    {
        Ui.Clear(_list);
        var saves = Saves.All().Where(s => s.Info != null).Take(3).ToList();
        for (int i = 0; i < saves.Count; i++)
        {
            var s = saves[i];
            string name = s.Name.StartsWith("Autosave ") ? s.Name[9..] : s.Name;
            var b = Ui.Button($"{(i == 0 ? "Go on: " : "")}{name}\n{s.Info!.Date}, {s.Info.Creatures:#,0} creatures", "", () => { Visible = false; Main.LoadWorld(s.File); });
            b.Alignment = HorizontalAlignment.Left;
            _list.AddChild(i == 0 ? Ui.Main(b) : b);
        }
        var row = Ui.Gap(new HBoxContainer(), 8);
        row.AddChild(Ui.Button("A new world", "", () => { Visible = false; Main.ShowNewWorld(); }));
        row.AddChild(Ui.Button("All saved worlds", "Key: F9", () => { Visible = false; Main.ShowSaves(); }));
        row.AddChild(Ui.Button("What is new", "", () => { Visible = false; Main.ShowWhatIsNew(); }));
        row.AddChild(Ui.Button("Stay in this one", "A dungeon that nobody has seen before", () => { Visible = false; Main.SetSpeed(1); }));
        _list.AddChild(row);
    }
}

/// <summary>What is new in this version, in a few lines.</summary>
public partial class NewsWindow : GameWindow
{
    protected override string Title => $"New in {Main.Version}";
    protected override float Wide => 600;
    private RichTextLabel _text = null!;
    protected override void Build() => _text = Story(true);
    public override void Refresh() { }
    protected override void Opened()
    {
        string file = System.IO.Path.Combine(Main.Root, "data", "whats_new.txt");
        _text.Text = System.IO.File.Exists(file) ? Ui.Paint(Ui.Soft, System.IO.File.ReadAllText(file).Trim()) : "";
    }
}
