using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Godot;
using IsekaiSim;

namespace IsekaiDungeon;

/// <summary>The card of whatever is selected: a creature or the dungeon core. As tall as it needs to be, and gone when nothing is selected.</summary>
public partial class Inspector : PanelContainer
{
    public const float Width = 370;
    private const float FromTop = Hud.Edge + Hud.Row + 8;
    public Main Main = null!;

    private Label _name = null!, _kind = null!, _doing = null!, _level = null!;
    private Button _follow = null!;
    private Meter _health = null!, _food = null!, _mana = null!, _xp = null!;
    private SignButton _star = null!;
    private GridContainer _meters = null!;
    private HBoxContainer _tabs = null!;
    private RichTextLabel _text = null!;
    private ScrollContainer _scroll = null!;
    private string _tab = "About";
    private object? _shown;
    private static readonly string[] Tabs = ["About", "Skills", "Body", "Future", "Family", "Life"];

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Stop;
        AddThemeStyleboxOverride("panel", Ui.Box(Ui.Surface, 16, 14, 4));
        SetAnchorsPreset(LayoutPreset.TopRight);
        GrowHorizontal = GrowDirection.Begin;
        (OffsetLeft, OffsetTop, OffsetRight) = (-Width - Hud.Edge, FromTop, -Hud.Edge);
        CustomMinimumSize = new Vector2(Width, 0);
        Visible = false;
        var box = Ui.Gap(new VBoxContainer(), 10);
        AddChild(box);

        var head = Ui.Gap(new HBoxContainer(), 12);
        head.AddChild(new Portrait { Main = Main });
        var words = Ui.Gap(new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill }, 0);
        _name = Ui.Text("", 20, Ui.Ink, Ui.SerifBold);
        _kind = Ui.Text("", 13, Ui.Dim);
        _doing = Ui.Text("", 14, Ui.Soft);
        foreach (var l in new[] { _name, _kind, _doing })
        {
            l.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            l.CustomMinimumSize = new Vector2(60, 0);
            words.AddChild(l);
        }
        head.AddChild(words);
        _follow = SignButton.Make(Sign.Follow, "The view stays with it. Key: F", () => Main.Following = !Main.Following, true);
        _follow.SizeFlagsVertical = SizeFlags.ShrinkBegin;
        var close = SignButton.Make(Sign.Close, "Key: Escape", () => Main.Select(null));
        close.SizeFlagsVertical = SizeFlags.ShrinkBegin;
        var signs = Ui.Gap(new HBoxContainer { SizeFlagsVertical = SizeFlags.ShrinkBegin }, 0);
        _star = SignButton.Make(Sign.Star, "Keep an eye on it: you will hear of everything that happens to it. Key: K", () => Main.ToggleWatch(), true);
        _star.SizeFlagsVertical = SizeFlags.ShrinkBegin;
        signs.AddChild(_star);
        signs.AddChild(_follow);
        signs.AddChild(close);
        head.AddChild(signs);
        box.AddChild(head);

        _meters = new GridContainer { Columns = 2 };
        _meters.AddThemeConstantOverride("h_separation", 20);
        _meters.AddThemeConstantOverride("v_separation", 6);
        _meters.AddChild(_health = new Meter { Title = "Health", Fill = Ui.C("#c0574c") });
        _meters.AddChild(_food = new Meter { Title = "Food", Fill = Ui.C("#b58d4a") });
        _meters.AddChild(_mana = new Meter { Title = "Mana", Fill = Ui.C("#5f8fb5") });
        _meters.AddChild(_xp = new Meter { Title = "Experience", Fill = Ui.C(Ui.Dim) });
        box.AddChild(_meters);

        _tabs = Ui.Gap(new HBoxContainer(), 2);
        foreach (string t in Tabs)
        {
            var b = Ui.Button(t, "", () => { _tab = t; _scroll.ScrollVertical = 0; Refresh(); }, true);
            b.Name = t;
            _tabs.AddChild(b);
        }
        box.AddChild(_tabs);

        _scroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        _text = Ui.Rich(Clicked);
        _text.FitContent = true;
        _text.ScrollActive = false;
        _scroll.AddChild(_text);
        box.AddChild(_scroll);
    }

    /// <summary>The promise that is being thought about. It is only given with a second click.</summary>
    private World.PromiseChoice? _pledge;

    private void Clicked(string link)
    {
        if (link.StartsWith("pledge:"))
        {
            var kind = Enum.Parse<PromiseKind>(link[7..]);
            _pledge = Main.Selected is { } c && _pledge != new World.PromiseChoice(c.Id, kind) ? new World.PromiseChoice(c.Id, kind) : null;
            Refresh();
        }
        else if (link == "promise" && _pledge is { } word && Main.Selected is { } who && who.Id == word.Who)
        {
            _pledge = null;
            Main.Other.Before(Main.World, $"a promise to {who.Name}");
            var answer = Main.World.MakePromise(word.Kind, who);
            Main.Tell(answer.Text, 6);
            Refresh();
        }
        else if (link == "picture") Keep();
        else Main.Follow(link);
    }

    private const string PictureLink = "\n\n[url=picture][color=" + Ui.Link + "]Save this life as a picture[/color][/url]";

    private async void Keep()
    {
        string file = await Postcard.Make(Main, Main.SelectedDead == null ? Main.Selected : null, Main.SelectedDead);
        if (file == "") { Main.Tell("The picture could not be saved", 5); return; }
        Main.Tell($"Saved: {System.IO.Path.GetFileName(file)}", 5);
        OS.ShellShowInFileManager(file);
    }

    /// <summary>Once a year whoever is watching may give their word.</summary>
    private string Pledges(Creature c)
    {
        var w = Main.World;
        var sb = new StringBuilder();
        if (c.Species.Untouchable || !c.Alive) return "";
        if (w.OpenPromise is { } open)
        {
            bool here = open.Who == c.Id;
            if (!here) return "";
            Ui.Head(sb, "Your promise", $"until {w.DateText(open.Until).Replace("Day", "day").ToLowerInvariant()}");
            sb.Append(Ui.Paint(Ui.Soft, $"\"{PledgeWords(open.Kind)}.\"") + "\n" + Ui.Paint(Ui.Dim, open.Bent == 0 ? "So far luck has not been needed." : $"Luck has been bent {(open.Bent == 1 ? "once" : $"{open.Bent} times")} for it."));
            return "\n\n" + sb;
        }
        if (w.NextPromise > 0)
        {
            var last = w.Promises[^1];
            if (last.Who != c.Id) return "";
            Ui.Head(sb, "Your promise", last.Kept ? "kept" : "broken");
            sb.Append(Ui.Paint(Ui.Soft, $"\"{PledgeWords(last.Kind)}.\"") + "\n" + Ui.Paint(Ui.Dim, Ui.Safe(last.Outcome) + "."));
            return "\n\n" + sb;
        }
        var ways = Enum.GetValues<PromiseKind>().Select(k => (Kind: k, Text: w.PromiseText(k, c))).Where(x => x.Text.Problem == "").ToList();
        if (ways.Count == 0) return "";
        Ui.Head(sb, "Give your word", "one promise a year, to anybody");
        foreach (var (kind, text) in ways)
        {
            bool chosen = _pledge is { } p && p.Who == c.Id && p.Kind == kind;
            sb.Append($"[url=pledge:{kind}][color={(chosen ? Ui.Ink : Ui.Link)}]{text.Words}[/color][/url]\n");
            if (chosen) sb.Append(Ui.Paint(Ui.Dim, text.Hint) + $"\n[url=promise][color={Ui.Good}]Promise it[/color][/url]\n");
        }
        return "\n\n" + sb.ToString().TrimEnd('\n');
    }

    private static string PledgeWords(PromiseKind k) => k switch { PromiseKind.Winter => "You will not die this year", PromiseKind.Gift => "Your child will have a gift", PromiseKind.Enemy => "You will meet your enemy", _ => "You will come home" };

    public override void _Process(double delta)
    {
        if (!Visible) return;
        // As tall as the text, but never taller than the window.
        float rest = GetViewportRect().Size.Y - FromTop - Hud.Edge - (Size.Y - _scroll.Size.Y);
        float tall = Math.Clamp(_text.GetContentHeight() + 4, 20, Math.Max(80, rest));
        if (Math.Abs(_scroll.CustomMinimumSize.Y - tall) > 1) { _scroll.CustomMinimumSize = new Vector2(0, tall); ResetSize(); }
        _follow.SetPressedNoSignal(Main.Following);
        _star.Visible = _follow.Visible;
        _star.SetPressedNoSignal(Main.Selected is { } seen && Main.Watch.Has(seen));
    }

    public void Refresh()
    {
        object? now = Main.CoreSelected ? Main.World : (object?)Main.SelectedPlace ?? (object?)Main.SelectedDead ?? Main.Selected;
        if (!ReferenceEquals(now, _shown)) { _shown = now; _scroll.ScrollVertical = 0; }
        Visible = now != null;
        if (now == null) return;
        string text;
        if (Main.CoreSelected) text = Core();
        else if (Main.SelectedPlace is { } place) text = Site(place);
        else if (Main.SelectedDead is { } gone) text = Gone(gone);
        else
        {
            var c = Main.Selected!;
            var tabs = new Dictionary<string, Func<Creature, string>> { ["About"] = About, ["Skills"] = Skills, ["Life"] = Life };
            if (c.Parts.Count > 0 || c.Biomass >= 0.5) tabs["Body"] = Body;
            if (c.Alive && (c.Person?.Class is { Options.Count: > 0 } || c.EvolvingTo == null && c.Species.Evolutions.Count > 0 || Pledges(c) != "")) tabs["Future"] = Future;
            if (c.MotherId >= 0 || c.Children > 0 || c.Person?.Spouse != null) tabs["Family"] = Family;
            string tab = tabs.ContainsKey(_tab) ? _tab : "About";
            foreach (var b in _tabs.GetChildren().Cast<Button>()) { b.Visible = tabs.ContainsKey(b.Name); b.SetPressedNoSignal(b.Name == tab); }
            Head(c);
            text = tabs[tab](c);
        }
        text = text.TrimEnd('\n');
        if (_text.Text != text) _text.Text = text;
    }

    // ---- A creature ----

    private void Head(Creature c)
    {
        _tabs.Visible = true;
        _follow.Visible = _meters.Visible = c.Alive;
        _name.Text = c.Name; // the title has a line of its own, or a long one would take three
        string sex = c.Species.Reproduction.Mode != "birth" || c.Species.Caste != "" ? "" : c.Female ? "female " : "male ";
        string kind = (c.Adult ? "" : "young ") + sex + (c.Person != null ? World.Describe(c).Replace($"tier {c.Person.Class?.Tier} ", "") : c.Kind.ToLowerInvariant());
        _kind.Text = $"{(c.Title != "" ? $"the {c.Title}\n" : "")}{kind.Capitalize2()}\nLevel {c.Level} of {c.LevelCap}, tier {c.Rung}";
        bool looks = LooksBack.Notices(c);
        _doing.Text = c.Departed && !c.Alive ? "Not here any more" : !c.Alive ? "Dead" : Main.World.DoingBelow(c) is { Length: > 0 } below ? below : looks && !Main.Paused && Main.World.TickCount / 600 % 3 == 0 || looks && Main.Paused ? $"Looks at you. \"{LooksBack.Greeting(c, Main.World.TickCount)}\"" : (InTown(c) ?? Doing(c));
        _doing.AddThemeColorOverride("font_color", Ui.C(!c.Alive ? Ui.Bad : Ui.Soft));
        _health.Show(c.Hp / c.MaxHp, $"{c.Hp:0} / {c.MaxHp:0}");
        _food.Show(c.Energy / c.MaxEnergy, $"{c.Energy / c.MaxEnergy:P0}");
        _mana.Show(c.MaxMp > 0 ? c.Mp / c.MaxMp : 0, $"{Math.Min(c.Mp, c.MaxMp):0} / {c.MaxMp:0}");
        _xp.Show(c.Level >= c.LevelCap ? 1 : c.Xp / c.XpToNext, c.Level >= c.LevelCap ? "full" : $"{c.Xp / c.XpToNext:P0}");
    }

    private string About(Creature c)
    {
        var w = Main.World;
        var sb = new StringBuilder();
        sb.Append($"{Ui.Paint(Ui.Soft, Linked(c, w.Portrait(c)))}\n\n");
        sb.Append("[table=3]");
        foreach (var (name, value) in new[] { ("Strength", c.Strength), ("Endurance", c.Endurance), ("Agility", c.Agility), ("Magic", c.Magic), ("Mind", c.Mind), ("Spirit", c.Spirit) })
            sb.Append($"[cell expand=1 shrink=false padding=0,2,8,4][color={Ui.Dim}]{name}[/color] {value:0}[/cell]");
        sb.Append("[/table]\n");

        var f = new Ui.Facts(sb);
        // First whatever is unusual about this one.
        if (w.SagaOf(c.Id) is { } saga) f.Add("Story", Ui.Page($"saga:{saga.Id}", saga.Title));
        if (c.Duel is { } duel) f.Add("Duel", $"fights {Ui.LinkTo(duel.Challenger == c ? duel.Holder : duel.Challenger)} for the post of {(duel.Post < 0 ? "guardian" : "keeper")}");
        if (c.Poison > 0.5) f.Add("Poisoned", Ui.Paint(Ui.Bad, $"{c.Poison:0} damage left"));
        if (w.IsReborn(c)) f.Add("Soul", "from another world");
        if (w.CrownHolder == c) f.Add("Crown", $"wears the Heavy Crown, holder number {w.CrownLine.Count}");
        if (c.Species.Lives > 1) f.Add("Lives", $"{c.Lives} of {c.Species.Lives} left");
        if (c.Chosen is { } chosen) f.Add("Has chosen", Ui.LinkTo(chosen, true));
        if (w.Creatures.Find(o => o.Chosen == c) is { } cat) f.Add("Chosen by", Ui.LinkTo(cat, true));
        if (c.Person is { Lie: true }) f.Add("Secret", "the great deed they are famous for never happened");
        if (c.IsGuardian) f.Add("Duty", "guardian of the dungeon core");
        if (c.IsKeeper) f.Add("Duty", "keeper of this floor");
        if (c.Master is { } m) f.Add(c.Bond switch { Bond.Tamed => "Tamed by", Bond.Summoned => "Called by", Bond.Contracted => "Contract with", _ => "Serves" }, Ui.LinkTo(m, true));
        if (c.Minions > 0) f.Add("Companions", string.Join(", ", w.Creatures.Where(o => o.Master == c).Take(5).Select(o => Ui.LinkTo(o))));
        if (c.Mask != null) f.Add("Secret", "is not who everybody thinks. It only wears the face");
        if (c.Raid is { } raid) f.Add("Party", $"{Ui.Safe(raid.Name)}, {(raid.State == RaidState.Going ? "on the way to the dungeon upstairs" : raid.HasPrize ? "coming home with a treasure" : "running home")}");
        if (c.Shop is { } shop) f.Add("Shop", shop.Stock.Count == 0 ? "nothing left to sell" : string.Join("\n", shop.Stock.OrderByDescending(i => i.Worth).Take(6).Select(i => $"{Ui.Paint(Ui.RarityHex(i.Def.Rarity), Ui.Safe(i.FullName))} {World.ShopPrice(i) * 1.1:0} gold")));
        if (c.Captor is { } captor) f.Add("Held by", $"{Ui.LinkTo(captor, true)}, for {c.Ransom:0} gold");
        if (c.Prisoner is { } prisoner) f.Add("Guards", Ui.LinkTo(prisoner, true));
        if (c.Species.Book) f.Add("Pages", c.Pages.Count == 0 ? "all empty" : string.Join(", ", c.Pages.TakeLast(8).Select(id => Ui.Safe(Main.Content.Skills.Find(s => s.Id == id)?.Name ?? id))) + (c.Pages.Count > 8 ? $" and {c.Pages.Count - 8} more" : ""));
        if (c.Returned) f.Add("Returned", "was dead once, and should be careful");
        if (c.Guest is { } guest && !c.Species.Worm) f.Add("Lives inside", guest.Friend ? $"{Ui.Safe(guest.Name)}, a good friend" : guest.Hold >= 1 ? Ui.Paint(Ui.Bad, $"{Ui.Safe(guest.Name)}, who decides everything") : guest.Hold > 0.4 ? Ui.Paint(Ui.Warn, "something that has begun to speak") : "something small");
        if (w.Rival?.Body == c) f.Add("Second heart", $"{Count(w.Rival.Floors.Count, "floor")} listen to it: {string.Join(", ", w.Rival.Floors.Order().Select(z => w.FloorNumber(z)))}");
        if (c.SealedUntil > 0) f.Add("Sealed", $"for {Count((int)((c.SealedUntil - w.TickCount) / w.Def.TicksPerDay / w.Def.DaysPerYear) + 1, "year")} more, if nobody opens the door");
        if (c.Person != null && c.Mask == null && c.Species.Lineage is not ("people" or "hollow")) f.Add("Guild card", $"rank {World.RankName(c.Person.Rank)}, the vote was close enough to remember");
        else if (c.PeopleSaved > 0) f.Add("Has saved", Count(c.PeopleSaved, "adventurer"));
        if (w.Town?.Pawns.FindAll(x => x.Owner == c.Id) is { Count: > 0 } pawned) f.Add("Pawned", string.Join(", ", pawned.Select(x => Ui.Safe(Main.Content.Skills.Find(s => s.Id == x.Skill)?.Name ?? x.Skill))));
        if (c.Person is { Carried: > 0 } bearer) f.Add("Brought home", $"{Count(bearer.Carried, "body").Replace("bodys", "bodies")}");
        if (c.Oath is { } oath) f.Add("Unfinished", Ui.Safe(oath.Text));
        if (c.FosterId > 0) f.Add("Raised by", $"[url={c.FosterId}][color={Ui.Link}]{Ui.Safe(c.FosterName)}[/color][/url], of another kind");
        if (w.Town?.Rumours.Find(r => r.About == c) is { } tale) f.Add("Rumour", tale.Belief < 3 ? "a few people talk about it" : tale.Belief < 6 ? "the town believes in it, and it shows" : "everybody knows the tale, and it has become true");
        if (c.Tolls.Count > 0) f.Add("Was paid", string.Join(", ", c.Tolls.OrderByDescending(k => k.Value).Select(k => $"{k.Value:0} {k.Key}")));
        if (c.VictimsOfGuild > 0) f.Add("Feared", $"killed {Count(c.VictimsOfGuild, "adventurer")}");
        if (c.Person is { Job: not "" } citizen)
        {
            if (citizen.Home is { } home) f.Add("Lives in", Ui.Hint(string.Join(" ", home.Story.TakeLast(4).Select(s => $"{w.DateText(s.Tick)}: {s.Text}.")), Ui.Safe(w.NameOf(home))));
            if (citizen.Spouse is { } spouse) f.Add("Married to", Ui.LinkTo(spouse));
            if (w.Town!.Folk.Where(o => o.MotherId == c.Id || o.FatherId == c.Id).ToList() is { Count: > 0 } children) f.Add("Children here", string.Join(", ", children.Select(o => Ui.LinkTo(o))));
        }
        if (w.BeliefOf(c) is { } belief) f.Add("Believes in", Ui.Hint(Ui.Safe(belief.Idea), Ui.Safe(belief.Short)));
        if (c.Person is { Job: "" } p)
        {
            if (p.Party is { } party && party.Members.Count > 1) f.Add("Party", string.Join(", ", party.Members.Where(o => o != c).Select(o => Ui.LinkTo(o))));
            if (p.Wounded) f.Add("Wounded", Ui.Paint(Ui.Bad, "lies on the ground and waits for the others"));
            else if (p.RestUntil > w.TickCount) f.Add("Wounded", $"resting until {w.DateText(p.RestUntil).Replace("Day", "day").ToLowerInvariant()}");
            f.Add("Motive", Ui.Safe(p.Motive));
            f.Add("Record", $"{Count(p.Trips, "trip")}, {Count(p.QuestsDone, "quest")}");
            f.Add("Purse", $"{p.Gold:0} gold");
            if (p.Mastered.Count > 0) f.Add("Mastered", string.Join(", ", p.Mastered.Select(k => k.Name)));
        }
        if (c.Alive && w.Floors.Count > 1) f.Add("Place", w.HasTown && w.FloorOf(c.Y) == 0 ? Ui.Safe(w.Town!.Name) : $"{Ui.Page($"floor:{w.FloorOf(c.Y)}", w.Floors[w.FloorOf(c.Y)].Name)}, floor {w.FloorNumber(w.FloorOf(c.Y))}{(w.BiomeAt(c.Y * w.W + c.X) is { Id: not "cave" } land ? $", {Ui.Page($"biome:{land.Id}", land.Name, Ui.Link, land.Description)}" : "")}");
        if (c.Alive && w.ManaNeed(c) is >= 0.25 and var need) f.Add("Mana", c.ThinAir > 0 ? Ui.Paint(Ui.Warn, "too thin for it here") + $". It needs {need:0.00} and is looking for the way down" : $"dense enough, it needs {need:0.00}");
        double days = ((c.Alive ? w.TickCount : c.DeathTick) - c.BirthTick) / (double)w.Def.TicksPerDay, years = days / w.Def.DaysPerYear;
        f.Add("Age", years > 5 ? $"{years:0} years" : Count((int)days, "day"));
        f.Add("Nature", Nature(c));
        if (c.Contract is { Alive: true } spirit) f.Add("Contract", $"with {Ui.LinkTo(spirit)}, {spirit.Kind.ToLowerInvariant()}: {EncyclopediaWords.Effects(World.Terms(spirit).GroupBy(t => t.Stat).Select(g => new System.Collections.Generic.KeyValuePair<Stat, double>(g.Key, g.Sum(t => t.Value))))}{(spirit.Concept?.Price is { Text: not "" } price ? $". The price: {Ui.Safe(price.Text)}" : "")}");
        if (c.Concept is { } idea) f.Add("Part of", Ui.Page($"concept:{idea.Id}", idea.Name, Ui.Link, idea.Description) + $". There is only one spirit of {idea.Name.ToLowerInvariant()}, and {(c.Species.OnlyOne ? "this is all of it" : $"{Count(w.Creatures.Count(o => o.Alive && o.Concept == idea) - 1, "other part")} of it {(w.Creatures.Count(o => o.Alive && o.Concept == idea) == 2 ? "is" : "are")} here")}");
        if (c.Attunement != null) f.Add("Element", $"{Ui.Page($"mana:{c.Attunement.Id}", c.Attunement.Name.ToLowerInvariant())}, {c.AttunementStrength:P0}");
        if (c.CoreRank > 0) f.Add("Core", $"{c.CoreName.ToLowerInvariant()}, rank {c.CoreRank} of 6{(c.CoreStrain > 1.5 ? Ui.Paint(Ui.Warn, ", under strain") : "")}");
        if (c.Blood is { } blood) f.Add("Bloodline", (Main.Content.Bloodlines.Find(b => b.Name == blood.Name) is { } line ? Ui.Page($"blood:{line.Id}", blood.Name.Replace("the ", "").Capitalize2(), Ui.Link, blood.Description) : Ui.Hint(blood.Description, Ui.Safe(blood.Name.Replace("the ", "").Capitalize2()))) + (c.BloodStage == 0 ? ", asleep" : c.BloodStage >= blood.Stages.Count ? ", fully awake" : $", stage {c.BloodStage} of {blood.Stages.Count}"));
        if (c.Colony is { } n) f.Add("Colony", $"{Ui.Safe(n.Name)}, {n.Workers + n.Soldiers} ants{(n.Queen == null ? Ui.Paint(Ui.Bad, ", no queen") : "")}");
        if (c.FormerForms.Count > 0) f.Add("Once was", Ui.Safe(string.Join(", then ", c.FormerForms).ToLowerInvariant()));
        if (c.MotherId >= 0) f.Add(c.FatherId >= 0 ? "Parents" : c.Species.Caste != "" ? "Mother" : "Split from", c.FatherId >= 0 ? $"{Parent(c.MotherId, c.MotherName)}, {Parent(c.FatherId, c.FatherName)}" : Parent(c.MotherId, c.MotherName));
        if (c.Children > 0) f.Add("Children", c.Children + (w.Creatures.Where(o => o.Alive && (o.MotherId == c.Id || o.FatherId == c.Id)).OrderByDescending(o => o.TotalLevel).Take(4).ToList() is { Count: > 0 } young ? $", among them {string.Join(", ", young.Select(o => Ui.LinkTo(o)))}" : ""));
        string own = c.Person != null ? "their " : "its ", it = c.Person != null ? "them" : "it";
        string Parent(int id, string name) => w.FindCreature(id) != null ? Ui.Page(id.ToString(), name) : Ui.Safe(name);
        string Because(Memory m) => $"[url={m.Id}][color={Ui.Link}]{Ui.Safe(m.Name)}[/color][/url], who {Ui.Safe(m.Why.Replace("its ", own).Replace(" it", " " + it))}";
        var hated = c.Memories.Where(m => m.Feeling <= World.Hatred).OrderBy(m => m.Feeling).Take(3).ToList();
        var liked = c.Memories.Where(m => m.Feeling >= World.Trust).OrderByDescending(m => m.Feeling).Take(3).ToList();
        if (c.Memories.Find(m => m.FeudId > 0 && m.Feeling < 0) is { } old && w.Feuds.Find(x => x.Id == old.FeudId) is { Ended: "" } feud) f.Add("Feud", $"{Ui.Safe(feud.First)} against {Ui.Safe(feud.Second)}, {Count(feud.Lives, "life").Replace("lifes", "lives")} so far");
        if (w.MemberOf(c) is { } pupil) f.Add("School", InnPages.SchoolFact(w, c, pupil));
        if (w.FixedFightOf(c) is { } play) f.Add("Arrangement", InnPages.Arrangement(w, play, c));
        if (w.RivalryOf(c) is { } rivals) f.Add("Rival", $"{Ui.Page(rivals.Other(c.Id).ToString(), rivals.OtherName(c.Id))}, {World.Score(rivals, c.Id)}, since {w.DateText(rivals.Since).Split(',')[0].ToLowerInvariant()}");
        if (hated.Count > 0) f.Add("Hates", string.Join("\n", hated.Select(Because)));
        if (liked.Count > 0) f.Add("Trusts", string.Join("\n", liked.Select(Because)));
        if (c.Kills > 0)
        {
            var kills = c.KillsBySpecies.OrderByDescending(k => k.Value).ToList();
            f.Add("Kills", string.Join(", ", kills.Take(3).Select(k => Ui.Page($"species:{k.Key}", Texts.Many(k.Value, SpeciesName(k.Key).ToLowerInvariant()), Ui.Ink))) + (kills.Count > 3 ? $" and {kills.Skip(3).Sum(k => k.Value)} other{(kills.Skip(3).Sum(k => k.Value) == 1 ? "" : "s")}" : ""));
        }
        if (c.Trade is { } trade)
            f.Add("Trade", $"{Ui.Page($"trade:{trade.Def.Id}", World.RankOf(c), trade.Def.Color, trade.Def.Ranks[trade.Rank].Description)}, level {trade.Level}, {trade.Made} pieces{(trade.Masterpieces > 0 ? $", {Texts.Many(trade.Masterpieces, "masterpiece")}" : "")}{(trade.Saved > 0 ? $"\nHas saved {(trade.Saved == 1 ? "one life" : $"{trade.Saved} lives")} with it" : "")}{(trade.Teacher != "" ? $"\nLearned from {Main.Links.Make(trade.Teacher)}" : "")}");
        if (c.Pack.Count > 0) f.Add("Carries", string.Join(", ", c.Pack.Select(p => Ui.Page($"provision:{p.Def.Id}", p.Def.Name, Ui.Link, $"{p.Def.Description}{(p.Maker != "" ? $" Made by {p.Maker}." : "")}"))));
        if (c.Tonics.Count > 0) f.Add("Still feels", string.Join(", ", c.Tonics.Select(t => Ui.Page($"provision:{t.Def.Id}", t.Def.Name, Ui.Link, EncyclopediaWords.Effects(t.Def.Effects)))));
        if (c.Bag.Count > 0) f.Add("Bag", string.Join(", ", c.Bag.Select(b => Texts.Many((int)b.Value, (Main.Content.Materials.Find(x => x.Id == b.Key)?.Name ?? b.Key).ToLowerInvariant()))));
        if (c.HasPickaxe) f.Add("Tool", "pickaxe");
        f.End();

        if (c.Items.Count > 0)
        {
            Ui.Head(sb, "Equipment");
            foreach (var i in c.Items.OrderBy(i => i.Def.Slot))
            {
                string parts = string.Join(", ", new[] { i.Core, i.Grip }.OfType<ComponentDef>().Select(d => Ui.Page($"component:{d.Id}", d.Slot == "grip" ? $"{(i.Def.Slot == ItemSlot.Weapon ? "grip" : "lining")} of {d.Name}" : $"{d.Name.ToLowerInvariant()} heart", d.Slot == "grip" ? Ui.Dim : d.Color, $"{d.Description} {EncyclopediaWords.Effects(d.Effects)}")));
                string story = $"{i.Def.Description} {string.Join(" ", i.Enchantments.Select(e => $"{e.Name.Capitalize2()}: {e.Description}"))} {string.Join(" ", i.History.TakeLast(5).Select(h => $"{w.DateText(h.Tick)}: {h.Text}."))}";
                string state = i.Awake ? Ui.Paint(Ui.Soft, i.Hungry ? "awake, and hungry" : "awake") : i.Condition <= 0 ? Ui.Paint(Ui.Bad, "broken") : i.Condition < 0.25 ? Ui.Paint(Ui.Warn, "worn out") : i.Kills > 0 ? Ui.Paint(Ui.Dim, Count(i.Kills, "kill")) : "";
                sb.Append($"{Ui.Page($"item:{i.Def.Id}", i.FullName, Ui.RarityHex(i.Def.Rarity), story)}  {state}\n{(parts != "" ? $"   [font_size=13]{parts}[/font_size]\n" : "")}");
            }
        }
        return sb.ToString();
    }

    /// <summary>Names in a text become links, if they belong to somebody this creature knows or something it can do.</summary>
    private static string Linked(Creature c, string text)
    {
        text = Ui.Safe(text);
        string kind = Ui.Safe(c.Person?.Class is { } k && c.Person.Job == "" && c.Mask == null ? k.Name : c.Kind).ToLowerInvariant();
        string page = c.Person?.Class is { } own && c.Person.Job == "" ? $"class:{own.Id}" : $"species:{c.Species.Id}";
        int at = text.IndexOf(kind, StringComparison.Ordinal);
        if (at is >= 0 and <= 4) text = text[..at] + Ui.Page(page, kind) + text[(at + kind.Length)..];
        void Make(string name, string link) { int i = name.Length < 3 ? -1 : text.IndexOf(Ui.Safe(name), StringComparison.Ordinal); if (i >= 0 && !text[..i].EndsWith('=')) text = text[..i] + Ui.Page(link, name) + text[(i + Ui.Safe(name).Length)..]; }
        if (c.Contract is { } spirit) { Make(spirit.Name, spirit.Id.ToString()); return text; }
        if (c.FosterId > 0 && text.Contains(c.FosterName)) { Make(c.FosterName, c.FosterId.ToString()); return text; }
        foreach (var m in c.Memories.OrderByDescending(m => m.Name.Length)) if (text.EndsWith($"{Ui.Safe(m.Name)}.") || text.EndsWith($"{Ui.Safe(m.Name)} anywhere.")) { Make(m.Name, m.Id.ToString()); return text; }
        foreach (var s in c.Skills.OrderByDescending(s => s.Def.Name.Length)) if (text.EndsWith($"{Ui.Safe(s.Def.Name)}.")) { Make(s.Def.Name, $"skill:{s.Def.Id}"); return text; }
        return text;
    }

    private string Skills(Creature c)
    {
        var sb = new StringBuilder();
        if (c.Skills.Count == 0) return Ui.Paint(Ui.Dim, "Has not learned anything yet.");
        sb.Append(Ui.Paint(Ui.Dim, $"{c.SlotsUsed} of {c.Slots} slots used") + "\n");
        sb.Append("[table=2]");
        foreach (var s in c.Skills.OrderByDescending(s => s.Def.Rarity).ThenByDescending(s => s.Level))
        {
            string more = $"{s.Def.Rarity}, {SourceText(s.Source)}. {s.Progress(c):P0} of the way to the next level.{(Math.Abs(s.Power - 1) < 0.01 ? "" : $" The System has made it {Math.Abs(s.Power - 1):P0} {(s.Power < 1 ? "weaker, because everybody uses it" : "stronger, because it was almost forgotten")}.")}";
            sb.Append($"[cell expand=1 shrink=false padding=0,5,12,3]{Ui.Page($"skill:{s.Def.Id}", s.Def.Name, Ui.RarityHex(s.Def.Rarity), more)}\n[color={Ui.Dim}][font_size=13]{Ui.Safe(s.Def.Description)}{(s.Def.Rule != SkillRule.None ? $"\n[color={Ui.Ink}]{Ui.Safe(World.RuleText(s.Def.Rule))}[/color]" : "")}{(s.Def.Effects.Count > 0 ? $"\n[color={Ui.Soft}]{EncyclopediaWords.Upper(EncyclopediaWords.Effects(s.Def.Effects, s.Level * s.Power))}[/color]" : "")}{(s.Def.Active is { } spell ? $"\n[color={Ui.Soft}]{Ui.Safe(EncyclopediaWords.Spell(spell, Main.Content))}[/color]" : "")}[/font_size][/color][/cell][cell padding=0,5,0,3]{s.Level}[/cell]");
        }
        return sb.Append("[/table]").ToString();
    }

    private static string Body(Creature c)
    {
        var sb = new StringBuilder();
        string next = c.NextPart != null && c.Species.Parts.Find(p => p.Id == c.NextPart) is { } n ? $", needs {World.PartCost(c.Part(n.Id)?.Level ?? 0):0} to improve its {n.Name.ToLowerInvariant()}" : "";
        sb.Append(Ui.Paint(Ui.Dim, $"{c.Biomass:0.#} biomass{next}") + "\n");
        if (c.Parts.Count == 0) return sb.ToString();
        sb.Append("[table=2]");
        foreach (var p in c.Parts.OrderByDescending(p => p.Level))
            sb.Append($"[cell expand=1 shrink=false padding=0,4,12,2]{Ui.Page($"part:{p.Def.Id}", p.Def.Name, Ui.Ink)}{(p.Mutations.Count > 0 ? $"\n[color={Ui.Dim}][font_size=13]{string.Join(", ", p.Chosen.Select(m => m.Name))}[/font_size][/color]" : "")}[/cell][cell padding=0,4,0,2]{p.Level}[/cell]");
        return sb.Append("[/table]").ToString();
    }

    /// <summary>Parents, brothers and sisters, children: the living first, the dead in grey.</summary>
    private string Family(Creature c)
    {
        var w = Main.World;
        var sb = new StringBuilder();
        var all = w.Creatures.Concat(w.Town?.Folk ?? []).ToList();
        string Line(int id, string name)
        {
            if (w.FindCreature(id) is { Alive: true } o) return $"{Ui.LinkTo(o)}  {Ui.Paint(Ui.Soft, $"{(o.Person != null ? World.Describe(o) : o.Kind.ToLowerInvariant())}, level {o.Level}")}";
            if (w.Dead.TryGetValue(id, out var e)) return $"{Ui.Page(id.ToString(), e.FullName, Ui.Dim)}  {Ui.Paint(Ui.Dim, $"{e.Kind}, {w.DateText(e.Died).Replace("Day", "day")}")}";
            return Ui.Paint(Ui.Dim, Ui.Safe(name == "" ? "somebody whose name nobody knows" : name));
        }
        (int Mother, string MotherName, int Father, string FatherName) ParentsOf(int id)
        {
            if (w.FindCreature(id) is { } o) return (o.MotherId, o.MotherName, o.FatherId, o.FatherName);
            return w.Dead.TryGetValue(id, out var e) ? (e.MotherId, "", e.FatherId, "") : (-1, "", -1, "");
        }
        void Group(string head, List<string> lines, string note = "") { if (lines.Count == 0) return; Ui.Head(sb, head, note); foreach (string l in lines) sb.Append(l + "\n"); }

        var old = new List<string>();
        foreach (int id in new[] { c.MotherId, c.FatherId })
        {
            if (id < 0) continue;
            var p = ParentsOf(id);
            if (p.Mother >= 0 && (w.FindCreature(p.Mother) != null || w.Dead.ContainsKey(p.Mother))) old.Add(Line(p.Mother, p.MotherName));
            if (p.Father >= 0 && (w.FindCreature(p.Father) != null || w.Dead.ContainsKey(p.Father))) old.Add(Line(p.Father, p.FatherName));
        }
        Group("Grandparents", old);
        var parents = new List<string>();
        if (c.MotherId >= 0) parents.Add(Line(c.MotherId, c.MotherName));
        if (c.FatherId >= 0) parents.Add(Line(c.FatherId, c.FatherName));
        if (c.FosterId > 0) parents.Add(Line(c.FosterId, c.FosterName) + Ui.Paint(Ui.Dim, ", who took it in"));
        Group(c.FatherId >= 0 ? "Parents" : c.MotherId >= 0 ? c.Species.Caste != "" ? "Mother" : "Split from" : "", parents);
        if (c.Person?.Spouse is { } spouse) Group("Married to", [Line(spouse.Id, spouse.Name)]);

        List<string> Kin(Func<int, int, bool> fits, int most)
        {
            var living = all.Where(o => o != c && o.Alive && fits(o.MotherId, o.FatherId)).OrderByDescending(o => o.TotalLevel).ToList();
            var gone = w.Dead.Values.Where(e => e.Id != c.Id && fits(e.MotherId, e.FatherId)).OrderByDescending(e => e.Weight).ToList();
            var lines = living.Take(most).Select(o => Line(o.Id, "")).Concat(gone.Take(most / 2).Select(e => Line(e.Id, ""))).ToList();
            int more = living.Count - Math.Min(most, living.Count) + gone.Count - Math.Min(most / 2, gone.Count);
            if (more > 0) lines.Add(Ui.Paint(Ui.Dim, $"and {more} more"));
            return lines;
        }
        if (c.MotherId >= 0) Group("Brothers and sisters", Kin((m, f) => m == c.MotherId || f >= 0 && f == c.FatherId, 8));
        Group("Children", Kin((m, f) => m == c.Id || f == c.Id, 12), c.Children > 0 ? c.Children.ToString() : "");
        if (sb.Length == 0) return Ui.Paint(Ui.Dim, "Nothing is known about its family.");
        return sb.ToString();
    }

    private string Life(Creature c)
    {
        bool looks = LooksBack.Notices(c);
        var sb = new StringBuilder("[table=2]");
        foreach (var (tick, text) in Enumerable.Reverse(c.LifeLog))
            sb.Append($"[cell padding=0,3,14,3][color={Ui.Dim}]{ShortDate(tick)}[/color][/cell][cell expand=1 shrink=false padding=0,3,0,3]{Main.Links.Make(looks ? LooksBack.Tell(c, tick, text) : text)}[/cell]");
        return PictureLink.TrimStart('\n') + "\n\n" + sb.Append("[/table]");
    }

    private string ShortDate(long tick)
    {
        long day = tick / Main.World.Def.TicksPerDay;
        return $"{day / Main.World.Def.DaysPerYear + 1}.{day % Main.World.Def.DaysPerYear + 1:00}";
    }

    /// <summary>What it could become. What is still missing comes first, because that is what one wants to know.</summary>
    private string Future(Creature c)
    {
        var sb = new StringBuilder();
        void Path(string link, string name, string color, List<(string Text, bool Met)> needs)
        {
            var open = needs.Where(n => !n.Met).ToList();
            string state = open.Count == 0 ? Ui.Paint(Ui.Good, "ready") : Ui.Paint(Ui.Dim, $"{needs.Count - open.Count} of {needs.Count}");
            sb.Append($"[cell expand=1 shrink=false padding=0,5,12,3]{Ui.Page(link, name, color)}{(open.Count > 0 ? $"\n[color={Ui.Dim}][font_size=13]{Ui.Safe(string.Join(", ", open.Select(n => n.Text)).Capitalize2())}[/font_size][/color]" : "")}[/cell][cell padding=0,5,0,3]{state}[/cell]");
        }
        static (string, bool) Need(string what, double have, double need) => ($"{what} {Math.Min(Math.Floor(have), need):0}/{need:0}", have >= need);
        string Skill(string id) => Main.Content.Skills.Find(s => s.Id == id)?.Name ?? id;
        static string DeedName(Deed d) => d.ToString().Capitalize().ToLowerInvariant();

        if (c.Person?.Class is { Options.Count: > 0 } now)
        {
            sb.Append(Ui.Paint(Ui.Dim, $"The next class comes at level {now.LevelCap}.") + "\n[table=2]");
            foreach (var k in now.Options.OrderBy(k => k.Rarity))
            {
                var needs = new List<(string, bool)> { Need("level", c.Level, now.LevelCap) };
                foreach (var (deed, amount) in k.Deeds) needs.Add(Need(DeedName(deed), c.Deeds[(int)deed], amount));
                foreach (var (skill, level) in k.NeedsSkills) needs.Add(($"{Skill(skill)} {level}", c.Knows(skill, level)));
                if (k.Attuned != "") needs.Add((k.Attuned == "any" ? "any element" : $"the element {k.Attuned}", c.Attunement != null && (k.Attuned == "any" || k.Attuned == c.Attunement.Id)));
                if (k.Wields != "") needs.Add(($"a {k.Wields} in hand", c.Equipped(ItemSlot.Weapon)?.Def.Kind == k.Wields));
                if (k.MinRank > 0) needs.Add(($"rank {World.RankName(k.MinRank)}", c.Person.Rank >= k.MinRank));
                Path($"class:{k.Id}", k.Name, Ui.RarityHex(k.Rarity), needs);
            }
            return sb.Append("[/table]").Append(Pledges(c)).ToString();
        }
        sb.Append("[table=2]");
        foreach (var e in c.Species.Evolutions)
        {
            if (e.Target == null || e.Origin.Count > 0 && !World.OriginFits(c, e)) continue;
            var needs = new List<(string, bool)> { Need("level", c.Level, World.NeededLevel(c, e)) };
            if (e.MinStrength > 0) needs.Add(Need("strength", c.Strength, e.MinStrength));
            if (e.MinMagic > 0) needs.Add(Need("magic", c.Magic, e.MinMagic));
            if (e.MinMind > 0) needs.Add(Need("mind", c.Mind, e.MinMind));
            if (e.MinCore > 0) needs.Add(Need("core rank", c.CoreRank, e.MinCore));
            foreach (var (part, level) in e.Parts) needs.Add(Need(Main.Content.Parts.Find(p => p.Id == part)?.Name.ToLowerInvariant() ?? part, c.Part(part)?.Level ?? 0, level));
            if (e.Mutation != "") needs.Add((Main.Content.Parts.SelectMany(p => p.Mutations).FirstOrDefault(m => m.Id == e.Mutation)?.Name ?? e.Mutation, c.Parts.Exists(p => p.Mutations.Contains(e.Mutation))));
            foreach (var (deed, amount) in e.Deeds) needs.Add(Need(DeedName(deed), c.Deeds[(int)deed], amount));
            foreach (var (kind, amount) in e.Tolls) needs.Add(Need(kind + " as toll", c.Tolls.GetValueOrDefault(kind), amount));
            if (e.Biome != "" && e.Biome != null && Main.Content.Biomes.Find(b => b.Id == e.Biome) is { } land) needs.Add(($"{Math.Min(c.DaysIn(land), e.BiomeDays):0} of {e.BiomeDays:0} days in the {land.Name}", c.DaysIn(land) >= e.BiomeDays));
            if (e.Attuned != "") needs.Add((e.Attuned == "any" ? "any element" : $"the element {e.Attuned}", c.Attunement != null && c.AttunementStrength >= 0.5 && (e.Attuned == "any" || e.Attuned == c.Attunement.Id)));
            foreach (var (skill, level) in e.Skills) needs.Add(Need(Skill(skill), c.Find(skill)?.Level ?? 0, level));
            Path($"species:{e.Target.Id}", e.Target.Name, Ui.Ink, needs);
        }
        return (sb.Length < 10 ? "" : sb.Append("[/table]").ToString()) + (sb.Length < 10 ? Pledges(c).TrimStart('\n') : Pledges(c));
    }

    // ---- The dungeon core ----

    /// <summary>What a rule of a place means for those inside, in plain words.</summary>
    public static string RuleText(PlaceRule r) => r switch
    {
        PlaceRule.Spring => "Wounds close quickly here, and poison leaves the body.",
        PlaceRule.Truce => "Nobody hunts anybody here.",
        PlaceRule.Library => "Whoever is clever enough can learn a skill from the books.",
        PlaceRule.Arena => "Every ten days or so the brave of this floor fight here for the title. Mostly without killing.",
        PlaceRule.Mirror => "Everyone meets themselves here once. Whoever wins comes out stronger, whoever loses is hurt. Now and then somebody else comes out.",
        PlaceRule.Well => "Adventurers throw coins in. The more there are, the sooner a wish comes true.",
        PlaceRule.Altar => "Counts every death inside. When it has enough, it gives a gift to the one who killed last, or something answers.",
        PlaceRule.Graves => "Bodies that lie here get up again.",
        PlaceRule.Cocoon => "Bodies grow here, and an evolution takes half the time.",
        PlaceRule.Forge => "Everything that is carried in is mended, and now and then improved.",
        PlaceRule.Names => "The names of the great dead appear on the wall by themselves.",
        PlaceRule.Ring => "Time runs differently inside. Whoever dances comes out older, or younger.",
        PlaceRule.Hoard => "There is treasure here, and somebody who guards it. The dungeon fills it again.",
        PlaceRule.Throne => "The keeper of this floor is stronger here.",
        PlaceRule.Door => "Opens to another door like it, on whatever floor that is.",
        _ => "",
    };

    /// <summary>The page of somebody who is dead.</summary>
    private string Gone(Epitaph e)
    {
        _tabs.Visible = _follow.Visible = _meters.Visible = false;
        var w = Main.World;
        var sb = new StringBuilder();
        _name.Text = e.FullName;
        _kind.Text = $"{e.Kind.Capitalize2()}\nLevel {e.Level}";
        _doing.Text = $"{(e.Born <= 0 ? "before the first year" : w.DateText(e.Born).Replace("Day", "day"))} to {w.DateText(e.Died).Replace("Day", "day")}".Capitalize2();
        _doing.AddThemeColorOverride("font_color", Ui.C(Ui.Soft));
        string it = e.ClassId != "" ? "They" : "It";
        sb.Append(Ui.Paint(Ui.Soft, Main.Links.Make($"{it} {(e.ClassId != "" && e.End.StartsWith("was ") ? "were " + e.End[4..] : e.End)}{(e.End.Contains(" at level ") ? "" : "")}, {(e.Where.StartsWith("floor") ? $"on {e.Where}" : $"in {e.Where}")}.")) + "\n\n");
        var f = new Ui.Facts(sb);
        if (w.SagaOf(e.Id) is { } saga) f.Add("Story", Ui.Page($"saga:{saga.Id}", saga.Title));
        f.Add("Was", Ui.Page(e.ClassId != "" ? $"class:{e.ClassId}" : $"species:{e.SpeciesId}", e.Kind));
        if (e.Parents != "") f.Add("Parents", Main.Links.Make(e.Parents));
        if (e.Kills > 0) f.Add("Kills", e.Kills.ToString("#,0"));
        if (e.Children > 0)
        {
            var young = w.Creatures.Where(o => o.Alive && (o.MotherId == e.Id || o.FatherId == e.Id)).OrderByDescending(o => o.TotalLevel).Take(4).ToList();
            f.Add("Children", e.Children + (young.Count > 0 ? $", still here: {string.Join(", ", young.Select(o => Ui.LinkTo(o)))}" : ""));
        }
        foreach (string t in e.Things) f.Add("Left", Ui.Safe(t));
        f.End();
        Ui.Head(sb, "A life");
        sb.Append("[table=2]");
        foreach (var (tick, text) in e.Life) sb.Append($"[cell padding=0,3,14,3][color={Ui.Dim}]{ShortDate(Math.Max(0, tick))}[/color][/cell][cell expand=1 shrink=false padding=0,3,0,3]{Main.Links.Make(text)}[/cell]");
        return sb.Append("[/table]").Append(PictureLink).ToString();
    }

    private string Site(Place p)
    {
        _tabs.Visible = _follow.Visible = _meters.Visible = false;
        var w = Main.World;
        var sb = new StringBuilder();
        _name.Text = p.Name.Capitalize2();
        _kind.Text = p.Def.Name;
        _doing.Text = $"{w.Floors[w.FloorOf(p.Y)].Name}, floor {w.FloorNumber(w.FloorOf(p.Y))}";
        _doing.AddThemeColorOverride("font_color", Ui.C(Ui.Soft));
        sb.Append(Ui.Paint(Ui.Soft, Ui.Safe($"{p.Def.Description} {RuleText(p.Def.Rule)}".Trim())) + "\n\n");
        var f = new Ui.Facts(sb);
        if (p.Def.Effects.Count > 0) f.Add(p.Def.Rule == PlaceRule.Throne ? "For the keeper" : "Inside", EncyclopediaWords.Upper(EncyclopediaWords.Effects(p.Def.Effects)));
        var tiles = p.Tiles.ToHashSet();
        var here = w.Creatures.Where(c => c.Alive && tiles.Contains(c.Y * w.W + c.X)).OrderByDescending(c => c.TotalLevel).ToList();
        f.Add("In there now", here.Count == 0 ? "nobody" : string.Join(", ", here.Take(8).Select(c => Ui.LinkTo(c))) + (here.Count > 8 ? $" and {here.Count - 8} more" : ""));
        f.Add("Visits", $"{p.Visits:#,0}");
        f.Add("Found by", p.FoundBy == "" ? w.Town != null ? "nobody from the town yet" : "" : $"{Ui.Safe(p.FoundBy)}, {w.DateText(p.FoundTick).Replace("Day", "day")}");
        if (p.BuiltBy != "") f.Add("Built by", $"{Ui.Safe(p.BuiltBy)}, {w.DateText(p.Since).Replace("Day", "day")}");
        if (p.Def.Rule == PlaceRule.Well && p.Charge > 0) f.Add("On the ground", $"{p.Charge:0} coins");
        if (p.Def.Rule == PlaceRule.Altar) f.Add("Is full", $"{Math.Min(1, p.Charge / 90):P0}");
        if (p.Def.Rule == PlaceRule.Names && p.Charge > 0) f.Add("Names", $"{p.Charge:0}");
        int closed = w.Chests.Count(k => !k.Opened && tiles.Contains(k.Y * w.W + k.X));
        if (closed > 0) f.Add("Chests", $"{closed} still closed");
        f.End();
        if (p.Story.Count > 0)
        {
            Ui.Head(sb, "What has happened here");
            sb.Append("[table=2]");
            foreach (var (tick, text) in Enumerable.Reverse(p.Story)) sb.Append($"[cell padding=0,3,14,3][color={Ui.Dim}]{ShortDate(tick)}[/color][/cell][cell expand=1 shrink=false padding=0,3,0,3]{Main.Links.Make(text)}[/cell]");
            sb.Append("[/table]");
        }
        return sb.ToString();
    }

    private string Core()
    {
        _tabs.Visible = _follow.Visible = _meters.Visible = false;
        var w = Main.World;
        var sb = new StringBuilder();
        var f = new Ui.Facts(sb);
        if (w.Core is not { } core)
        {
            _name.Text = "Ruin of the core";
            _kind.Text = w.Def.Name;
            _doing.Text = "The dungeon is dying";
            f.Add("Destroyed by", Ui.Safe(w.CoreLostBy));
            f.Add("Mana left", $"{w.ManaLeft:P0}");
            f.End();
            return sb.ToString();
        }
        _name.Text = core.Name != "" ? $"Dungeon core, once {core.Name}" : "Dungeon core";
        _kind.Text = $"Level {core.Level}, floor {w.FloorNumber(w.FloorOf(core.Y))}";
        _doing.Text = core.Plan;
        _doing.AddThemeColorOverride("font_color", Ui.C(Ui.Soft));
        sb.Append(Ui.Paint(Ui.Soft, "It digs, because somebody could come. ") + Ui.Page("lore:core", "What it wants") + "\n\n");
        f.Add("Mana", $"{core.Mana:#,0}, {core.EarnedYesterday:+#,0;-#,0} a day");
        if (w.Aim is { } aim) f.Add("Wish", $"{Main.Links.Make(aim.Text)}{(aim.Progress > 0.01 ? Ui.Paint(Ui.Dim, $", {aim.Progress:P0}") : "")}");
        if (w.AimsReached + w.AimsFailed > 0) f.Add("Wishes so far", $"{w.AimsReached} came true, {w.AimsFailed} did not");
        f.Add("Health", $"{core.Hp:0} / {core.MaxHp:0}");
        f.Add("Nature", World.TemperText(core.Temper));
        f.Add("Guardian", core.Guardian is { Alive: true } g ? $"{Ui.LinkTo(g)}, {g.Species.Name.ToLowerInvariant()}, level {g.Level}" : Ui.Paint(Ui.Bad, "none"));
        f.Add("Chests", $"{w.Chests.Count(k => !k.Opened)} waiting, {w.ChestsOpened} opened");
        f.Add("Traps", $"{w.Traps.Count}, killed {w.Traps.Values.Sum(t => t.Killed)}");
        if (w.Rival is { } rival) f.Add("Rival", $"{Ui.LinkTo(rival.Body, true)} holds {Count(rival.Floors.Count, "floor")}");
        if (w.DuelsFought > 0) f.Add("Duels", $"{w.DuelsFought} fought, {w.PostsTaken} posts taken");
        f.End();
        var keepers = core.Keepers.Where(k => k.Value.Alive).OrderBy(k => k.Key).ToList();
        if (keepers.Count > 0)
        {
            Ui.Head(sb, "Keepers");
            foreach (var (z, k) in keepers) f.Add($"Floor {w.FloorNumber(z)}", $"{Ui.LinkTo(k)}, {k.Kind.ToLowerInvariant()}, level {k.Level}");
            f.End();
        }
        var colonies = w.Colonies.Where(c => !c.Ended).ToList();
        if (colonies.Count > 0)
        {
            Ui.Head(sb, "Ant colonies");
            foreach (var c in colonies) f.Add($"Floor {w.FloorNumber(w.FloorOf(c.NestY))}", $"{Ui.Safe(c.Name)}, {c.Members} members");
            f.End();
        }
        if (core.Acts.Count > 0)
        {
            Ui.Head(sb, "What it has done");
            foreach (var (act, n) in core.Acts.OrderByDescending(a => a.Value)) f.Add(act.Capitalize2(), n.ToString());
            f.End();
        }
        return sb.ToString();
    }

    // ---- Words ----

    private string SpeciesName(string id) => Main.Content.Species.Find(s => s.Id == id)?.Name ?? id;
    private static string Count(int n, string what) => Texts.Many(n, what);

    private static string Nature(Creature c)
    {
        static string Pick(double v, string low, string mid, string high) => v < 0.33 ? low : v < 0.67 ? mid : high;
        var p = c.Personality;
        return $"{Pick(p.Bravery, "timid", "careful", "brave")}, {Pick(p.Curiosity, "settled", "watchful", "curious")}, {Pick(p.Sociability, "solitary", "calm", "social")}";
    }

    private static string SourceText(SkillSource s) => s switch
    {
        SkillSource.Species => "natural for its kind", SkillSource.Learned => "learned", SkillSource.Inherited => "inherited over generations",
        SkillSource.Gift => "a gift from birth", SkillSource.Evolution => "gained by evolution", SkillSource.Blood => "power of its bloodline",
        SkillSource.Absorbed => "absorbed from a corpse", SkillSource.Merged => "merged from other skills", SkillSource.Attuned => "drawn from its element", SkillSource.Taught => "taught", SkillSource.Lent => "lent by a spirit", SkillSource.Granted => "granted by the dungeon core", _ => "remembered from its former life",
    };

    /// <summary>What a citizen is doing. Null for everyone else.</summary>
    private string? InTown(Creature c) => c.Person is { Job: not "" } && c.Goal != Goal.Fight && Main.World.Town?.Plan != null && Main.World.FloorOf(c.Y) == 0 ? Main.World.DoingInTown(c) : null;

    private string Doing(Creature c) => (c.SealedUntil > 0 ? "Behind a seal" : c.Captor != null ? "A prisoner" : c.Shop != null && c.Goal == Goal.Rest ? "Waiting for customers" : c.StunnedUntil > Main.World.TickCount ? "Caught in a snare" : c.EvolvingTo != null ? "Evolving, deep asleep" : c.Hidden ? "Hiding in a burrow" : c.Goal switch
    {
        Goal.Rest => "Resting", Goal.Wander => c.Feeding ? "Searching for food" : "Wandering", Goal.Graze => "Eating moss",
        Goal.Scavenge => "Feeding on a corpse", Goal.Hunt => $"Hunting {c.Target?.Name ?? "prey"}",
        Goal.Flee => $"Fleeing from {c.Target?.Name ?? "danger"}", Goal.Hide => "Running for a burrow",
        Goal.Fight => $"{(Main.World.Pretending(c) ? "Pretending to fight" : "Fighting")} {c.Target?.Name ?? "an attacker"}", Goal.SeekMate => "Looking for a mate", Goal.Travel => "On a journey", Goal.Dig => "Digging",
        Goal.Haul => c.Carry > 0.5 ? "Carrying food home" : "Returning to the nest", Goal.TakeCore => "Going for a monster core", Goal.Loot => "Going for loot", Goal.Harvest => "Taking what a body has to give",
        Goal.Work => "Working", Goal.StrikeCore => "Attacking the dungeon core", _ => "Idle",
    }) + (c.Pregnant ? ", expecting young" : "");
}

public static class Texts
{
    /// <summary>First letter large, the rest untouched. Godot's own Capitalize changes the whole text.</summary>
    public static string Many(int n, string one) => $"{n:#,0} {(n == 1 ? one : Plural(one))}";

    public static string Plural(string one) => IsekaiSim.TextTools.Plural(one);

    public static string Capitalize2(this string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..];
}
