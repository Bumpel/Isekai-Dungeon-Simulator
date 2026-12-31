using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using IsekaiSim;
using Words = IsekaiDungeon.EncyclopediaWords;

namespace IsekaiDungeon;

/// <summary>The left side of the encyclopedia: trees of forms and classes, and the lists.</summary>
public partial class Encyclopedia
{
    private string _treeOf = "";
    private readonly Dictionary<string, FormNode> _nodes = [];
    private readonly Dictionary<string, EvolutionDef> _paths = [];

    // ------------------------------------------------------------ evolution

    private void ShowEvolutionTree(SpeciesDef s)
    {
        string wish = $"lineage:{s.Lineage}", node = NodeId(s);
        if (_treeOf != wish) BuildEvolutionTree(s.Lineage);
        // Whoever looks at a certain undead wants to know what that one can become.
        if (s.Origin != "" && s.MadeFrom != "") ChooseOrigin(_groups.FindIndex(g => g.Members.Exists(m => m.Id == s.Origin)));
        UpdateTree();
        _tree.Mark(node, reveal: true);
    }

    private void BuildEvolutionTree(string lineage)
    {
        _treeOf = $"lineage:{lineage}";
        _nodes.Clear();
        _paths.Clear();
        Clear(_chips);
        foreach (var (id, members) in TreeLineages())
        {
            var b = MakeButton(Words.Upper(Words.Plural(Words.Plain(id))), members[0].Description, () => { _treeOf = ""; Go($"species:{NodeId(members[0])}", Tab.Evolution); }, true);
            b.SetPressedNoSignal(id == lineage);
            var look = members.Find(m => m.Caste == "worker") ?? members[0];
            if (PicturesOf($"species:{look.Id}").FirstOrDefault() is { } icon) { b.Icon = icon; b.AddThemeConstantOverride("icon_max_width", 22); b.TextureFilter = TextureFilterEnum.LinearWithMipmaps; }
            _chips.AddChild(b);
        }

        var edges = new List<FormEdge>();
        FormNode NodeOf(SpeciesDef s)
        {
            if (_nodes.TryGetValue(s.Id, out var known)) return known;
            return _nodes[s.Id] = new FormNode
            {
                Id = s.Id, Title = s.Name, Tier = s.Tier + 1, Pictures = PicturesOf($"species:{s.Id}"), Letter = s.Symbol,
                Color = Color.FromString(s.Color, Colors.White), Tip = $"{(s.Pattern != null ? $"Every {s.Name.ToLowerInvariant()}, whatever it was in life" : s.Name)}\n{s.Description}",
            };
        }
        foreach (var s in Forms.Where(s => s.Lineage == lineage)) NodeOf(s);
        foreach (var e in C.Evolutions)
        {
            if (e.Target == null || e.Sideways) continue; // changes sideways are on the page of the form
            var sources = SourcesOf(e);
            if (e.Target.Lineage != lineage && !sources.Exists(s => s.Lineage == lineage)) continue;
            _paths[e.Id] = e;
            foreach (var from in sources)
            {
                if (from == e.Target) continue;
                string label = $"level {(e.Level > 0 ? e.Level : from.LevelCap)}";
                if (e.Origin.Count > 0)
                {
                    var was = e.Origin.Select(GroupName).ToList();
                    label = $"{(was.Count > 2 ? $"{string.Join(", ", was.Take(1))}, {was.Count - 1} more" : string.Join(", ", was))}\n{label}";
                }
                edges.Add(new FormEdge { Id = e.Id, From = NodeOf(from), To = NodeOf(e.Target), Label = label });
            }
        }
        BuildOrigins(lineage);
        _tree.ColumnName = "Tier";
        _tree.Show(_nodes.Values.ToList(), edges);
        _legend.Text = "In colour: has lived in this world.  Dark: never seen here.  Green: your selected creature.  Drag to move, wheel to zoom.";
        _treeState = "";
        ChooseOrigin(-1);
    }

    // ---- What the undead were in life ----

    private readonly List<(string Name, List<SpeciesDef> Members)> _groups = [];
    private int _origin = -1;

    /// <summary>Living species that have the same ways open to them after death share one button.</summary>
    private void BuildOrigins(string lineage)
    {
        Clear(_origins);
        _groups.Clear();
        _origin = -1;
        var asking = _paths.Values.Where(e => e.Origin.Count > 0).ToList();
        var patterns = _nodes.Keys.Where(id => FindSpecies(id)!.Pattern != null).ToHashSet();
        _origins.Visible = _originText.Visible = asking.Count > 0 && patterns.Count > 0;
        if (!_origins.Visible) return;
        var living = C.Species.Where(s => patterns.Contains(s.MadeFrom)).Select(s => FindSpecies(s.Origin)).OfType<SpeciesDef>().Distinct().ToList();
        foreach (var group in living.GroupBy(s => string.Concat(asking.Select(e => Fits(s, e.Origin) ? '1' : '0'))))
        {
            // Whole lineages by their name, the rest one by one.
            List<string> names = [], single = [];
            foreach (var line in group.GroupBy(s => s.Lineage))
            {
                int all = living.Count(s => s.Lineage == line.Key), here = line.Count();
                if (here == all || here > all / 2 && here > 2) names.Add(here == all ? Words.Plural(Words.Plain(line.Key)) : $"other {Words.Plural(Words.Plain(line.Key))}");
                else single.AddRange(line.Select(s => s.Name.ToLowerInvariant()));
            }
            names.AddRange(single);
            _groups.Add((Words.Upper(names.Count > 3 ? $"{string.Join(", ", names.Take(2))} and {names.Count - 2} more" : Words.List(names)), group.ToList()));
        }
        var label = MakeLabel("In life it was one of the", 14, Dim);
        label.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        _origins.AddChild(label);
        Button Chip(string text, string tip, int number)
        {
            var b = MakeButton(text, tip, () => { ChooseOrigin(number); UpdateTree(); }, true);
            b.AddThemeFontSizeOverride("font_size", 14);
            _origins.AddChild(b);
            return b;
        }
        Chip("Anyone", "Show every path", -1);
        for (int i = 0; i < _groups.Count; i++) Chip(_groups[i].Name, string.Join(", ", _groups[i].Members.Select(m => m.Name)), i);
    }

    private void ChooseOrigin(int number)
    {
        _origin = number;
        int at = -1;
        foreach (var b in _origins.GetChildren().OfType<Button>()) b.SetPressedNoSignal(at++ == number);
        if (number < 0 || number >= _groups.Count)
        {
            foreach (var n in _tree.Nodes) n.Dim = false;
            foreach (var e in _tree.Edges) e.Dim = false;
            _originText.Text = "The dead stay what they were: a goblin rises as a goblin zombie or goblin skeleton. What they can become later depends on their former life.";
        }
        else
        {
            var was = _groups[number].Members[0];
            foreach (var e in _tree.Edges) e.Dim = !Fits(was, _paths[e.Id].Origin);
            // Only what can be reached from the first bodies counts.
            var reached = _tree.Nodes.Where(n => FindSpecies(n.Id)!.Pattern != null).ToHashSet();
            for (bool more = true; more;)
            {
                more = false;
                foreach (var e in _tree.Edges) if (!e.Dim && reached.Contains(e.From) && reached.Add(e.To)) more = true;
            }
            foreach (var n in _tree.Nodes) n.Dim = !reached.Contains(n);
            foreach (var e in _tree.Edges) e.Dim |= e.From.Dim;
            var forms = reached.Where(n => FindSpecies(n.Id)!.Pattern == null).OrderBy(n => n.Tier).Select(n => n.Title).ToList();
            _originText.Text = forms.Count == 0
                ? $"{_groups[number].Name}: they rise from the dead, but have no way to evolve after that."
                : $"{_groups[number].Name}: after death they can become {Words.List(forms, "or")}.";
        }
        _tree.QueueRedraw();
    }

    // ------------------------------------------------------------ classes

    private static Color RarityOf(Rarity r) => Hud.ColorOf(r);

    private void ShowClassTree(string current)
    {
        string wish = current == "" ? "bloodlines" : "classes";
        if (_treeOf != wish)
        {
            _treeOf = wish;
            Clear(_chips);
            void Chip(string text, bool on, string key) { var b = MakeButton(text, "", () => Go(key, Tab.Classes), true); b.SetPressedNoSignal(on); _chips.AddChild(b); }
            if (C.Classes.Count > 0) Chip("Classes of adventurers", current != "", $"class:{C.Classes.MinBy(k => k.Tier)!.Id}");
            foreach (var b in C.Bloodlines) Chip(Words.Upper(b.Name), false, $"blood:{b.Id}");
            _origins.Visible = false;
            _originText.Visible = current != "";
            _originText.Text = "At the level cap of a class, an adventurer in town can advance to a class of the next tier. Rare classes are only offered to those who have earned them.";
            if (current != "") BuildClassTree();
        }
        if (current == "")
        {
            // The bloodlines share one small picture: every stage of the chosen family.
            BuildBloodTree();
            foreach (var b in _chips.GetChildren().OfType<Button>()) b.SetPressedNoSignal(b.Text == Words.Upper(C.Bloodlines.Find(l => $"blood:{l.Id}" == _now.Key)?.Name ?? ""));
        }
        UpdateTree();
        if (current != "") _tree.Mark(current, reveal: true);
    }

    private void BuildClassTree()
    {
        _nodes.Clear();
        _paths.Clear();
        foreach (var k in C.Classes)
            _nodes[k.Id] = new FormNode
            {
                Id = k.Id, Title = k.Name, Tier = k.Tier, Pictures = PicturesOf($"class:{k.Id}"), Letter = k.Name == "" ? "?" : k.Name[..1], Color = RarityOf(k.Rarity), Frame = RarityOf(k.Rarity),
                Tip = $"{k.Name}, {Words.Rarity(k.Rarity)}\n{k.Description}",
            };
        var edges = new List<FormEdge>();
        foreach (var old in C.Classes)
            foreach (var next in old.Options)
                if (old != next && _nodes.TryGetValue(old.Id, out var from) && _nodes.TryGetValue(next.Id, out var to))
                    edges.Add(new FormEdge { Id = $"to {next.Id}", From = from, To = to });
        _tree.ColumnName = "Tier";
        _tree.Show(_nodes.Values.ToList(), edges);
        _treeState = "";
        _legend.Text = "Frame: rarity.  In colour: somebody has had it.  Dark: nobody yet.  Green: your adventurer.  Drag to move, wheel to zoom.";
    }

    private void BuildBloodTree()
    {
        _nodes.Clear();
        _paths.Clear();
        var edges = new List<FormEdge>();
        if (C.Bloodlines.Find(b => $"blood:{b.Id}" == _now.Key) is { } line)
        {
            FormNode? last = null;
            for (int i = 0; i < line.Stages.Count; i++)
            {
                var stage = line.Stages[i];
                var skill = FindSkill(stage.Skill);
                var node = _nodes[$"stage{i}"] = new FormNode
                {
                    Id = $"stage{i}", Title = skill?.Name ?? stage.Skill, Tier = i + 1, Letter = (i + 1).ToString(), Color = RarityOf(skill?.Rarity ?? Rarity.Common), Frame = RarityOf(skill?.Rarity ?? Rarity.Common),
                    Status = Words.Rarity(skill?.Rarity ?? Rarity.Common), Tip = skill?.Description ?? "",
                };
                if (last != null) edges.Add(new FormEdge { Id = node.Id, From = last, To = node });
                last = node;
            }
        }
        _tree.ColumnName = "Stage";
        _tree.Show(_nodes.Values.ToList(), edges);
        _treeState = "";
        _legend.Text = "The power of a bloodline awakens in stages. Each one replaces the one before.";
    }

    // ------------------------------------------------------------ what changes while the world runs

    private string _treeState = "";

    private void UpdateTree()
    {
        if (_treeOf == "bloodlines") return;
        bool classes = _treeOf == "classes";
        var c = Reader;
        string mine = c == null ? "" : classes ? c.Person?.Class?.Id ?? "" : NodeId(c.Species);
        var state = new System.Text.StringBuilder(_treeOf);
        foreach (var n in _nodes.Values)
        {
            int living = (classes ? _aliveClasses : _alive).GetValueOrDefault(n.Id);
            n.Living = living > 0;
            n.Seen = (classes ? _seenClasses : _seen).Contains(n.Id);
            n.Status = living > 0 ? classes ? $"{living} today" : $"{living} alive" : n.Seen ? "none left" : classes ? "nobody yet" : "never seen";
            n.Tag = n.Id == mine ? $"{(c!.Name.Length > 16 ? c.Name[..15] + "." : c.Name)}, level {c.Level}/{c.LevelCap}" : "";
            state.Append(living).Append(n.Seen).Append(n.Tag);
        }
        foreach (var e in _tree.Edges)
        {
            e.Progress = -1;
            if (c != null && e.From.Id == mine)
            {
                if (classes) e.Progress = C.Classes.Find(k => k.Id == e.To.Id) is { } next && c.Person?.Class is { } old ? Share(ClassNeeds(next, old), c) : -1;
                else if (_paths.TryGetValue(e.Id, out var path) && c.Species.Evolutions.Contains(path) && World.OriginFits(c, path)) e.Progress = Share(EvolutionNeeds(path, c.Species), c);
            }
            state.Append((int)(e.Progress * 100)).Append(' ');
        }
        if (state.ToString() == _treeState) return;
        _treeState = state.ToString();
        _tree.QueueRedraw();
    }

    // ------------------------------------------------------------ lists

    private static string Rar(Rarity r) => "#" + Hud.ColorOf(r).ToHtml(false);

    private Tree BuildSkillList()
    {
        var list = MakeList(("Skill", 24), ("Effect per level", 40), ("How to get it", 40));
        foreach (var group in C.Skills.GroupBy(s => s.Rarity).OrderBy(g => g.Key))
        {
            var head = Group(list, $"{group.Key} ({group.Count()})", Rar(group.Key));
            foreach (var s in group.OrderBy(s => s.Name, StringComparer.Ordinal)) Row(list, head, $"skill:{s.Id}", Rar(s.Rarity), s.Name, ShortEffect(s), Words.Upper(ShortSource(s)));
        }
        return list;
    }

    private Tree BuildPartList()
    {
        var list = MakeList(("Part and its mutations", 32), ("Effect", 46), ("When", 32));
        foreach (var p in C.Parts)
        {
            var row = Row(list, null, $"part:{p.Id}", "#ffffff", p.Name, $"{Words.Upper(Words.Effects(p.Effects))} per level", $"Grows by {Words.Doing(p.GrowsWith.ToString())}");
            foreach (var m in p.Mutations.OrderBy(m => m.At)) Row(list, row, $"mutation:{m.Id}", "#c996ff", m.Name, Words.Upper(Words.Effects(m.Effects)), $"Choice at level {m.At}");
        }
        return list;
    }

    private Tree BuildManaList()
    {
        var list = MakeList(("Mana", 16), ("Everyone who stands in it", 42), ("Those attuned to it", 42));
        foreach (var m in C.ManaKinds) Row(list, null, $"mana:{m.Id}", m.Color, m.Name, OrNothing(Words.Upper(Words.Effects(m.Effects))), OrNothing(Words.Upper(Words.Effects(m.Attuned))));
        if (C.Biomes.Count > 0)
        {
            var lands = Group(list, "Landscapes");
            foreach (var b in C.Biomes) Row(list, lands, $"biome:{b.Id}", "#d8cfc0", b.Name, OrNothing(Words.Upper(Words.Effects(b.Effects))), $"Home of {HomeText(b)}");
        }
        if (C.Lore.Count > 0)
        {
            var tales = Group(list, "Beliefs");
            Row(list, tales, RiddlePage, "#d8cfc0", "Who Built the System", "What this world has given away so far", "");
            Row(list, tales, ChairPage, "#d8cfc0", "The Empty Chair", "Who has sat on it, and what is different since", "");
            foreach (var l in C.Lore) Row(list, tales, $"lore:{l.Id}", "#d8cfc0", l.Name, l.Text.Length > 70 ? l.Text[..l.Text.LastIndexOf(' ', 68)] + "…" : l.Text, "");
        }
        if (C.Places.Count > 0)
        {
            var sites = Group(list, "Places");
            foreach (var p in C.Places) Row(list, sites, $"place:{p.Id}", p.Color, p.Name, OrNothing(Words.Upper(Words.Effects(p.Effects))), Inspector.RuleText(p.Rule));
        }
        if (C.Moods.Count > 0)
        {
            var moods = Group(list, "Moods");
            foreach (var m in C.Moods) Row(list, moods, $"mood:{m.Id}", m.Color, m.Name, OrNothing(Words.Upper(Words.Effects(m.Effects))), m.Description);
        }
        if (C.Concepts.Count > 0)
        {
            var ideas = Group(list, "Concepts");
            foreach (var k in C.Concepts) Row(list, ideas, $"concept:{k.Id}", k.Color, k.Name, OrNothing(Words.Upper(Words.Effects(k.Effects))), k.Price?.Text ?? "");
        }
        return list;
    }

    private static string OrNothing(string s) => s == "" ? "nothing special" : s;

    private Tree BuildItemList()
    {
        var list = MakeList(("Name", 30), ("Effect", 42), ("Where from", 40));
        foreach (var slot in C.Items.GroupBy(i => i.Slot).OrderBy(g => g.Key))
        {
            var head = Group(list, slot.Key switch { ItemSlot.Weapon => "Weapons", ItemSlot.Armor => "Armour", ItemSlot.Trinket => "Trinkets", _ => slot.Key.ToString() });
            foreach (var i in slot.OrderBy(i => i.Rarity).ThenBy(i => i.Value))
                Picture(Row(list, head, $"item:{i.Id}", Rar(i.Rarity), i.Name, Words.Upper(Words.Effects(i.Effects)), i.Recipe.Count > 0 ? Words.Upper(RecipeText(i, false)) : i.InChests ? "Only from chests" : "Something extraordinary"), $"item:{i.Id}");
        }
        if (C.Enchantments.Count > 0)
        {
            if (C.Trades.Count > 0)
            {
                var trades = Group(list, "Trades");
                foreach (var t in C.Trades) Row(list, trades, $"trade:{t.Id}", t.Color, t.Name, $"{t.Ranks.Count} ranks, from {t.Ranks[0].Name.ToLowerInvariant()} to {t.Ranks[^1].Name.ToLowerInvariant()}", t.Description);
                var hearts = Group(list, "Hearts and grips");
                foreach (var d in C.Components.Where(d => d.Slot != "body")) Row(list, hearts, $"component:{d.Id}", d.Color, d.Slot == "grip" ? $"Grip of {d.Name}" : d.Name, OrNothing(Words.Upper(Words.Effects(d.Effects))), d.Description);
                var bag = Group(list, "Potions, meals and runes");
                foreach (var p in C.Provisions) Row(list, bag, $"provision:{p.Id}", p.Color, p.Name, Words.Upper(WhatItDoes(p)), p.Description);
            }
            var head = Group(list, "Enchantments");
            foreach (var e in C.Enchantments.OrderBy(e => e.Rarity))
                Row(list, head, $"enchantment:{e.Id}", Rar(e.Rarity), Words.Upper(e.Name), Words.Upper(EnchantmentEffect(e)), $"On {(e.Slots.Count == 0 ? "anything" : Words.List(e.Slots.Select(Words.Slot), "or"))}");
        }
        if (C.Materials.Count > 0)
        {
            var head = Group(list, "Materials");
            foreach (var m in C.Materials.OrderBy(m => m.Value))
                Picture(Row(list, head, $"material:{m.Id}", "#ffffff", m.Name, $"About {Words.Num(m.Value)} gold", Words.Upper(FromText(m))), $"material:{m.Id}");
        }
        if (C.Traps.Count > 0)
        {
            var head = Group(list, "Traps");
            foreach (var t in C.Traps) Picture(Row(list, head, $"trap:{t.Id}", "#ffffff", t.Name, Words.Upper(TrapText(t)), $"From floor {t.FromFloor}"), $"trap:{t.Id}");
        }
        return list;
    }

    private Tree BuildSpeciesList()
    {
        var list = MakeList(("Species", 36), ("Alive", 14), ("Kind", 24), ("Lives on", 46));
        void Add(string title, IEnumerable<SpeciesDef> members)
        {
            TreeItem? head = null;
            foreach (var s in members)
            {
                head ??= Group(list, title);
                string kind = IsPeople(s) ? "people" : s.MadeFrom != "" ? "undead" : s.Tier > 0 ? $"form of tier {s.Tier + 1}" : s.Caste != "" ? s.Caste : "basic form";
                Picture(Row(list, head, $"species:{s.Id}", "#ffffff", s.Name, "", kind, Words.Upper(DietText(s, links: false))), $"species:{s.Id}");
            }
        }
        Add("Peoples", C.Species.Where(IsPeople));
        foreach (var (id, members) in C.Lineages)
            if (!members.TrueForAll(IsPeople)) Add(Words.Upper(Words.Plural(Words.Plain(id))), members.Where(m => m.MadeFrom == "" && !IsPeople(m)).OrderBy(m => m.Tier));
        foreach (var pattern in C.Species.Where(s => s.Pattern != null)) Add($"Versions of the {pattern.Name.ToLowerInvariant()}", C.Species.Where(s => s.MadeFrom == pattern.Id));
        return list;
    }

    private void UpdateLists()
    {
        if (!_lists.TryGetValue(nameof(Tab.Species), out var list) || !list.Visible) return;
        for (var item = list.GetRoot()?.GetFirstChild(); item != null; item = item.GetNextInTree())
        {
            if (item.GetMetadata(0).AsString() is not { Length: > 8 } key) continue;
            int n = _alive.GetValueOrDefault(key[8..]);
            string text = n > 0 ? n.ToString() : _seen.Contains(key[8..]) ? "none left" : "never seen";
            if (item.GetText(1) == text) continue;
            item.SetText(1, text);
            item.SetCustomColor(1, Color.FromString(n > 0 ? Good : Dim, Colors.White));
        }
    }

    private static void Clear(Node box)
    {
        foreach (var child in box.GetChildren()) { box.RemoveChild(child); child.QueueFree(); }
    }
}
