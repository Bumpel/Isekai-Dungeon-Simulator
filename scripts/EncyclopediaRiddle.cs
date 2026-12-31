using System;
using System.Linq;
using Godot;
using IsekaiSim;

namespace IsekaiDungeon;

/// <summary>Two pages about what lies behind everything: the clues this world has given, and the chair below its last floor.</summary>
public partial class Encyclopedia
{
    private const string RiddlePage = "riddle:clues", ChairPage = "riddle:chair";

    private static string DateOf(World w, long tick) => w.DateText(tick).Replace("Year", "year").Replace("Day", "day");

    private void ShowRiddle(string id) { if (id == "chair") ChairStory(); else ClueStory(); }

    private void ClueStory()
    {
        var w = Main.World;
        string collector = w.Collector > 0 ? $"From the exercise book of {(w.FindCreature(w.Collector) != null ? Link(w.Collector.ToString(), w.CollectorName) : Safe(w.CollectorName))}" : "Nobody has begun to write it down yet";
        Title("Who Built the System", collector, "Every world has an answer to this. It is not the same in every world, and nobody says it. It only shows through now and then: between the pages of old books, on the deep floors, in the last words of a core, and when the System talks to somebody it does not mean. Not everything that sounds strange means something.", "#d8cfc0");
        if (w.Clues.Count == 0) { Write(_page, $"[color={Dim}]So far this world has not given anything away.[/color]"); return; }
        void List(string title, string source, Func<Clue, string> line)
        {
            var some = w.Clues.Where(c => c.Source == source).ToList();
            if (some.Count > 0) Section(title, Points(some.Select(c => $"{line(c)} [color={Dim}]{Teller(c)}[/color]")));
        }
        string Teller(Clue c)
        {
            string who = c.Who == "" ? "" : w.FindCreature(c.WhoId) != null || w.Dead.ContainsKey(c.WhoId) ? Link(c.WhoId.ToString(), c.Who) : Safe(c.Who);
            string by = c.Source switch
            {
                "library" => $"found by {who} in {Safe(c.Where)}", "deep" => $"seen by {who} on {Safe(c.Where)}", "core" => $"heard by {who}", "chair" => $"seen by {who}",
                _ => c.Where switch { "birth" => $"said at the birth of {who}", "death" => $"said at the death of {who}", _ => $"said to {who}" },
            };
            return $"{by}, {DateOf(w, c.Tick)}";
        }
        List("What the System has said", "system", c => $"\"{Safe(c.Text)}\"");
        List("What lay between the pages", "library", c => Safe(c.Text.Capitalize2()) + ".");
        List("What stands on the deep walls", "deep", c => Safe(c.Text) + ".");
        List("The last words of a core", "core", c => $"\"{Safe(c.Text)}\"");
        List("On the empty chair", "chair", c => Safe(c.Text) + ".");
        if (w.TruthTick > 0) Section("And then, one day", $"{Safe(w.TruthSign)}. [color={Dim}]{DateOf(w, w.TruthTick).Capitalize2()}[/color]");
        if (w.Clues.Count < World.CluesToGuess) { Write(_page, $"\n[color={Dim}]It is too early for an answer.[/color]"); return; }
        Heading("What do you think?");
        string problem = w.GuessProblem;
        if (w.GuessEcho != "") Write(_page, $"\"{Safe(Main.Content.Truths.Find(t => t.Id == w.Guessed)?.Guess ?? "")}.\" [color={Dim}]{DateOf(w, w.GuessedTick).Capitalize2()}[/color]\n{Safe(w.GuessEcho)}.");
        if (problem != "") { Write(_page, $"[color={Dim}]{Safe(problem)}.[/color]", 14); return; }
        Write(_page, $"[color={Dim}]You can say it aloud, once a year. The world will not answer. But it hears it.[/color]", 14);
        Write(_page, string.Join('\n', w.Guesses.Select(g => $"[color={Dim}]•[/color] {Link($"guess:{g.Id}", g.Text)}")));
    }

    private void ChairStory()
    {
        var w = Main.World;
        Title("The Empty Chair", "Below the last floor", "Children know the story: below the last floor there is one more, and in it stands a chair. Whoever sits down on it is asked what should be different. One thing only, and then it is so, for everybody, for ever. The guild says that the dungeon ends at the last floor. It has crossed the stairs out itself.", "#d8cfc0", $"place:{World.StairsId}");
        if (w.Rules.ChairOff) { Write(_page, $"[color={Dim}]In this world it is only a story. The rules of the world say so.[/color]"); return; }
        if ((w.LastStairs ?? w.Places.FindLast(o => o.Def.Id == World.StairsId)) is { } p) Section("The stairs", $"{Link($"site:{p.Id}", "Show them on the map")}\n{Points(p.Story.TakeLast(12).Select(s => $"{Safe(s.Text)}. [color={Dim}]{DateOf(w, s.Tick).Capitalize2()}[/color]"))}");
        string Who(Decree d) => w.FindCreature(d.Who) != null || w.Dead.ContainsKey(d.Who) ? Link(d.Who.ToString(), d.WhoName) : Safe(d.WhoName);
        if (w.Decrees.Count == 0) { Write(_page, $"[color={Dim}]{(w.TurnedBack > 0 ? "Somebody has stood before it. Nobody has sat down on it so far." : w.Climber != 0 ? "Somebody is on the stairs at this moment." : "Nobody has ever sat on it, as far as anybody knows.")}[/color]"); return; }
        Heading("What is different since");
        foreach (var d in w.Decrees.AsEnumerable().Reverse())
        {
            string over = d.Replaced > 0 ? $" [color={Dim}]It was so until {DateOf(w, d.Replaced)}, when somebody else was asked.[/color]" : "";
            Write(_page, $"[b]\"{Safe(d.Text)}\"[/b]\n{Who(d)}, {Safe(d.What)}, {DateOf(w, d.Tick)}.{(d.Reason != "" ? $" {Safe(d.Reason)}." : "")}{over}\n[color={Dim}]{Safe(Main.Content.Decrees.Find(x => x.Id == d.Id)?.Note ?? "")}[/color]");
        }
    }

    /// <summary>True if the link was an answer to the riddle.</summary>
    private bool SayAloud(string key)
    {
        if (!key.StartsWith("guess:")) return false;
        Main.Tell(Main.World.GuessTruth(key[6..]).Text, 5);
        ShowPage();
        return true;
    }
}
