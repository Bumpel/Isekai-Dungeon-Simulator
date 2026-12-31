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
    public const float Width = 348;
    private const float FromTop = Hud.Edge + Hud.Row + 8;
    public Main Main = null!;

    private Label _name = null!, _kind = null!, _doing = null!, _level = null!;
    private Button _follow = null!;
    private Meter _health = null!, _food = null!, _mana = null!, _xp = null!;
    private GridContainer _meters = null!;
    private HBoxContainer _tabs = null!;
    private RichTextLabel _text = null!;
    private ScrollContainer _scroll = null!;
    private string _tab = "About";
    private object? _shown;
    private static readonly string[] Tabs = ["About", "Skills", "Body", "Future", "Life"];

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Stop;
        AddThemeStyleboxOverride("panel", Ui.Box(Ui.Surface, 16, 14, 4));
        SetAnchorsPreset(LayoutPreset.TopRight);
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

    private void Clicked(string link) { if (int.TryParse(link, out int id)) Main.SelectById(id); }

    public override void _Process(double delta)
    {
        if (!Visible) return;
        // As tall as the text, but never taller than the window.
        float rest = GetViewportRect().Size.Y - FromTop - Hud.Edge - (Size.Y - _scroll.Size.Y);
        float tall = Math.Clamp(_text.GetContentHeight() + 4, 20, Math.Max(80, rest));
        if (Math.Abs(_scroll.CustomMinimumSize.Y - tall) > 1) { _scroll.CustomMinimumSize = new Vector2(0, tall); ResetSize(); }
        _follow.SetPressedNoSignal(Main.Following);
    }

    public void Refresh()
    {
        object? now = Main.CoreSelected ? Main.World : Main.Selected;
        if (!ReferenceEquals(now, _shown)) { _shown = now; _scroll.ScrollVertical = 0; }
        Visible = now != null;
        if (now == null) return;
        string text;
        if (Main.CoreSelected) text = Core();
        else
        {
            var c = Main.Selected!;
            var tabs = new Dictionary<string, Func<Creature, string>> { ["About"] = About, ["Skills"] = Skills, ["Life"] = Life };
            if (c.Parts.Count > 0 || c.Biomass >= 0.5) tabs["Body"] = Body;
            if (c.Alive && (c.Person?.Class is { Options.Count: > 0 } || c.EvolvingTo == null && c.Species.Evolutions.Count > 0)) tabs["Future"] = Future;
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
        _name.Text = c.FullName;
        string sex = c.Species.Reproduction.Mode != "birth" || c.Species.Caste != "" ? "" : c.Female ? "female " : "male ";
        string kind = (c.Adult ? "" : "young ") + sex + (c.Person != null ? World.Describe(c).Replace($"tier {c.Person.Class?.Tier} ", "") : c.Kind.ToLowerInvariant());
        _kind.Text = $"{kind.Capitalize2()}\nLevel {c.Level} of {c.LevelCap}, tier {c.Rung}";
        bool looks = LooksBack.Notices(c);
        _doing.Text = !c.Alive ? "Dead" : looks && !Main.Paused && Main.World.TickCount / 600 % 3 == 0 || looks && Main.Paused ? $"Looks at you. \"{LooksBack.Greeting(c, Main.World.TickCount)}\"" : (InTown(c) ?? Doing(c));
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
        sb.Append("[table=3]");
        foreach (var (name, value) in new[] { ("Strength", c.Strength), ("Endurance", c.Endurance), ("Agility", c.Agility), ("Magic", c.Magic), ("Mind", c.Mind), ("Spirit", c.Spirit) })
            sb.Append($"[cell expand=1 shrink=false padding=0,2,8,4][color={Ui.Dim}]{name}[/color] {value:0}[/cell]");
        sb.Append("[/table]\n");

        var f = new Ui.Facts(sb);
        // First whatever is unusual about this one.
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
        if (c.VictimsOfGuild > 0) f.Add("Feared", $"killed {c.VictimsOfGuild} adventurers");
        if (c.Person is { Job: not "" } citizen)
        {
            if (citizen.Home is { } home) f.Add("Lives in", Ui.Hint(string.Join(" ", home.Story.TakeLast(4).Select(s => $"{w.DateText(s.Tick)}: {s.Text}.")), Ui.Safe(w.NameOf(home))));
            if (citizen.Spouse is { } spouse) f.Add("Married to", Ui.LinkTo(spouse));
            if (w.Town!.Folk.Where(o => o.MotherId == c.Id || o.FatherId == c.Id).ToList() is { Count: > 0 } children) f.Add("Children here", string.Join(", ", children.Select(o => Ui.LinkTo(o))));
        }
        if (c.Person is { Job: "" } p)
        {
            if (p.Party is { } party && party.Members.Count > 1) f.Add("Party", string.Join(", ", party.Members.Where(o => o != c).Select(o => Ui.LinkTo(o))));
            f.Add("Motive", Ui.Safe(p.Motive));
            f.Add("Record", $"{Count(p.Trips, "trip")}, {Count(p.QuestsDone, "quest")}");
            f.Add("Purse", $"{p.Gold:0} gold");
            if (p.Mastered.Count > 0) f.Add("Mastered", string.Join(", ", p.Mastered.Select(k => k.Name)));
        }
        if (c.Alive && w.Floors.Count > 1) f.Add("Place", w.HasTown && w.FloorOf(c.Y) == 0 ? Ui.Safe(w.Town!.Name) : $"{w.Floors[w.FloorOf(c.Y)].Name}, floor {w.FloorNumber(w.FloorOf(c.Y))}{(w.BiomeAt(c.Y * w.W + c.X) is { Id: not "cave" } land ? $", {Ui.Hint(land.Description, Ui.Safe(land.Name))}" : "")}");
        if (c.Alive && w.ManaNeed(c) is >= 0.25 and var need) f.Add("Mana", c.ThinAir > 0 ? Ui.Paint(Ui.Warn, "too thin for it here") + $". It needs {need:0.00} and is looking for the way down" : $"dense enough, it needs {need:0.00}");
        double days = ((c.Alive ? w.TickCount : c.DeathTick) - c.BirthTick) / (double)w.Def.TicksPerDay, years = days / w.Def.DaysPerYear;
        f.Add("Age", years > 5 ? $"{years:0} years" : Count((int)days, "day"));
        f.Add("Nature", Nature(c));
        if (c.Contract is { Alive: true } spirit) f.Add("Contract", $"with {Ui.LinkTo(spirit)}, {spirit.Kind.ToLowerInvariant()}: {EncyclopediaWords.Effects(World.Terms(spirit).GroupBy(t => t.Stat).Select(g => new System.Collections.Generic.KeyValuePair<Stat, double>(g.Key, g.Sum(t => t.Value))))}{(spirit.Concept?.Price is { Text: not "" } price ? $". The price: {Ui.Safe(price.Text)}" : "")}");
        if (c.Concept is { } idea) f.Add("Part of", Ui.Hint(idea.Description, idea.Name) + $". There is only one spirit of {idea.Name.ToLowerInvariant()}, and {(c.Species.OnlyOne ? "this is all of it" : $"{Count(w.Creatures.Count(o => o.Alive && o.Concept == idea) - 1, "other part")} of it {(w.Creatures.Count(o => o.Alive && o.Concept == idea) == 2 ? "is" : "are")} here")}");
        if (c.Attunement != null) f.Add("Element", $"{c.Attunement.Name.ToLowerInvariant()}, {c.AttunementStrength:P0}");
        if (c.CoreRank > 0) f.Add("Core", $"{c.CoreName.ToLowerInvariant()}, rank {c.CoreRank} of 6{(c.CoreStrain > 1.5 ? Ui.Paint(Ui.Warn, ", under strain") : "")}");
        if (c.Blood is { } blood) f.Add("Bloodline", Ui.Hint(blood.Description, Ui.Safe(blood.Name.Replace("the ", "").Capitalize2())) + (c.BloodStage == 0 ? ", asleep" : c.BloodStage >= blood.Stages.Count ? ", fully awake" : $", stage {c.BloodStage} of {blood.Stages.Count}"));
        if (c.Colony is { } n) f.Add("Colony", $"{Ui.Safe(n.Name)}, {n.Workers + n.Soldiers} ants{(n.Queen == null ? Ui.Paint(Ui.Bad, ", no queen") : "")}");
        if (c.FormerForms.Count > 0) f.Add("Once was", Ui.Safe(string.Join(", then ", c.FormerForms).ToLowerInvariant()));
        if (c.MotherId >= 0) f.Add(c.FatherId >= 0 ? "Parents" : c.Species.Caste != "" ? "Mother" : "Split from", Ui.Safe(c.FatherId >= 0 ? $"{c.MotherName}, {c.FatherName}" : c.MotherName));
        if (c.Children > 0) f.Add("Children", c.Children.ToString());
        string own = c.Person != null ? "their " : "its ", it = c.Person != null ? "them" : "it";
        string Because(Memory m) => $"[url={m.Id}][color={Ui.Link}]{Ui.Safe(m.Name)}[/color][/url], who {Ui.Safe(m.Why.Replace("its ", own).Replace(" it", " " + it))}";
        var hated = c.Memories.Where(m => m.Feeling <= World.Hatred).OrderBy(m => m.Feeling).Take(3).ToList();
        var liked = c.Memories.Where(m => m.Feeling >= World.Trust).OrderByDescending(m => m.Feeling).Take(3).ToList();
        if (c.Memories.Find(m => m.FeudId > 0 && m.Feeling < 0) is { } old && w.Feuds.Find(x => x.Id == old.FeudId) is { Ended: "" } feud) f.Add("Feud", $"{Ui.Safe(feud.First)} against {Ui.Safe(feud.Second)}, {Count(feud.Lives, "life").Replace("lifes", "lives")} so far");
        if (hated.Count > 0) f.Add("Hates", string.Join("\n", hated.Select(Because)));
        if (liked.Count > 0) f.Add("Trusts", string.Join("\n", liked.Select(Because)));
        if (c.Kills > 0)
        {
            var kills = c.KillsBySpecies.OrderByDescending(k => k.Value).ToList();
            f.Add("Kills", string.Join(", ", kills.Take(3).Select(k => Texts.Many(k.Value, SpeciesName(k.Key).ToLowerInvariant()))) + (kills.Count > 3 ? $" and {kills.Skip(3).Sum(k => k.Value)} other{(kills.Skip(3).Sum(k => k.Value) == 1 ? "" : "s")}" : ""));
        }
        if (c.Bag.Count > 0) f.Add("Bag", string.Join(", ", c.Bag.Select(b => Texts.Many((int)b.Value, (Main.Content.Materials.Find(x => x.Id == b.Key)?.Name ?? b.Key).ToLowerInvariant()))));
        if (c.HasPickaxe) f.Add("Tool", "pickaxe");
        f.End();

        if (c.Items.Count > 0)
        {
            Ui.Head(sb, "Equipment");
            foreach (var i in c.Items.OrderBy(i => i.Def.Slot))
            {
                string story = $"{i.Def.Description} {string.Join(" ", i.Enchantments.Select(e => $"{e.Name.Capitalize2()}: {e.Description}"))} {string.Join(" ", i.History.TakeLast(5).Select(h => $"{w.DateText(h.Tick)}: {h.Text}."))}";
                string state = i.Awake ? Ui.Paint(Ui.Soft, i.Hungry ? "awake, and hungry" : "awake") : i.Condition <= 0 ? Ui.Paint(Ui.Bad, "broken") : i.Condition < 0.25 ? Ui.Paint(Ui.Warn, "worn out") : i.Kills > 0 ? Ui.Paint(Ui.Dim, Count(i.Kills, "kill")) : "";
                sb.Append($"{Ui.Hint(story, Ui.Paint(Ui.RarityHex(i.Def.Rarity), Ui.Safe(i.FullName)))}  {state}\n");
            }
        }
        return sb.ToString();
    }

    private static string Skills(Creature c)
    {
        var sb = new StringBuilder();
        if (c.Skills.Count == 0) return Ui.Paint(Ui.Dim, "Has not learned anything yet.");
        sb.Append(Ui.Paint(Ui.Dim, $"{c.SlotsUsed} of {c.Slots} slots used") + "\n");
        sb.Append("[table=2]");
        foreach (var s in c.Skills.OrderByDescending(s => s.Def.Rarity).ThenByDescending(s => s.Level))
        {
            string more = $"{s.Def.Rarity}, {SourceText(s.Source)}. {s.Progress(c):P0} of the way to the next level.{(Math.Abs(s.Power - 1) < 0.01 ? "" : $" The System has made it {Math.Abs(s.Power - 1):P0} {(s.Power < 1 ? "weaker, because everybody uses it" : "stronger, because it was almost forgotten")}.")}";
            sb.Append($"[cell expand=1 shrink=false padding=0,5,12,3]{Ui.Hint(more, $"{Ui.Paint(Ui.RarityHex(s.Def.Rarity), Ui.Safe(s.Def.Name))}\n[color={Ui.Dim}][font_size=13]{Ui.Safe(s.Def.Description)}[/font_size][/color]")}[/cell][cell padding=0,5,0,3]{s.Level}[/cell]");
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
            sb.Append($"[cell expand=1 shrink=false padding=0,4,12,2]{Ui.Safe(p.Def.Name)}{(p.Mutations.Count > 0 ? $"\n[color={Ui.Dim}][font_size=13]{string.Join(", ", p.Chosen.Select(m => m.Name))}[/font_size][/color]" : "")}[/cell][cell padding=0,4,0,2]{p.Level}[/cell]");
        return sb.Append("[/table]").ToString();
    }

    private string Life(Creature c)
    {
        bool looks = LooksBack.Notices(c);
        var sb = new StringBuilder("[table=2]");
        foreach (var (tick, text) in Enumerable.Reverse(c.LifeLog))
            sb.Append($"[cell padding=0,3,14,3][color={Ui.Dim}]{ShortDate(tick)}[/color][/cell][cell expand=1 shrink=false padding=0,3,0,3]{Ui.Safe(looks ? LooksBack.Tell(c, tick, text) : text)}[/cell]");
        return sb.Append("[/table]").ToString();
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
        void Path(string name, string color, List<(string Text, bool Met)> needs)
        {
            var open = needs.Where(n => !n.Met).ToList();
            string state = open.Count == 0 ? Ui.Paint(Ui.Good, "ready") : Ui.Paint(Ui.Dim, $"{needs.Count - open.Count} of {needs.Count}");
            sb.Append($"[cell expand=1 shrink=false padding=0,5,12,3]{Ui.Paint(color, Ui.Safe(name))}{(open.Count > 0 ? $"\n[color={Ui.Dim}][font_size=13]{Ui.Safe(string.Join(", ", open.Select(n => n.Text)).Capitalize2())}[/font_size][/color]" : "")}[/cell][cell padding=0,5,0,3]{state}[/cell]");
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
                Path(k.Name, Ui.RarityHex(k.Rarity), needs);
            }
            return sb.Append("[/table]").ToString();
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
            Path(e.Target.Name, Ui.Ink, needs);
        }
        return sb.Append("[/table]").ToString();
    }

    // ---- The dungeon core ----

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
        f.Add("Mana", $"{core.Mana:#,0}, {core.EarnedYesterday:+#,0;-#,0} a day");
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
            foreach (var c in colonies) f.Add($"Floor {w.FloorNumber(w.FloorOf(c.NestY))}", $"{Ui.Safe(c.Name)}, {c.Members} ants");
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
        Goal.Fight => $"Fighting {c.Target?.Name ?? "an attacker"}", Goal.SeekMate => "Looking for a mate", Goal.Travel => "On a journey", Goal.Dig => "Digging",
        Goal.Haul => c.Carry > 0.5 ? "Carrying food home" : "Returning to the nest", Goal.TakeCore => "Going for a monster core", Goal.Loot => "Going for loot", Goal.Harvest => "Taking what a body has to give",
        Goal.Work => "Working", Goal.StrikeCore => "Attacking the dungeon core", _ => "Idle",
    }) + (c.Pregnant ? ", expecting young" : "");
}

public static class Texts
{
    /// <summary>First letter large, the rest untouched. Godot's own Capitalize changes the whole text.</summary>
    public static string Many(int n, string one) => $"{n:#,0} {(n == 1 ? one : Plural(one))}";

    public static string Plural(string one)
    {
        foreach (var (end, many) in new[] { ("wolf", "wolves"), ("dwarf", "dwarves"), ("elf", "elves"), ("folk", "folk"), ("kin", "kin"), ("armor", "armor"), ("silk", "silk"), ("moss", "moss"), ("s", "ses"), ("x", "xes"), ("ch", "ches"), ("sh", "shes") })
            if (one.EndsWith(end)) return one[..^end.Length] + many;
        return one.Length > 1 && one[^1] == 'y' && !"aeiou".Contains(one[^2]) ? one[..^1] + "ies" : one + "s";
    }

    public static string Capitalize2(this string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..];
}
