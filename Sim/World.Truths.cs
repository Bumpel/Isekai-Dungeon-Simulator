namespace IsekaiSim;

/// <summary>One answer to the question who built the System. See data/truths.</summary>
public sealed class TruthDef
{
    public required string Id { get; init; }
    public double Weight { get; init; } = 1;
    /// <summary>How the reader can put it. This is never said by the world.</summary>
    public string Guess { get; init; } = "";
    public List<string> Library { get; init; } = [];
    public List<string> Deep { get; init; } = [];
    public List<string> Core { get; init; } = [];
    /// <summary>With the occasion in front: "birth", "death", "level" or "any", and behind it a lineage if only they are meant.</summary>
    public List<string> System { get; init; } = [];
    public string Chair { get; init; } = "";
    public string Confirm { get; init; } = "";
    public string After { get; init; } = "";
}

/// <summary>Something that has come to light, and that nobody can explain alone.</summary>
public sealed class Clue
{
    public long Tick { get; init; }
    /// <summary>"library", "deep", "core", "system" or "chair".</summary>
    public string Source { get; init; } = "";
    public string Text { get; init; } = "";
    /// <summary>Who has found or heard it, and where.</summary>
    public string Who { get; init; } = "";
    public int WhoId { get; init; } = -1;
    public string Where { get; init; } = "";
    /// <summary>The System has said it, and it has nothing to do with anything. The world knows that, the reader does not.</summary>
    public bool Stray { get; init; }
}

/// <summary>
/// Every world has its own answer to the question who built the System. It is chosen by the number of the world, and it is never told. It only shows
/// through, in a few places. All dice here are made from the seed and the day: the search for the truth changes nothing about what happens.
/// </summary>
public sealed partial class World
{
    public List<Clue> Clues { get; } = [];
    /// <summary>When the world has given a small sign that it was understood. 0: not yet.</summary>
    public long TruthTick { get; private set; }
    public string TruthSign { get; private set; } = "";
    /// <summary>What the reader has said aloud, and when.</summary>
    public string Guessed { get; private set; } = "";
    public long GuessedTick { get; private set; }
    /// <summary>The townsperson with the exercise book.</summary>
    public int Collector { get; private set; }
    public string CollectorName { get; private set; } = "";
    private bool _signDue;
    public const int CluesToGuess = 6, CluesToKnow = 10;

    [NotSaved] private TruthDef? _truth;
    private TruthDef? Truth
    {
        get
        {
            if (_truth != null) return _truth;
            var dice = new Rng(Seed * 97 + 8687);
            double total = 0;
            foreach (var d in Content.Truths) if (d.Weight > 0) { total += d.Weight; if (dice.Chance(d.Weight / total)) _truth = d; }
            return _truth;
        }
    }
    /// <summary>For tests, and for nobody else.</summary>
    public string TruthId => Truth?.Id ?? "";

    /// <summary>True for a clue that means something. The page does not show it.</summary>
    private int RealClues => Clues.Count(c => !c.Stray);

    // ---- The four places where it shows through ----

    private void AddClue(string source, string text, Creature? who, string where, bool stray = false)
    {
        Clues.Add(new Clue { Tick = TickCount, Source = source, Text = text, Who = who?.FullName ?? "", WhoId = who?.Id ?? -1, Where = where, Stray = stray });
        Collect(text);
    }

    private string? Untold(List<string> all, Rng dice) => all.Where(x => !Clues.Exists(c => x.EndsWith(c.Text, StringComparison.Ordinal))).ToList() is { Count: > 0 } left ? dice.Pick(left) : null;

    /// <summary>Between the pages of an old book.</summary>
    private void BetweenTwoPages(Creature c, Place p)
    {
        if (Truth is not { } truth) return;
        var dice = DiceFor(c.Id, 86);
        if (Clues.Exists(k => k.Source == "library" && DaysSince(k.Tick) < 45) || !dice.Chance(c.Person != null ? 0.5 : 0.25) || Untold(truth.Library, dice) is not { } text) return;
        AddClue("library", text, c, p.Name);
        p.Tell(TickCount, $"{c.FullName} has found {text}");
        Record(News("clue library", 2), $"In {p.Name} {c.FullName} has found {text}", c);
    }

    private void TruthDay()
    {
        if (Truth is not { } truth) return;
        var dice = DiceFor(0, 87);
        if (_signDue || TruthTick == 0 && RealClues >= CluesToKnow && dice.Chance(0.05)) { GiveSign(truth); return; }
        // On the deep floors one sees things, if one has a mind for it.
        int last = Floors.Count - 1;
        if (last - FirstDungeonFloor >= 4 && TickCount > (long)Def.DaysPerYear * Def.TicksPerDay / 2 && dice.Chance(0.013))
        {
            var able = Creatures.Where(c => c.Alive && c.Adult && FloorOf(c.Y) >= Math.Max(FirstDungeonFloor + 4, last - 1) && (c.Person is { Job: "" } || c.Mind >= 12) && !c.Species.Untouchable && c.EvolvingTo == null).OrderByDescending(c => c.Person != null).ThenByDescending(c => c.Mind).ThenBy(c => c.Id).Take(5).ToList();
            if (able.Count > 0 && dice.Pick(able) is var c && Untold(truth.Deep, dice) is { } seen)
            {
                AddClue("deep", seen, c, FloorText(FloorOf(c.Y)));
                Record(News("clue deep", 2), $"{dice.Pick(new[] { $"{c.FullName} stood still on {FloorText(FloorOf(c.Y))} for a long time", $"On {FloorText(FloorOf(c.Y))} {c.FullName} has seen something and does not talk about it, or only at night", $"{c.FullName} has come back from a corner of {FloorText(FloorOf(c.Y))} into which nobody ever goes", $"{c.FullName} had only gone round the corner on {FloorText(FloorOf(c.Y))}, for a moment" })}. {seen}", c);
                return;
            }
        }
        if (dice.Chance(YearNow == 1 ? 0.015 : 0.028)) Misspeak(truth, dice);
    }

    /// <summary>The System says something that was meant for somebody else.</summary>
    private void Misspeak(TruthDef truth, Rng dice)
    {
        // Not too much of what means nothing, and never nothing else.
        bool stray = Clues.Count(c => c.Stray) <= RealClues / 2 + 1 && dice.Chance(Clues.Count == 0 ? 1 : 0.4) && Content.Truths.Exists(t => t.Id == "stray");
        var from = (stray ? Content.Truths.Find(t => t.Id == "stray")! : truth).System;
        if (Untold(from, dice) is not { } line || line.IndexOf(": ", StringComparison.Ordinal) is not (> 0 and var cut)) return;
        string[] when = line[..cut].Split(' ');
        string text = line[(cut + 2)..];
        bool Fits(Creature c) => !c.Species.Untouchable && c.Mask == null && (when.Length < 2 || c.Species.Lineage == when[1]);
        long today = TickCount - Def.TicksPerDay;
        var heard = (when[0] switch
        {
            "birth" => Creatures.Where(c => c.Alive && c.BirthTick >= today && c.MotherId >= 0 && Fits(c)),
            "death" => Corpses.Select(k => k.Body).Where(c => c.DeathTick >= today && Fits(c)),
            "level" => Creatures.Where(c => c.Alive && c.LifeLog.Count > 0 && c.LifeLog[^1].Tick >= today && c.LifeLog[^1].Text.StartsWith("Reached level ", StringComparison.Ordinal) && Fits(c)),
            _ => Creatures.Where(c => c.Alive && c.Adult && (c.Notable || c.Person != null || when.Length > 1) && Fits(c)),
        }).OrderBy(c => c.Id).ToList();
        if (heard.Count == 0) return;
        // Those who are known are listened to.
        var c = heard.Where(o => o.Notable || o.Person != null).ToList() is { Count: > 0 } known ? dice.Pick(known) : dice.Pick(heard);
        string it = c.Person != null ? "them" : "it", kind = c.Notable || c.Person != null ? "" : $", {A(c.Kind.ToLowerInvariant())}";
        AddClue("system", text, c, when[0], stray);
        string said = when[0] switch
        {
            "birth" => $"When {c.FullName}{(kind != "" ? kind + "," : "")} was born, the System said to {it}: \"{text}\"",
            "death" => $"When {c.FullName}{(kind != "" ? kind + "," : "")} died, the System had something to add: \"{text}\"",
            "level" => $"{c.FullName} had reached level {c.Level}, and the System should have said so. It said: \"{text}\"",
            _ => dice.Pick(new[] {$"The System has said something to {c.FullName}{kind} that was not meant for {it}: \"{text}\"", $"In the middle of the day the System said to {c.FullName}{kind}: \"{text}\". Then it said nothing for a while, as one does after such a thing", $"{c.FullName}{(kind != "" ? kind + "," : "")} was busy with something else when the System said: \"{text}\"", $"The System has called {c.FullName}{(kind != "" ? kind + "," : "")} and has said: \"{text}\". It was not a number, and nobody knows whom it had wanted to call" }),
        };
        if (when[0] != "death") c.Log(TickCount, $"Heard the System say: \"{text}\"");
        if (when[0] == "death" || c.LifeLog.Count == 0) Record(News("system slips", 3), said); else Tell(News("system slips", 3), said, c);
    }

    /// <summary>A core that breaks says something. Whoever has broken it has to live with it.</summary>
    private void LastWords(Creature? by, int floor)
    {
        if (Truth is not { } truth) return;
        var dice = DiceFor(floor, 88);
        var near = by ?? Creatures.Where(c => c.Alive && FloorOf(c.Y) == floor && c.Mind >= 8).OrderByDescending(c => c.Mind).ThenBy(c => c.Id).FirstOrDefault();
        if (near == null || Untold(truth.Core, dice) is not { } text) return;
        AddClue("core", text, near, FloorText(floor));
        near.Log(TickCount, $"Heard the last words of the dungeon core: \"{text}\"");
        Tell(Importance.Major, $"The last words of the dungeon core were heard by {near.FullName}: \"{text}\". {(near.Person != null ? "They have" : "It has")} asked what that means. There was nobody left to ask", near);
    }

    /// <summary>What stands on the empty chair, for the one who gets that far. See World.Chair.cs.</summary>
    private string ChairClue(Creature c)
    {
        if (Truth is not { Chair: not "" } truth || Clues.Exists(k => k.Source == "chair")) return "";
        AddClue("chair", truth.Chair, c, "below the last floor");
        return truth.Chair;
    }

    // ---- Those who collect it, and the one who reads it ----

    /// <summary>Somebody in town writes it all down. When they are gone, somebody inherits the exercise book.</summary>
    private void Collect(string text)
    {
        if (Town is not { } t || Clues.Count < 2) return;
        if (Collector > 0 && FindCreature(Collector) is { Alive: true } c && c.Person?.Leaves == false) { if (DaysSince(NotesOf(c).LastEntry) > 3) { c.Log(TickCount, $"Wrote a new line into the exercise book: {text.Capital()}"); NotesOf(c).LastEntry = TickCount; } return; }
        var dice = DiceFor(Clues.Count, 89);
        var able = Townspeople(t).Where(o => YearsOld(o) >= 7 && o.Mask == null).OrderBy(o => o.Id).ToList();
        if (able.Count == 0) return;
        var next = dice.Pick(able);
        string before = CollectorName;
        (Collector, CollectorName) = (next.Id, next.FullName);
        next.Log(TickCount, before == "" ? "Has begun to write down what the System should not have said. The exercise book was meant for recipes" : $"Has inherited an exercise book from {before}, and has read until the candle was gone");
        NotesOf(next).LastEntry = TickCount;
        if (before == "") Tell(Importance.Normal, $"{next.FullName} of {t.Name} has begun to write down everything that the System should not have said. There is an exercise book for it. It was meant for recipes", next);
    }

    public IEnumerable<(string Id, string Text)> Guesses => Content.Truths.Where(t => t.Weight > 0 && t.Guess != "").OrderBy(t => (uint)Mark(t.Id + Seed)).Select(t => (t.Id, t.Guess));
    /// <summary>Why nothing can be said now, or "".</summary>
    public string GuessProblem => Clues.Count < CluesToGuess ? "It is too early for an answer" : Guessed != "" && DaysSince(GuessedTick) < Def.DaysPerYear ? "One says such a thing once a year, not more often" : "";

    /// <summary>The reader says aloud what they think. The world does not answer. But it has heard it.</summary>
    public GodAnswer GuessTruth(string id)
    {
        if (GuessProblem != "") return new GodAnswer(false, GuessProblem);
        if (Content.Truths.Find(t => t.Id == id && t.Weight > 0) is null) return new GodAnswer(false, "Nobody has ever thought of that");
        (Guessed, GuessedTick) = (id, TickCount);
        if (id == Truth?.Id && TruthTick == 0) _signDue = true;
        return new GodAnswer(true, "You have said it aloud. It is very quiet.");
    }

    /// <summary>What has become of the last guess, as far as one can tell. Never the answer.</summary>
    public string GuessEcho => Guessed == "" ? "" : Guessed == Truth?.Id ? TruthTick > 0 ? Truth.After : "You have said it aloud. It is very quiet" : DaysSince(GuessedTick) < 2 ? "You have said it aloud. It is very quiet" : "You have said something aloud, and nothing has happened. That can mean anything. It is usually a no";

    private void GiveSign(TruthDef truth)
    {
        _signDue = false;
        TruthTick = TickCount;
        TruthSign = truth.Confirm;
        Record(Importance.Historic, truth.Confirm);
    }
}
