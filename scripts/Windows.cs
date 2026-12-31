using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Godot;
using IsekaiSim;

namespace IsekaiDungeon;

/// <summary>A window beside the list of floors. Only one is open at a time.</summary>
public abstract partial class GameWindow : PanelContainer
{
    public Main Main = null!;
    protected VBoxContainer Box = null!;
    protected HBoxContainer Bar = null!;
    protected abstract string Title { get; }
    protected virtual float Wide => 700;
    /// <summary>What scrolls when it is longer than the screen. The window is only as tall as it needs to be.</summary>
    protected ScrollContainer? Scroll;
    protected World World => Main.World;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Stop;
        AddThemeStyleboxOverride("panel", Ui.Box(Ui.Surface with { A = 0.98f }, 20, 16, 4));
        const float x = Hud.Edge + Hud.FloorsWidth + 8, y = Hud.Edge + Hud.Row + 8;
        Position = new Vector2(x, y);
        CustomMinimumSize = new Vector2(Wide, 0);
        Visible = false;
        Box = Ui.Gap(new VBoxContainer(), 12);
        AddChild(Box);
        Bar = Ui.Gap(new HBoxContainer(), 2);
        var title = Ui.Text(Title, 20, Ui.Ink, Ui.SerifBold);
        title.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        Bar.AddChild(title);
        Build();
        Bar.AddChild(SignButton.Make(Sign.Close, "Key: Escape", () => Visible = false));
        Box.AddChild(Bar);
        Box.MoveChild(Bar, 0);
    }

    public void Toggle()
    {
        Visible = !Visible;
        if (!Visible) return;
        Opened();
        Refresh();
    }

    protected T Scrolling<T>(T content) where T : Control
    {
        Scroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        Scroll.AddChild(content);
        Box.AddChild(Scroll);
        return content;
    }

    /// <summary>A long text that scrolls with the window.</summary>
    protected RichTextLabel Story(bool story = false)
    {
        var t = Ui.Rich(id => Main.SelectById(int.Parse(id)), story);
        t.FitContent = true;
        t.ScrollActive = false;
        return Scrolling(t);
    }

    public override void _Process(double delta)
    {
        if (!Visible || Scroll == null) return;
        var content = Scroll.GetChild<Control>(0);
        float rest = GetViewportRect().Size.Y - Position.Y - Hud.Edge - (Size.Y - Scroll.Size.Y);
        float tall = Math.Clamp(content is RichTextLabel text ? text.GetContentHeight() + 2 : content.GetCombinedMinimumSize().Y, 20, Math.Max(100, rest));
        if (Math.Abs(Scroll.CustomMinimumSize.Y - tall) > 1) { Scroll.CustomMinimumSize = new Vector2(0, tall); ResetSize(); }
    }

    protected abstract void Build();
    protected virtual void Opened() { }
    public abstract void Refresh();

    /// <summary>Names of pages at the top, of which one is chosen.</summary>
    protected void Pages(string[] names, Action<string> chosen, string first)
    {
        var buttons = new List<Button>();
        foreach (string n in names)
        {
            var b = Ui.Button(n, "", () => { foreach (var o in buttons) o.SetPressedNoSignal(o.Text == n); chosen(n); }, true);
            b.SetPressedNoSignal(n == first);
            buttons.Add(b);
            Bar.AddChild(b);
        }
        Bar.AddChild(new Control { CustomMinimumSize = new Vector2(12, 0) });
    }
}

/// <summary>All lineages with their numbers. Every line has its own scale, so nine dragons are as easy to read as two thousand rats.</summary>
public partial class PeoplesWindow : GameWindow
{
    protected override string Title => "Who lives here";
    private VBoxContainer _rows = null!;
    private readonly List<(string Id, List<SpeciesDef> Members, Label Forms, Label Count, Label Change, Spark Line)> _shown = [];
    private string _order = "";

    protected override void Build()
    {
        _rows = Scrolling(Ui.Gap(new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill }, 2));
        var note = Ui.Text("The line shows the whole history, each on its own scale. The change is over the last ten days.", 13, Ui.Dim);
        Box.AddChild(note);
    }

    protected override void Opened() => _order = "";

    public override void Refresh()
    {
        var now = World.Creatures.GroupBy(c => c.Species).ToDictionary(g => g.Key, g => g.Count());
        var groups = Main.LivingLineages.Select(l => (l.Id, l.Members, Total: l.Members.Sum(m => now.GetValueOrDefault(m)))).ToList();
        // The order is only decided when the window opens, so that no line runs away from the mouse.
        string order = string.Join(",", groups.Select(g => g.Id).Order());
        if (order != _order)
        {
            _order = order;
            _shown.Clear();
            Ui.Clear(_rows);
            foreach (var (id, members, _) in groups.OrderByDescending(g => g.Total)) AddRow(id, members);
        }
        foreach (var (id, members, forms, count, change, line) in _shown)
        {
            int total = members.Sum(m => now.GetValueOrDefault(m));
            count.Text = total > 0 ? $"{total:#,0}" : members[0].Undead ? "none" : "gone";
            count.AddThemeColorOverride("font_color", Ui.C(total > 0 ? Ui.Ink : Ui.Dim));
            var evolved = members.Where(m => (m.Tier > 0 || m.Undead || m.Caste != "") && now.ContainsKey(m)).OrderByDescending(m => m.Tier).ToList();
            forms.Text = string.Join(", ", evolved.Select(m => Texts.Many(now[m], (m.Caste != "" ? m.Name.Replace("Ant ", "") : m.Name).ToLowerInvariant())));
            forms.TooltipText = forms.Text;
            forms.Visible = forms.Text != "";
            line.Values = World.History.Select(h => members.Sum(m => h[Main.Content.Species.IndexOf(m)])).ToArray();
            line.QueueRedraw();
            int before = line.Values.Length > 0 ? line.Values[Math.Max(0, line.Values.Length - 11)] : total;
            change.Text = total == before ? "" : $"{total - before:+#,0;−#,0}";
        }
    }

    private void AddRow(string id, List<SpeciesDef> members)
    {
        var s = members.Find(m => m.Caste == "worker") ?? members[0];
        var row = Ui.Gap(new HBoxContainer { CustomMinimumSize = new Vector2(0, 44), TooltipText = s.Description, MouseFilter = MouseFilterEnum.Pass }, 12);
        row.AddChild(new TextureRect
        {
            Texture = Main.Sprites.Icon(s.Id, new Look(0.45f, 0.4f, 3, Colors.White, 0)), CustomMinimumSize = new Vector2(32, 32), SizeFlagsVertical = SizeFlags.ShrinkCenter, MouseFilter = MouseFilterEnum.Ignore,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered, TextureFilter = TextureFilterEnum.Nearest,
        });
        var words = Ui.Gap(new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ShrinkCenter, MouseFilter = MouseFilterEnum.Ignore }, 0);
        words.AddChild(Ui.Text(id.Capitalize(), 15));
        var forms = Ui.Text("", 13, Ui.Dim);
        forms.ClipText = true;
        forms.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        forms.MouseFilter = MouseFilterEnum.Pass;
        words.AddChild(forms);
        row.AddChild(words);
        var line = new Spark { CustomMinimumSize = new Vector2(190, 32), SizeFlagsVertical = SizeFlags.ShrinkCenter };
        row.AddChild(line);
        var count = Ui.Text("", 15, Ui.Ink, Ui.SansMedium);
        var change = Ui.Text("", 13, Ui.Dim);
        foreach (var (l, wide) in new[] { (count, 56), (change, 46) })
        {
            l.CustomMinimumSize = new Vector2(wide, 0);
            l.HorizontalAlignment = HorizontalAlignment.Right;
            row.AddChild(l);
        }
        _rows.AddChild(row);
        _shown.Add((id, members, forms, count, change, line));
    }

    /// <summary>A small line of one number over time. The mouse reads single days.</summary>
    private partial class Spark : Control
    {
        public int[] Values = [];
        private float _mouse = -1;

        public override void _Ready() => MouseExited += () => { _mouse = -1; QueueRedraw(); };
        public override void _GuiInput(InputEvent e) { if (e is InputEventMouseMotion m) { _mouse = m.Position.X; QueueRedraw(); } }

        public override void _Draw()
        {
            int n = Values.Length;
            DrawLine(new Vector2(0, Size.Y - 1), new Vector2(Size.X, Size.Y - 1), Ui.Hair);
            if (n < 2) return;
            float top = Math.Max(1, Values.Max());
            Vector2 At(int day) => new(Size.X * day / (n - 1), 3 + (Size.Y - 5) * (1 - Values[day] / top));
            int points = Math.Min(n, (int)Size.X);
            DrawPolyline(Enumerable.Range(0, points).Select(i => At(i * (n - 1) / (points - 1))).ToArray(), Ui.C(Ui.Soft), 1.5f, true);
            if (_mouse < 0) return;
            int day = Mathf.Clamp(Mathf.RoundToInt(_mouse / Size.X * (n - 1)), 0, n - 1);
            var p = At(day);
            DrawCircle(p, 3, Ui.C(Ui.Ink));
            string text = $"day {day + 1}: {Values[day]:#,0}";
            float wide = Ui.Sans.GetStringSize(text, HorizontalAlignment.Left, -1, 13).X + 12;
            var box = new Rect2(Mathf.Clamp(p.X - wide / 2, 0, Size.X - wide), p.Y > 24 ? p.Y - 25 : p.Y + 7, wide, 19);
            DrawStyleBox(Ui.Box(new Color(0.06f, 0.057f, 0.053f)), box);
            DrawString(Ui.Sans, box.Position + new Vector2(6, 14), text, HorizontalAlignment.Left, -1, 13, Ui.C(Ui.Ink));
        }
    }
}

/// <summary>Everything that has happened, as a book of days.</summary>
public partial class ChronicleWindow : GameWindow
{
    protected override string Title => "Chronicle";
    private RichTextLabel _text = null!;
    private LineEdit _search = null!;
    private int _least = (int)Importance.Major;
    private (int, long, int, string) _shown;

    protected override void Build()
    {
        _search = new LineEdit { PlaceholderText = "Search", ClearButtonEnabled = true, CustomMinimumSize = new Vector2(170, 0) };
        _search.TextChanged += _ => Refresh();
        Bar.AddChild(_search);
        Bar.AddChild(new Control { CustomMinimumSize = new Vector2(8, 0) });
        Pages(["Great events", "More", "Everything"], n => { _least = n switch { "Great events" => (int)Importance.Major, "More" => (int)Importance.Normal, _ => 0 }; Refresh(); }, "Great events");
        _text = Story(true);
    }

    protected override void Opened() => _shown = default;

    public override void Refresh()
    {
        var log = World.Chronicle;
        var state = (log.Count, log.Count > 0 ? log[^1].Tick : 0, _least, _search.Text);
        if (state == _shown) return;
        _shown = state;
        var sb = new StringBuilder();
        foreach (string p in Main.Content.Problems) sb.Append(Ui.Paint(Ui.Bad, $"Mod problem: {Ui.Safe(p)}") + "\n");
        string day = "";
        // The newest day is on top.
        foreach (var e in Enumerable.Reverse(log).Where(e => (int)e.Importance >= _least && (_search.Text == "" || e.Text.Contains(_search.Text, StringComparison.OrdinalIgnoreCase))).Take(300))
        {
            string date = World.DateText(e.Tick).Replace("Day", "day");
            if (date != day) { sb.Append($"{(day == "" ? "" : "\n")}{Ui.Paint(Ui.Dim, $"[font_size=13]{date}[/font_size]")}\n"); day = date; }
            string text = Ui.Safe(e.Text);
            if (e.Importance == Importance.Historic) text = $"[b]{text}[/b]";
            text = Ui.Paint(e.Importance >= Importance.Major ? Ui.Ink : e.Importance == Importance.Normal ? Ui.Soft : Ui.Dim, text);
            sb.Append(e.CreatureId >= 0 ? $"[url={e.CreatureId}]{text}[/url]\n" : text + "\n");
        }
        if (day == "") sb.Append(Ui.Paint(Ui.Dim, _search.Text == "" ? "Nothing to tell yet." : "Nothing found."));
        _text.Text = sb.ToString().TrimEnd('\n');
    }
}

/// <summary>The town above the dungeon: who is on the way, what is wanted, and what it costs.</summary>
public partial class TownWindow : GameWindow
{
    protected override string Title => "Town";
    private RichTextLabel _text = null!;
    private string _page = "Parties";

    protected override void Build()
    {
        Pages(["Place", "Parties", "Quests", "Market", "Guild", "News"], p => { _page = p; Scroll!.ScrollVertical = 0; Refresh(); }, _page);
        _text = Story();
    }

    public override void Refresh()
    {
        if (World.Town is not { } t) { Visible = false; return; }
        ((Label)Bar.GetChild(0)).Text = t.Name;
        var sb = new StringBuilder();
        switch (_page) { case "Place": Place(sb, t); break; case "Parties": Parties(sb, t); break; case "Quests": Quests(sb, t); break; case "Market": Market(sb, t); break; case "News": News(sb, t); break; default: Guild(sb, t); break; }
        string text = sb.ToString().TrimEnd('\n');
        if (_text.Text == text) return;
        // The paper is a story, everything else is a list of facts.
        bool paper = _page == "News";
        _text.AddThemeFontOverride("normal_font", paper ? Ui.Serif : Ui.Sans);
        _text.AddThemeFontOverride("bold_font", paper ? Ui.SerifBold : Ui.SansMedium);
        foreach (string size in new[] { "normal_font_size", "bold_font_size" }) _text.AddThemeFontSizeOverride(size, paper ? 15 : 14);
        _text.Text = text;
    }

    private static string Cell(string text, bool grow = false, string extra = "") => $"[cell {(grow ? "expand=1 shrink=false " : "")}padding=0,3,18,3]{text}[/cell]";

    private void Parties(StringBuilder sb, Town t)
    {
        string mood = t.Prosperity > 1.6 ? "The town is booming." : t.Prosperity > 0.8 ? "The town is doing well." : t.Prosperity > 0.4 ? "The town is getting by." : "The town is struggling.";
        string fame = t.RenownLevel switch { 0 => "Outside the region nobody has heard of this dungeon.", 1 => "The region speaks of this dungeon, and better adventurers arrive.", 2 => "The kingdom fears this dungeon and sends its best.", 3 => "The dungeon is feared across the continent. Heroes come to end it.", _ => "The whole world knows this dungeon. Legends are on their way." };
        sb.Append(Ui.Paint(Ui.Soft, $"{mood} {fame}") + "\n");
        if (t.Parties.Count == 0) sb.Append(Ui.Paint(Ui.Dim, "\nNobody is in the dungeon right now.") + "\n");
        foreach (var p in t.Parties)
        {
            string state = p.State switch { PartyState.Travelling => $"on the way to floor {p.TargetFloor}", PartyState.Hunting => $"on floor {p.TargetFloor}", _ => "coming home" };
            Ui.Head(sb, Ui.Safe(p.Name), state);
            sb.Append(string.Join(", ", p.Members.Select(m => $"{Ui.LinkTo(m)} {Ui.Paint(Ui.Dim, $"{m.Person!.Class?.Name.ToLowerInvariant()} {m.Level}")}")) + "\n");
            if (p.Lost > 0) sb.Append(Ui.Paint(Ui.Bad, $"{p.Lost} lost") + "\n");
            if (p.Quest != null) sb.Append(Ui.Paint(Ui.Dim, $"Quest: {Ui.Safe(p.Quest.Text)}") + "\n");
        }
    }

    /// <summary>The paper knows only what the town knows, and a part of it is wrong.</summary>
    private void News(StringBuilder sb, Town t)
    {
        if (t.Papers.Count == 0) { sb.Append(Ui.Paint(Ui.Dim, "The first issue is still being written. The paper comes out every ten days.")); return; }
        foreach (var page in t.Papers.Take(6))
        {
            sb.Append($"{(sb.Length > 0 ? "\n\n" : "")}{Ui.Paint(Ui.Dim, $"The {Ui.Safe(t.Name)} Lantern, {World.DateText(page.Tick).Replace("Day", "day")}")}\n");
            foreach (var (head, text) in page.Parts) sb.Append($"\n[b]{Ui.Safe(head)}[/b]\n{Ui.Paint(Ui.Soft, Ui.Safe(text))}\n");
        }
    }

    /// <summary>What has become of the town, who lives where, and since when.</summary>
    private void Place(StringBuilder sb, Town t)
    {
        int empty = t.Buildings.Count(b => b.Kind == "house" && b.State != BuildingState.Standing);
        sb.Append(Ui.Paint(Ui.Soft, $"{t.Name} is a {t.LevelName} with {t.Homes} homes and {t.Folk.Count} citizens.{(empty > 0 ? $" {(empty == 1 ? "One house stands" : $"{empty} houses stand")} empty or in ruins." : "")}{(t.Things.Count(o => o.Kind == "statue_hero") is > 0 and var n ? $" {(n == 1 ? "A statue on the square remembers" : $"{n} statues on the square remember")} the great dead." : "")}") + "\n");
        var work = t.Buildings.Where(b => b.Work != BuildingWork.None).ToList();
        if (work.Count > 0) { Ui.Head(sb, "The carpenters are busy"); foreach (var b in work) sb.Append($"{Ui.Safe(World.NameOf(b) == "Empty house" ? "A new house" : World.NameOf(b))}  {Ui.Paint(Ui.Dim, $"{b.Progress:P0}")}\n"); }
        Ui.Head(sb, "Homes", "oldest first");
        sb.Append("[table=2]");
        foreach (var b in t.Buildings.Where(b => b is { Kind: "house", State: BuildingState.Standing }).OrderBy(b => b.Built))
            sb.Append(Cell(Ui.Hint(string.Join(" ", b.Story.TakeLast(5).Select(s => $"{World.DateText(s.Tick)}: {s.Text}.")), Ui.Safe(b.Family)), false) + Cell(string.Join(", ", World.Residents(t, b).Select(c => $"[url={c.Id}][color={Ui.Link}]{Ui.Safe(c.Name.Split(' ')[0])}[/color][/url]")), true));
        sb.Append("[/table]");
    }

    private void Quests(StringBuilder sb, Town t)
    {
        if (t.Quests.Count == 0) { sb.Append(Ui.Paint(Ui.Dim, "The board is empty.")); return; }
        sb.Append("[table=3]" + Cell(Ui.Paint(Ui.Dim, "Wanted"), true) + Cell(Ui.Paint(Ui.Dim, "Rank")) + Cell(Ui.Paint(Ui.Dim, "Gold")));
        foreach (var q in t.Quests.OrderBy(q => q.TakenBy != null).ThenByDescending(q => q.Reward))
        {
            string color = q.TakenBy != null ? Ui.Dim : Ui.Ink;
            sb.Append(Cell(Ui.Paint(color, Ui.Safe(q.Text) + (q.TakenBy != null ? $", taken by {Ui.Safe(q.TakenBy.Name)}" : "")), true) + Cell(Ui.Paint(color, World.RankName(q.Rank))) + Cell(Ui.Paint(color, $"{q.Reward:0}")));
        }
        sb.Append("[/table]");
    }

    private void Market(StringBuilder sb, Town t)
    {
        if (t.Dish is { } dish) { Ui.Head(sb, "At the inn"); sb.Append($"\"{Ui.Safe(dish.Name)}\", eaten {dish.Eaten} times\n"); }
        if (t.Pawns.Count > 0)
        {
            Ui.Head(sb, "In the pawnshop", "skills that somebody had to leave");
            sb.Append("[table=3]");
            foreach (var x in t.Pawns.OrderByDescending(x => x.Price))
                if (Main.Content.Skills.Find(s => s.Id == x.Skill) is { } d) sb.Append(Cell(Ui.Hint(d.Description, Ui.Paint(Ui.RarityHex(d.Rarity), $"{Ui.Safe(d.Name)} {x.Level}")), true) + Cell(Ui.Paint(Ui.Dim, $"of {Ui.Safe(x.OwnerName)}")) + Cell(World.TickCount > x.Due ? $"{x.Price * 1.6:0} gold" : Ui.Paint(Ui.Dim, "not for sale yet")));
            sb.Append("[/table]\n");
        }
        if (sb.Length > 0) Ui.Head(sb, "Materials");
        sb.Append("[table=3]" + Cell(Ui.Paint(Ui.Dim, "Goods"), true) + Cell(Ui.Paint(Ui.Dim, "In stock")) + Cell(Ui.Paint(Ui.Dim, "Gold each")));
        foreach (var m in Main.Content.Materials.OrderByDescending(m => t.Stock.GetValueOrDefault(m.Id)))
        {
            double f = t.PriceFactor(m.Id);
            if (t.Stock.GetValueOrDefault(m.Id) == 0) continue;
            sb.Append(Cell(m.Name, true) + Cell(t.Stock.GetValueOrDefault(m.Id).ToString()) + Cell($"{m.Value * f:0.0}{(f > 1.5 ? Ui.Paint(Ui.Good, "  scarce") : f < 0.7 ? Ui.Paint(Ui.Dim, "  plenty") : "")}"));
        }
        sb.Append("[/table]\n");
        if (t.Shop.Count == 0) return;
        Ui.Head(sb, "In the shop", $"{t.SmithTitle.ToLowerInvariant()} of level {t.SmithLevel}");
        sb.Append("[table=2]");
        foreach (var i in t.Shop.OrderByDescending(i => i.Worth).Take(14)) sb.Append(Cell(Ui.Hint(i.Def.Description, Ui.Paint(Ui.RarityHex(i.Def.Rarity), Ui.Safe(i.FullName))), true) + Cell($"{World.ShopPrice(i):0} gold"));
        sb.Append("[/table]");
    }

    private void Guild(StringBuilder sb, Town t)
    {
        var guild = World.Creatures.Where(c => c.Person is { Job: "" }).OrderByDescending(c => c.Person!.Rank).ThenByDescending(c => c.TotalLevel).ToList();
        sb.Append(Ui.Paint(Ui.Soft, $"{guild.Count} members. {t.Fallen} have fallen, {t.Left} have left, {t.Retired} retired rich. {t.QuestsDone} quests done, deepest floor {t.DeepestKnown}.") + "\n\n");
        sb.Append("[table=4]" + Cell(Ui.Paint(Ui.Dim, "Name"), true) + Cell(Ui.Paint(Ui.Dim, "Class")) + Cell(Ui.Paint(Ui.Dim, "Rank")) + Cell(Ui.Paint(Ui.Dim, "Level")));
        foreach (var c in guild) sb.Append(Cell(Ui.LinkTo(c, true), true) + Cell(c.Person!.Class?.Name ?? "") + Cell(World.RankName(c.Person.Rank)) + Cell(c.Level.ToString()));
        sb.Append("[/table]\n");
        if (t.Known.Count == 0) return;
        Ui.Head(sb, "What the guild knows about monsters");
        sb.Append("[table=3]");
        foreach (var (id, k) in t.Known.OrderByDescending(k => k.Value.Killed)) sb.Append(Cell(id.Capitalize(), true) + Cell($"{k.Killed} killed") + Cell(t.Protected.ContainsKey(id) ? Ui.Paint(Ui.Warn, "hunting forbidden") : $"down to floor {k.DeepestFloor}"));
        sb.Append("[/table]");
    }
}

public partial class LoadWindow : GameWindow
{
    protected override string Title => "Load a world";
    protected override float Wide => 520;
    private VBoxContainer _list = null!;

    protected override void Build()
    {
        _list = Scrolling(Ui.Gap(new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill }, 2));
        Box.AddChild(Ui.Text("The game also saves by itself every ten minutes and when you close it.", 13, Ui.Dim));
    }

    public override void Refresh() { }

    protected override void Opened()
    {
        Ui.Clear(_list);
        var saves = Saves.All();
        if (saves.Count == 0) _list.AddChild(Ui.Text("Nothing saved yet. F5 saves this world.", 14, Ui.Dim));
        for (int i = 0; i < saves.Count; i++)
        {
            var s = saves[i];
            var b = Ui.Button($"{s.Name}\n{(s.Info == null ? "cannot be read" : $"{s.Info.Date}, {s.Info.Creatures:#,0} creatures")}. Saved {s.Written:d MMM, HH:mm}", "", () => { Visible = false; Main.LoadWorld(s.File); });
            b.Name = $"Save{i}";
            b.Alignment = HorizontalAlignment.Left;
            b.Disabled = s.Info == null;
            _list.AddChild(b);
        }
    }
}

/// <summary>Rows of choices for the rules of a world. Used for new worlds and for the one that is running.</summary>
public static class RuleRows
{
    public static void Fill(Container box, WorldRules r, bool fresh, Action changed)
    {
        Ui.Clear(box);
        void Row(string name, string note, params (string Text, bool On, Action Set)[] choices)
        {
            var row = Ui.Gap(new HBoxContainer { TooltipText = note, MouseFilter = Control.MouseFilterEnum.Pass }, 2);
            var l = Ui.Text(name, 14, Ui.Soft);
            l.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            row.AddChild(l);
            foreach (var (text, on, set) in choices)
            {
                var b = Ui.Button(text, note, () => { set(); Fill(box, r, fresh, changed); changed(); }, true);
                b.SetPressedNoSignal(on);
                row.AddChild(b);
            }
            box.AddChild(row);
        }
        if (fresh) Row("Kinds of creatures", "How many of all peoples and monsters live here at the start. Every world gets its own mix.",
            ("Few", r.Kinds == Variety.Few, () => r.Kinds = Variety.Few), ("Many", r.Kinds == Variety.Many, () => r.Kinds = Variety.Many), ("All", r.Kinds == Variety.All, () => r.Kinds = Variety.All));
        if (fresh) Row("Size of the floors", "Larger floors have room for more creatures, more burrows and more stairs. Huge ones make the years pass more slowly.",
            ("Normal", r.Size == FloorSize.Normal, () => r.Size = FloorSize.Normal), ("Large", r.Size == FloorSize.Large, () => r.Size = FloorSize.Large), ("Huge", r.Size == FloorSize.Huge, () => r.Size = FloorSize.Huge));
        Row("Newcomers", "Kinds that were not here at the start find their way in over the years.", ("Off", !r.Newcomers, () => r.Newcomers = false), ("On", r.Newcomers, () => r.Newcomers = true));
        Row("Waves of mana", "Now and then mana wells up in the depths and climbs through the floors like a tide. Strong monsters rise with it. Only the strongest waves reach the town.",
            ("Off", r.Waves == WaveRate.Off, () => r.Waves = WaveRate.Off), ("Rare", r.Waves == WaveRate.Rare, () => r.Waves = WaveRate.Rare), ("Usual", r.Waves == WaveRate.Usual, () => r.Waves = WaveRate.Usual), ("Often", r.Waves == WaveRate.Often, () => r.Waves = WaveRate.Often));
        Row("The System corrects itself", "Skills that everybody uses become weaker, forgotten ones become stronger.",
            ("Off", r.SystemBalance == 0, () => r.SystemBalance = 0), ("Gently", r.SystemBalance == 1, () => r.SystemBalance = 1), ("Strongly", r.SystemBalance == 2, () => r.SystemBalance = 2));
        if (r.SystemBalance > 0) Row("How often", "Years between two corrections.", new[] { 1, 3, 5, 10 }.Select(y => (y == 1 ? "Every year" : $"{y} years", r.SystemYears == y, (Action)(() => r.SystemYears = y))).ToArray());
    }
}

/// <summary>A short welcome for everyone who is here for the first time.</summary>
public partial class HelpWindow : GameWindow
{
    protected override string Title => "How to play";
    protected override float Wide => 620;
    private RichTextLabel _text = null!;
    protected override void Build() => _text = Story(true);
    public override void Refresh() { }

    protected override void Opened()
    {
        var sb = new StringBuilder();
        void Say(string text) => sb.Append(Ui.Paint(Ui.Soft, text) + "\n\n");
        Say("This world runs by itself. Monsters hunt, have young, learn, evolve, and remember who hurt or helped them. Above them people build a town, and send their adventurers down the stairs. You do not have to do anything. You watch, and stories happen.");
        sb.Append("[b]Watch[/b]\n");
        Say("Click a creature to open its card. Its page \"Life\" is its story so far. The sign beside its name lets the view follow it. Drag with the right mouse button, zoom with the wheel, and choose a floor on the left.");
        Say("The deeper a floor lies, the denser is its mana, and the stronger are those who live there. Now and then a wave of mana climbs through the floors like a tide, and they come up with it. Few waves reach the town.");
        sb.Append("[b]Let time pass[/b]\n");
        Say("The clock is at the top left. Space pauses, 1 to 4 set the speed. The last sign, or the key E, runs until something important happens and takes you there. That is the best way to find your first story.");
        sb.Append("[b]Look around[/b]\n");
        Say("Everything else opens from the bar at the top right: who lives here, the town with its newspaper, the chronicle, and the book of all forms and skills. Escape closes whatever is open.");
        sb.Append("[b]Take part[/b]\n");
        Say("In God mode, key H, you can bless, curse, shape the land, or create your own being and send it into the world as a reborn soul. Somebody keeps count of those you bring back from the dead.");
        sb.Append("[b]Begin again[/b]\n");
        Say("Every new dungeon has its own mix of creatures. You find it in the menu, with the rules you can choose. The game saves by itself every ten minutes and when you close it.");
        sb.Append(Ui.Paint(Ui.Dim, $"{Main.Version}. This is an early version. Things will be unbalanced, and some of them will surprise you more than they should."));
        _text.Text = sb.ToString();
    }
}

/// <summary>The rules of the running world.</summary>
public partial class RulesWindow : GameWindow
{
    protected override string Title => "World rules";
    protected override float Wide => 460;
    private VBoxContainer _rows = null!;
    protected override void Build()
    {
        Box.AddChild(_rows = Ui.Gap(new VBoxContainer(), 4));
        Box.AddChild(Ui.Text("Changes count from now on, for this world only.", 13, Ui.Dim));
    }
    protected override void Opened() => RuleRows.Fill(_rows, World.Rules, false, ResetSize);
    public override void Refresh() { }
}

public partial class NewWorldWindow : GameWindow
{
    protected override string Title => "New world";
    protected override float Wide => 480;
    private LineEdit _seed = null!;
    private string _kind = "";
    private WorldRules _rules = WorldRules.Usual;
    private VBoxContainer _choices = null!;
    private readonly List<(Button Button, string Id)> _kinds = [];

    protected override void Build()
    {
        var list = Ui.Gap(new VBoxContainer(), 2);
        foreach (var d in Main.Content.Worlds.Values.OrderByDescending(d => d.Floors.Count))
        {
            int below = d.Floors.Count(f => !f.Town);
            string about = below < 2 ? "One floor, no town" : $"{below} floors, and the core digs deeper{(d.Floors.Exists(f => f.Town) ? ". A town lies above" : "")}";
            var b = Ui.Button($"{d.Name}\n{about}", "", () => { _kind = d.Id; Refresh(); }, true);
            b.Alignment = HorizontalAlignment.Left;
            _kinds.Add((b, d.Id));
            list.AddChild(b);
        }
        Box.AddChild(list);
        Box.AddChild(new HSeparator());
        Box.AddChild(_choices = Ui.Gap(new VBoxContainer(), 4));
        Box.AddChild(new HSeparator());
        var row = Ui.Gap(new HBoxContainer(), 8);
        _seed = new LineEdit { PlaceholderText = "World number, or empty for a surprise", SizeFlagsHorizontal = SizeFlags.ExpandFill, TooltipText = "The same number always makes the same world" };
        row.AddChild(_seed);
        row.AddChild(Ui.Main(Ui.Button("Begin", "", () =>
        {
            Visible = false;
            Main.NewWorld(ulong.TryParse(_seed.Text.Trim(), out ulong n) ? n : (ulong)GD.RandRange(1, 99999), _kind, _rules);
        })));
        Box.AddChild(row);
    }

    protected override void Opened() { _rules = WorldRules.Usual; RuleRows.Fill(_choices, _rules, true, ResetSize); _kind = World.Def.Id; _seed.Text = ""; _seed.TooltipText = $"The same number always makes the same world. This one is {World.Seed}"; }
    public override void Refresh() { foreach (var (b, id) in _kinds) b.SetPressedNoSignal(id == _kind); }
}
