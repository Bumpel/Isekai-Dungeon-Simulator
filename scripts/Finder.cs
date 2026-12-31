using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Godot;
using IsekaiSim;

namespace IsekaiDungeon;

/// <summary>Finds everything: creatures by name, kind, class, skill or floor, places, and pages of the book. Without a question it shows who is worth a visit.</summary>
public partial class FindWindow : GameWindow
{
    protected override string Title => "Find";
    protected override float Wide => 720;
    private const int Most = 60;
    private LineEdit _ask = null!;
    private RichTextLabel _text = null!;
    private string _page = "Everything";
    private string _shown = "?";
    private double _age;

    protected override void Build()
    {
        _ask = new LineEdit { PlaceholderText = "A name, a kind, a skill, a floor", ClearButtonEnabled = true, CustomMinimumSize = new Vector2(230, 0) };
        _ask.TextChanged += _ => { if (Scroll != null) Scroll.ScrollVertical = 0; Refresh(); };
        _ask.TextSubmitted += _ => { if (_first != "") Main.Follow(_first); };
        Bar.AddChild(_ask);
        Bar.AddChild(new Control { CustomMinimumSize = new Vector2(8, 0) });
        Pages(["Everything", "Creatures", "Places", "Book"], p => { _page = p; Refresh(); }, "Everything");
        _text = Story();
    }

    protected override void Opened() { _shown = "?"; _ask.GrabFocus(); _ask.SelectAll(); }

    /// <summary>Opens with a question already asked.</summary>
    public void Ask(string question) { _ask.Text = question; Refresh(); }

    public override void _Process(double delta)
    {
        base._Process(delta);
        _age += delta;
        if (Visible && _age > 1) { _age = 0; Refresh(); }
    }

    private string _first = "", _dead = "";

    public override void Refresh()
    {
        string question = _ask.Text.Trim();
        var sb = new StringBuilder();
        _first = "";
        if (_page is "Everything" or "Creatures") Creatures(sb, question);
        if (_page is "Everything" or "Places") Places(sb, question);
        if (_page is "Everything" or "Book" && question.Length > 1) Pages(sb, question);
        if (sb.Length == 0) sb.Append(Ui.Paint(Ui.Dim, _page == "Book" ? "Type what you are looking for." : "Nothing and nobody of that name. Try a part of the word, a floor such as \"floor 3\", or a level such as \"40+\"."));
        string text = sb.ToString().TrimEnd('\n');
        if (text != _shown) _text.Text = _shown = text;
    }

    private string Entry(string link, string name, string about, string note = "")
    {
        if (_first == "") _first = link;
        return $"[url={link}][color={Ui.Link}]{Ui.Safe(name)}[/color][/url]  {Ui.Paint(Ui.Soft, about)}{(note != "" ? "  " + Ui.Paint(Ui.Dim, note) : "")}\n";
    }

    private string About(Creature c) => $"{(c.Person != null ? World.Describe(c) : c.Kind.ToLowerInvariant())}, level {c.Level}";
    private string Where(Creature c) => World.HasTown && World.FloorOf(c.Y) == 0 ? World.Town!.Name : World.FloorText(World.FloorOf(c.Y));

    private void Creatures(StringBuilder sb, string question)
    {
        if (question == "")
        {
            var mine = Main.Watch.Living.ToList();
            if (mine.Count > 0)
            {
                Ui.Head(sb, "You keep an eye on");
                foreach (var c in mine) sb.Append(Entry(c.Id.ToString(), c.FullName, About(c), Where(c) + (c.LifeLog.Count > 0 ? $". {c.LifeLog[^1].Text}" : "")));
            }
            if (_page == "Everything") sb.Append($"{(sb.Length > 0 ? "\n" : "")}[url=somebody][color={Ui.Link}]Show me somebody to follow[/color][/url]  {Ui.Paint(Ui.Dim, "Not the strongest, but one with something ahead")}\n");
            Ui.Head(sb, "Worth a visit");
            foreach (var (c, why) in World.WorthWatching().Take(_page == "Creatures" ? 60 : 24)) sb.Append(Entry(c.Id.ToString(), c.FullName, why, $"{c.Kind.ToLowerInvariant()}, level {c.Level}, {Where(c)}"));
            var stories = World.Sagas.Where(s => s.Open && s.Entries.Count > 2).OrderByDescending(s => s.Weight).Take(6).ToList();
            if (stories.Count > 0)
            {
                Ui.Head(sb, "Stories that are going on");
                foreach (var s in stories) sb.Append(Entry($"saga:{s.Id}", s.Title, World.SagaState(s)));
            }
            return;
        }
        var words = question.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList();
        // "floor 3" and "40+" are not names.
        int floor = -1, level = 0;
        for (int i = 0; i < words.Count; i++)
            if (words[i].Equals("floor", StringComparison.OrdinalIgnoreCase) && i + 1 < words.Count && int.TryParse(words[i + 1], out int f)) { floor = f; words.RemoveRange(i--, 2); }
            else if (words[i].EndsWith('+') && int.TryParse(words[i][..^1], out int l)) { level = l; words.RemoveAt(i--); }
        var found = World.Creatures.Concat(World.Town?.Folk ?? []).Where(c => c.Alive && c.Level >= level && (floor < 0 || World.FloorNumber(World.FloorOf(c.Y)) == floor && !(World.HasTown && World.FloorOf(c.Y) == 0)))
            .Select(c => (c, score: Score(c, words))).Where(e => e.score > 0).OrderByDescending(e => e.score).ThenByDescending(e => e.c.TotalLevel).ToList();
        if (words.Count > 0 && floor < 0)
        {
            var gone = World.Dead.Values.Where(e => words.TrueForAll(x => Has(e.FullName, x) || Has(e.Kind, x))).OrderByDescending(e => words.Exists(x => Has(e.Name, x))).ThenByDescending(e => e.Weight).ToList();
            _dead = gone.Count == 0 ? "" : $"\n[b]The dead[/b]  [color={Ui.Dim}]{(gone.Count > 12 ? $"the first 12 of {gone.Count}" : gone.Count)}[/color]\n" + string.Concat(gone.Take(12).Select(e => Entry(e.Id.ToString(), e.FullName, $"{e.Kind}, level {e.Level}", $"{World.DateText(e.Died).Replace("Day", "day")}, {e.End}")));
        }
        else _dead = "";
        if (found.Count == 0) { sb.Append(_dead.TrimStart('\n')); return; }
        bool marked = Main.Marked.Count > 0 && Main.Marked.Contains(found[0].c.Id);
        string mark = marked ? "[url=unmark]take the marks off the map[/url]" : $"[url=mark:{string.Join(',', found.Take(400).Select(e => e.c.Id))}]mark them on the map[/url]";
        Ui.Head(sb, "Creatures", $"{(found.Count > Most ? $"the first {Most} of {found.Count:#,0}" : found.Count.ToString())}   [color={Ui.Link}]{mark}[/color]");
        foreach (var (c, _) in found.Take(_page == "Creatures" ? Most * 2 : Most / 3)) sb.Append(Entry(c.Id.ToString(), c.FullName, About(c), Reason(c, words) + Where(c)));
        sb.Append(_dead);
        if (_page != "Creatures" && found.Count > Most / 3) sb.Append(Ui.Paint(Ui.Dim, "More under \"Creatures\".") + "\n");
    }

    private static bool Has(string text, string word) => text.Contains(word, StringComparison.OrdinalIgnoreCase);

    /// <summary>Every word has to fit somewhere. Names count most, then kinds, then what somebody can do or carries.</summary>
    private int Score(Creature c, List<string> words)
    {
        int sum = 1;
        foreach (string w in words)
        {
            int best = c.Name.StartsWith(w, StringComparison.OrdinalIgnoreCase) && c.Notable ? 40 : Has(c.FullName, w) && c.Notable ? 25 : Has(c.Kind, w) || Has(c.Species.Name, w) ? 12 : Has(c.Species.Lineage, w) ? 8
                : c.Person?.Class is { } k && Has(k.Name, w) || c.Person is { Job: not "" } p && Has(p.Job, w) ? 10 : c.Concept is { } idea && Has(idea.Name, w) || c.Attunement is { } m && Has(m.Name, w) ? 6
                : c.Trade != null && (Has(World.RankOf(c), w) || Has(c.Trade.Def.Name, w)) ? 15 : Has(Tag(c), w) ? 14 : c.Skills.Exists(s => Has(s.Def.Name, w)) ? 4 : c.Items.Exists(i => Has(i.FullName, w)) ? 4 : c.Blood is { } blood && Has(blood.Name, w) ? 5 : 0;
            if (best == 0) return 0;
            sum += best;
        }
        return sum;
    }

    private static string Tag(Creature c) => (c.IsGuardian ? "guardian " : "") + (c.IsKeeper ? "keeper " : "") + (c.SealedUntil > 0 ? "sealed " : "") + (c.Contract != null ? "contract " : "") + (c.Bond switch { Bond.Tamed => "tamed ", Bond.Summoned => "summoned ", _ => "" }) + (c.Species.Undead ? "undead " : "") + (c.Pregnant ? "pregnant " : "") + (c.EvolvingTo != null ? "evolving " : "");

    /// <summary>Why somebody was found, if the name does not tell.</summary>
    private static string Reason(Creature c, List<string> words)
    {
        foreach (string w in words)
        {
            if (Has(c.FullName, w) || Has(c.Kind, w)) continue;
            if (c.Skills.Find(s => Has(s.Def.Name, w)) is { } s) return $"knows {s.Def.Name}, ";
            if (c.Items.Find(i => Has(i.FullName, w)) is { } i) return $"carries {i.FullName}, ";
        }
        return "";
    }

    private void Places(StringBuilder sb, string question)
    {
        var w = World;
        var all = new List<(string Link, string Name, string About, string Note)>();
        for (int z = 0; z < w.Floors.Count; z++)
        {
            bool town = w.HasTown && z == 0;
            int here = w.Creatures.Count(c => w.FloorOf(c.Y) == z);
            all.Add(($"floor:{z}", town ? w.Town!.Name : w.Floors[z].Name, town ? $"the {w.Town!.LevelName} above" : $"floor {w.FloorNumber(z)}", town ? "" : $"{string.Join(", ", w.BiomesOf(z).Select(b => b.Name))}, {here} creatures"));
        }
        foreach (var p in w.Places) all.Add(($"site:{p.Id}", p.Name.Capitalize2(), p.Def.Name != p.Name.Replace("the ", "").Capitalize2() ? p.Def.Name.ToLowerInvariant() : "special place", $"{w.FloorText(w.FloorOf(p.Y))}{(p.Story.Count > 0 ? $". {p.Story[^1].Text}" : "")}"));
        if (w.Core is { } core) all.Add(($"tile:{core.Y * w.W + core.X}", "The dungeon core", $"level {core.Level}", w.FloorText(w.FloorOf(core.Y))));
        foreach (var s in w.Shops.Where(s => s.Keeper.Alive)) all.Add(($"tile:{s.Y * w.W + s.X}", $"The shop of {s.Keeper.Name}", $"{s.Stock.Count} things on a blanket", w.FloorText(w.FloorOf(s.Y))));
        foreach (int t in w.Waystones) all.Add(($"tile:{t}", "Waystone", "the short way down", w.FloorText(w.FloorOf(t / w.W))));
        foreach (var k in w.Colonies.Where(k => !k.Ended)) all.Add(($"tile:{k.NestY * w.W + k.NestX}", k.Name, $"{k.Members} live there", w.FloorText(w.FloorOf(k.NestY))));
        if (w.Town is { } t1) foreach (var b in t1.Buildings.Where(b => b.Kind != "house")) all.Add(($"tile:{b.DoorY * w.W + b.DoorX}", w.Content.Buildings.Find(d => d.Id == b.Kind)?.Name ?? b.Kind.Capitalize2(), "in town", ""));
        if (question != "" || _page == "Places") foreach (var k in w.Chests.Where(k => !k.Opened)) all.Add(($"tile:{k.Y * w.W + k.X}", "Chest", "still closed", w.FloorText(w.FloorOf(k.Y))));
        var words = question.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var found = all.Where(e => words.All(x => Has($"{e.Name} {e.About} {e.Note}", x))).ToList();
        if (found.Count == 0 || question == "" && _page != "Places") return;
        Ui.Head(sb, "Places", found.Count > 100 ? $"the first 100 of {found.Count}" : "");
        foreach (var e in found.Take(_page == "Places" ? 100 : 12)) sb.Append(Entry(e.Link, e.Name, e.About, e.Note));
    }

    private void Pages(StringBuilder sb, string question)
    {
        var c = Main.Content;
        var all = new List<(string Link, string Name, string About, string Note)>();
        all.AddRange(c.Species.Where(s => s.MadeFrom == "").Select(s => ($"species:{s.Id}", s.Name, s.Tier > 0 ? $"form of tier {s.Tier + 1}" : "creature", s.Description)));
        all.AddRange(c.Skills.Select(s => ($"skill:{s.Id}", s.Name, $"{s.Rarity.ToString().ToLowerInvariant()} skill{(s.Effects.Count > 0 ? $", {EncyclopediaWords.Effects(s.Effects)} per level" : s.Active is { } a ? $", {EncyclopediaWords.Spell(a, c).Split('.')[0].ToLowerInvariant()}" : "")}", s.Description)));
        all.AddRange(c.Classes.Select(k => ($"class:{k.Id}", k.Name, $"class of tier {k.Tier}", k.Description)));
        all.AddRange(c.Items.Select(i => ($"item:{i.Id}", i.Name, $"{EncyclopediaWords.Slot(i.Slot)}, {EncyclopediaWords.Effects(i.Effects)}", i.Description)));
        all.AddRange(c.Parts.Select(p => ($"part:{p.Id}", p.Name, "body part", string.Join(", ", p.Mutations.Select(m => m.Name)))));
        all.AddRange(c.Biomes.Select(b => ($"biome:{b.Id}", b.Name, "landscape", b.Description)));
        all.AddRange(c.Places.Select(p => ($"place:{p.Id}", p.Name, "special place", p.Description)));
        all.Add(("riddle:clues", "Who Built the System", "riddle", "What this world has given away so far, and what the System should not have said"));
        all.Add(("riddle:chair", "The Empty Chair", "riddle", "Who has sat on the chair below the last floor, and which rules have changed since"));
        all.AddRange(c.Lore.Select(l => ($"lore:{l.Id}", l.Name, "belief", l.Text)));
        all.AddRange(c.Trades.Select(t => ($"trade:{t.Id}", t.Name, "trade", t.Description + " " + string.Join(" ", t.Ranks.Select(r => $"{r.Name} {r.WildName}")))));
        all.AddRange(c.Components.Where(d => d.Slot != "body").Select(d => ($"component:{d.Id}", d.Slot == "grip" ? $"Grip of {d.Name}" : d.Name, d.Slot == "grip" ? "grip or lining" : "heart for a thing", d.Description)));
        all.AddRange(c.Provisions.Select(p => ($"provision:{p.Id}", p.Name, $"{p.Kind}, {Encyclopedia.WhatItDoes(p)}", p.Description)));
        all.AddRange(c.Moods.Select(m => ($"mood:{m.Id}", m.Name, "mood of a floor", m.Description)));
        all.AddRange(c.ManaKinds.Select(m => ($"mana:{m.Id}", m.Name, "kind of mana", m.Description)));
        all.AddRange(c.Bloodlines.Select(b => ($"blood:{b.Id}", b.Name, "bloodline", b.Description)));
        all.AddRange(c.Concepts.Select(k => ($"concept:{k.Id}", k.Name, "concept", k.Description)));
        all = all.Where(e => Has(e.Name, question) || Has(e.Note, question)).OrderByDescending(e => e.Name.StartsWith(question, StringComparison.OrdinalIgnoreCase)).ThenByDescending(e => Has(e.Name, question)).ThenBy(e => e.Name, StringComparer.Ordinal).ToList();
        if (all.Count == 0) return;
        Ui.Head(sb, "In the book", all.Count > Most ? $"the first {Most} of {all.Count}" : all.Count.ToString());
        foreach (var e in all.Take(_page == "Book" ? Most : 12)) sb.Append(Entry(e.Link, e.Name, e.About, e.Note.Length > 90 ? e.Note[..88] + "…" : e.Note));
    }
}
