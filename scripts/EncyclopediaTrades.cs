using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using IsekaiSim;
using Words = IsekaiDungeon.EncyclopediaWords;

namespace IsekaiDungeon;

/// <summary>The pages about trades, and about what is made to be used up.</summary>
public partial class Encyclopedia
{
    public static string UseText(ProvisionUse u) => u switch
    {
        ProvisionUse.Hurt => "when badly wounded", ProvisionUse.Poisoned => "when poisoned", ProvisionUse.Drained => "when the mana runs out in a fight", ProvisionUse.Hungry => "when hungry",
        ProvisionUse.Fight => "before a hard fight", ProvisionUse.Deep => "on floor 3 and below", ProvisionUse.Lost => "when there is no other way out", _ => "when the blade is worn",
    };

    public static string WhatItDoes(ProvisionDef d)
    {
        var parts = new List<string>();
        if (d.Heal > 0) parts.Add($"heals {d.Heal:P0} of the health");
        if (d.Mana > 0) parts.Add($"gives back {d.Mana:P0} of the mana");
        if (d.Food > 0) parts.Add($"fills {d.Food:P0} of the stomach");
        if (d.Ward > 0) parts.Add($"a shield worth {d.Ward:P0} of the health");
        if (d.Mends > 0) parts.Add($"mends the weapon by {d.Mends:P0}");
        if (d.Cures) parts.Add("removes poison");
        if (d.BringsHome) parts.Add("brings the reader back to the town at once");
        if (d.Effects.Count > 0) parts.Add($"{Words.Effects(d.Effects)} for {(d.Days >= 1 ? $"{Words.Num(d.Days)} {(d.Days == 1 ? "day" : "days")}" : $"{Math.Round(d.Days * 24)} hours")}");
        return string.Join(", ", parts);
    }

    private void TradePage(TradeDef t)
    {
        Title(t.Name, "A trade. Anybody can have one beside their class", t.Description, t.Color, $"trade:{t.Id}", "\u25c6", t.Color);
        if (Reader is { Trade: { } mine } c && mine.Def == t)
        {
            var line = MakeLabel("", 15, Good);
            _page.AddChild(line);
            Live(() => line.Text = $"{c.FullName}: {World.RankOf(c)}, level {mine.Level}, {mine.Made} pieces");
        }
        Section("The five ranks", Points(t.Ranks.Select(r => $"[b]{Safe(r.Name)}[/b]{(r.WildName != "" ? $" [color={Dim}]among monsters: {Safe(r.WildName)}[/color]" : "")}  [color={Dim}]from level {r.Level}[/color]\n{Safe(r.Description)} [color={Dim}]{Words.Effects(r.Effects)}[/color]")));
        var made = C.Provisions.Where(p => p.Trade == t.Id).OrderBy(p => p.Level).ToList();
        if (made.Count > 0) Section("What is made", Points(made.Select(p => $"{Link($"provision:{p.Id}", p.Name)} [color={Dim}]level {p.Level}, {Safe(WhatItDoes(p))}[/color]")));
        if (t.Id == "smith") Section("And", $"Every weapon and armour with a recipe. The better the smith, the better the piece. Masters sign, and once in a while they make the piece of their lifetime.");
        if (t.Id == "runemaker") Section("And", "Enchantments for the things of others, and their own.");
        if (t.Id == "cook") Section("And", "Meals beside the fire, for everybody who sits there. For that they need something that has just died and that one can eat.");
        Section("How one gets there", Points([
            "People pay for lessons, if somebody in town knows how. " + (t.LikesClasses.Count > 0 ? $"Most likely: {Words.List(t.LikesClasses.Select(id => C.Classes.Find(k => k.Id == id)).OfType<ClassDef>().Select(k => Link($"class:{k.Id}", k.Name)))}." : ""),
            $"Monsters with hands and some mind find it out alone, after five pieces.{(t.Skill != "" && FindSkill(t.Skill) is { } s ? $" {SkillLink(s.Id)} helps." : "")}"]));
        var box = Write(_page, "");
        Live(() =>
        {
            var best = Main.World.Creatures.Concat(Main.World.Town?.Folk ?? []).Where(o => o.Alive && o.Trade?.Def == t).OrderByDescending(o => o.Trade!.Level).Take(8).ToList();
            string text = best.Count == 0 ? $"[color={Dim}]Nobody in this world does it yet.[/color]" : "[b]The best in this world[/b]\n" + string.Join("\n", best.Select(o => $"{Ui.LinkTo(o)}  [color={Dim}]{Safe(World.RankOf(o).ToLowerInvariant())}, level {o.Trade!.Level}{(o.Trade.Saved > 0 ? $", has saved {o.Trade.Saved}" : "")}[/color]"));
            if (box.Text != text) box.Text = text;
        });
    }

    private void ProvisionPage(ProvisionDef d)
    {
        Title(d.Name, d.Kind switch { "meal" => "A meal", "rune" => "A word on paper, to be read once", "tool" => "For the bag", _ => "A potion" }, d.Description, d.Color, $"provision:{d.Id}", "\u25c6", d.Color);
        Facts(("What it does", WhatItDoes(d)), ("Taken", UseText(d.Use)), ("Price", $"about {Words.Num(d.Value * 1.4)} gold"));
        if (C.Trades.Find(t => t.Id == d.Trade) is { } trade)
            Section("How it is made", $"{Link($"trade:{trade.Id}", trade.Name)}, from level {d.Level}: {Words.List(d.Recipe.Select(r => $"{r.Value} {Link($"material:{r.Key}", (C.Materials.Find(m => m.Id == r.Key)?.Name ?? r.Key).ToLowerInvariant())}"))}");
        if (Main.World.Town == null) return;
        var now = MakeLabel("", 15);
        _page.AddChild(now);
        Live(() => { if (Main.World.Town is { } t) now.Text = $"{t.Provisions.Count(p => p.Def == d)} in the shop of {t.Name}, {Main.World.Creatures.Sum(c => c.Pack.Count(p => p.Def == d))} in somebody's bag"; });
    }
}

/// <summary>The pages about exchangeable parts.</summary>
public partial class Encyclopedia
{
    private void ComponentPage(ComponentDef d)
    {
        string material = C.Materials.Find(m => m.Id == d.Material)?.Name ?? d.Material;
        Title(d.Slot == "grip" ? $"Grip of {d.Name}" : d.Name, d.Slot switch { "core" => "A heart for a weapon, an armour or a trinket. It can be exchanged", "grip" => "A grip or a lining. It can be exchanged", _ => "What things are made of" }, d.Description, d.Color, $"component:{d.Id}", "\u25c6", d.Color);
        Facts(("Needs", $"1 {Link($"material:{d.Material}", material.ToLowerInvariant())}"), ("Skill", $"a smith of level {d.Level}"), ("Effect", OrNothing(Words.Effects(d.Effects))), ("Lasts", d.Lasts > 0 ? $"{d.Lasts:P0} longer" : ""),
            ("Fits", d.On.Count == 0 ? "everything" : Words.List(d.On.Select(o => o == "armor" ? "armour" : o + "s"))));
        if (d.Element != "") Section("Its element", $"{Link($"mana:{d.Element}", d.Element.Capitalize2())}. Whoever is attuned to the same gets half as much again out of it.");
        Section("How it gets there", Points([
            "New pieces get what lies in the workshop, if the smith is good enough.",
            "Adventurers have a grip or a heart changed at the smithy, when they can pay for it. The thing stays the same: its name, its kills and its history remain.",
            "The smith of a tribe does it beside the fire."]));
        var now = MakeLabel("", 15);
        _page.AddChild(now);
        Live(() => { int n = Main.World.Creatures.Sum(c => c.Items.Count(i => i.Core == d || i.Grip == d)); now.Text = n == 0 ? "Nobody carries it now" : n == 1 ? "One creature carries it now" : $"{n} things in this world have it now"; });
    }

    /// <summary>What can be changed about an item, and what the same shape looks like in other materials.</summary>
    private void PartsOf(ItemDef i)
    {
        if (i.Pattern != "" && C.Items.Where(o => o.Pattern == i.Pattern && o != i).ToList() is { Count: > 0 } others)
            Section("The same in other materials", string.Join(", ", others.OrderBy(o => o.Value).Select(o => Link($"item:{o.Id}", C.Components.Find(d => d.Id == o.Body && d.Slot == "body")?.Name ?? o.Name))));
        if (i.Pattern != "" && C.Items.Where(o => o.Body == i.Body && o != i).ToList() is { Count: > 0 } alike)
            Section("Other things of the same", string.Join(", ", alike.OrderBy(o => o.Value).Select(o => Link($"item:{o.Id}", o.Name))));
        var hearts = C.Components.Where(d => d.Slot == "core" && d.Fits(i)).OrderBy(d => d.Level).ToList();
        if (hearts.Count > 0) Section("Hearts it can have", string.Join(", ", hearts.Select(d => Link($"component:{d.Id}", d.Name))));
        var grips = C.Components.Where(d => d.Slot == "grip" && d.Fits(i)).OrderBy(d => d.Level).ToList();
        if (grips.Count > 0) Section(i.Slot == ItemSlot.Weapon ? "Grips" : "Linings", string.Join(", ", grips.Select(d => Link($"component:{d.Id}", d.Name.Capitalize2()))));
    }
}
