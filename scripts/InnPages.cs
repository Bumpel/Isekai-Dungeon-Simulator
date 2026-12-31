using System;
using System.Linq;
using System.Text;
using IsekaiSim;

namespace IsekaiDungeon;

/// <summary>What the window of the town shows about maps, bets and schools.</summary>
public static class InnPages
{
    private static string Cell(string text, bool grow = false) => $"[cell {(grow ? "expand=1 shrink=false " : "")}padding=0,3,18,3]{text}[/cell]";

    /// <summary>What one can see who holds the paper against the light.</summary>
    public static string AboutMap(World w, MapSheet m) => m.Kind switch
    {
        MapKind.Forged => $"Drawn at a kitchen table. {m.MakerName} has never been there.",
        MapKind.Dungeon => "The paper is a little too good. There is a cross on it.",
        _ => w.TruthOf(m) switch { > 0.8 => "Still true, almost everywhere.", > 0.5 => "Most of it is still where it was.", > 0.15 => "Some of it is still where it was.", _ => "It was right once." } + (m.Uses > 1 ? $" {TextTools.Counted(m.Uses, "party")} have gone by it." : ""),
    };

    private static string Worth(Dojo s, int grade) => EncyclopediaWords.Effects([new System.Collections.Generic.KeyValuePair<Stat, double>(s.Stat, World.ArtValue(s, grade))]);

    /// <summary>For the card of somebody who knows a secret: what it is, from whom they have it, and who has it from them.</summary>
    public static string SchoolFact(World w, Creature c, SchoolMember m)
    {
        var s = c.Art!;
        string grade = m.Teacher == 0 ? $"founder of the school of {World.ArtName(s)}" : $"{(m.Grade >= 3 ? "master" : m.Grade == 2 ? "teacher" : "pupil")} of {World.ArtName(s)}";
        string from = m.Teacher == 0 ? "" : m.Teacher < 0 ? ", out of a notebook" : s.Members.Find(x => x.Id == m.Teacher) is { } t ? $", taught by {Ui.Page(t.Id.ToString(), t.Name)}" : "";
        var pupils = s.Members.Where(x => x.Teacher == c.Id).ToList();
        return $"{grade}{from}. {EncyclopediaWords.Upper(Worth(s, c.ArtGrade))}"
            + (pupils.Count > 0 ? $"\nHas taught {string.Join(", ", pupils.Take(6).Select(x => Ui.Page(x.Id.ToString(), x.Name, x.Left > 0 ? Ui.Dim : Ui.Link)))}" : "")
            + (s.Keeper == c.Id ? "\nKeeps the notebook" : "");
    }

    public static void Schools(StringBuilder sb, World w, Main main)
    {
        if (w.Dojos.Count == 0)
        {
            sb.Append(Ui.Paint(Ui.Soft, "Everybody here does everything in the way in which it has always been done.") + "\n\n");
            sb.Append(Ui.Paint(Ui.Dim, "One day a master of the guild will change a skill a little, give it a name, and look for pupils. What they know dies with the last of them, if nobody finds the notebook."));
            return;
        }
        foreach (var s in w.Dojos.OrderBy(s => s.Lost > 0).ThenByDescending(s => s.Living).ThenByDescending(s => s.Since).Take(16))
        {
            Ui.Head(sb, Ui.Safe(World.ArtName(s).Capitalize2()), s.Lost > 0 ? $"lost since {w.DateText(s.Lost).Replace("Day", "day").ToLowerInvariant()}" : $"since year {s.Since / w.Def.TicksPerDay / w.Def.DaysPerYear + 1}");
            sb.Append($"{Ui.Page($"skill:{s.Skill.Id}", s.Skill.Name)}, but {Ui.Safe(s.Secret)}. {Ui.Paint(Ui.Dim, $"{EncyclopediaWords.Upper(Worth(s, 3))} for a master.")}\n");
            if (s.Parent > 0 && w.SchoolOf(s.Parent) is { } old) sb.Append(Ui.Paint(Ui.Soft, $"Began as {Ui.Safe(World.ArtName(old))}, half an inch ago.") + "\n");
            if (s.Lost == 0 && s.Enemy > 0 && w.SchoolOf(s.Enemy) is { Lost: 0 } foe) sb.Append(Ui.Paint(Ui.Warn, $"Does not sit at one table with {Ui.Safe(World.ArtName(foe))}. In the yard it is {s.Won} to {foe.Won}.") + "\n");
            // Who has it from whom: the founder first, and below each of them those they have taught.
            var shown = new System.Collections.Generic.HashSet<int>();
            void Line(SchoolMember m, int deep)
            {
                if (!shown.Add(m.Id) || shown.Count > 30) return;
                string what = m.Teacher == 0 ? "founder" : m.Teacher < 0 ? "out of the notebook" : m.Grade >= 3 ? "master" : m.Grade == 2 ? "teacher" : "pupil";
                sb.Append($"{new string(' ', 3 + deep * 5)}{Ui.Page(m.Id.ToString(), m.Name, m.Left > 0 ? Ui.Dim : Ui.Link)}  {Ui.Paint(Ui.Dim, what + (m.Fell ? ", dead" : m.Left > 0 ? ", gone" : "") + (s.Keeper == m.Id ? ", keeps the notebook" : ""))}\n");
                foreach (var next in s.Members.Where(x => x.Teacher == m.Id)) Line(next, Math.Min(6, deep + 1));
            }
            foreach (var m in s.Members.Where(m => m.Teacher <= 0 || !s.Members.Exists(x => x.Id == m.Teacher))) Line(m, 0);
            if (s.Lost > 0) sb.Append(Ui.Paint(Ui.Dim, s.Notebook ? "Nobody knows it any more. There was a notebook, and it has to be somewhere." : "Nobody knows it any more, and nothing was written down.") + "\n");
        }
    }

    /// <summary>For the card of one of the two who only pretend.</summary>
    public static string Arrangement(World w, FixedFight f, Creature c) => $"{Ui.Page(f.Other(c.Id).ToString(), f.OtherName(c.Id))}. They pretend to fight, "
        + (f.Shows == 0 ? "and have not begun yet" : f.Shows == 1 ? "once so far" : $"{f.Shows} times so far") + (f.Theatre ? ". Everybody knows, and comes to watch" : ". Nobody knows");

    /// <summary>The slate at the inn: what one can bet on at the moment, and how the last ones have ended.</summary>
    public static void Bets(StringBuilder sb, World w, Main main)
    {
        var open = w.Wagers.Where(x => x.Open).Reverse().ToList();
        var over = w.Wagers.Where(x => !x.Open && x.Result != "").Reverse().Take(open.Count > 0 ? 3 : 4).ToList();
        if (open.Count + over.Count == 0) return;
        Ui.Head(sb, "The betting table", "at the inn");
        foreach (var x in open)
        {
            sb.Append($"[b]{main.Links.Make(x.Title, Ui.Ink)}[/b]  {Ui.Paint(Ui.Soft, main.Links.Make(x.Question))}\n");
            foreach (bool yes in new[] { true, false })
            {
                string who = string.Join(", ", x.Stakes.Where(s => s.Yes == yes).OrderByDescending(s => s.Gold).Take(4).Select(s => $"{Ui.Page(s.Who.ToString(), s.Name.Split(' ')[0])} {Ui.Paint(Ui.Dim, $"{s.Gold:0}")}"));
                int more = x.Stakes.Count(s => s.Yes == yes) - 4;
                sb.Append($"   {x.Pot(yes):0} gold on \"{Ui.Safe(yes ? x.Yes : x.No)}\"{(who == "" ? "" : $"  {who}{(more > 0 ? Ui.Paint(Ui.Dim, $" and {more} more") : "")}")}\n");
            }
            if (x.Help != "") sb.Append(Ui.Paint(Ui.Warn, $"   What the slate does not say: {Ui.Safe(x.HelperName)} has helped luck with {Ui.Safe(x.Help)}.") + "\n");
        }
        if (open.Count > 0 && over.Count > 0) sb.Append(Ui.Paint(Ui.Soft, "Paid out lately") + "\n");
        foreach (var x in over)
            sb.Append(Ui.Paint(Ui.Dim, $"{w.DateText(x.Ended).Replace("Day", "day")}  {main.Links.Make(x.Title)}. {main.Links.Make(x.Result)}.{(x.Help != "" && !x.Known ? $" Nobody has noticed that {Ui.Safe(x.HelperName)} had helped luck with {Ui.Safe(x.Help)}." : "")}") + "\n");
    }

    public static void Maps(StringBuilder sb, World w, Main main)
    {
        if (w.Maps.Count == 0) return;
        Ui.Head(sb, "Maps", "by the door, no promises about the stairs");
        sb.Append("[table=3]");
        foreach (var m in w.Maps.GroupBy(m => m.Floor).OrderBy(g => g.Key).SelectMany(g => g.OrderByDescending(m => m.Drawn).Take(2)).Take(10))
            sb.Append(Cell(Ui.Hint(AboutMap(w, m), $"Floor {m.Floor}"), true) + Cell(Ui.Paint(Ui.Soft, $"{w.DateText(m.Drawn).Replace("Day", "day")}, {main.Links.Make(m.MakerName)}")) + Cell($"{w.PriceOf(m):0} gold"));
        sb.Append("[/table]\n");
    }
}
