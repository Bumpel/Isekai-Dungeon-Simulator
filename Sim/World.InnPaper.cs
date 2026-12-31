namespace IsekaiSim;

/// <summary>What the paper prints about school trips, maps, bets and schools. Called from Notices, with its dice.</summary>
public sealed partial class World
{
    /// <summary>For each sentence with several ways to say it: which one was used last.</summary>
    private readonly Dictionary<int, int> _lastWay = [];

    /// <summary>One of several ways to say it, and never the same one twice in a row. Does not touch the dice of the world.</summary>
    private string Vary(string[] ways, [System.Runtime.CompilerServices.CallerLineNumber] int line = 0, [System.Runtime.CompilerServices.CallerFilePath] string file = "")
    {
        int key = Mark(Path.GetFileName(file.Replace('\\', '/'))) * 31 + line, step = 1 + DiceFor(line, 41).Next(Math.Max(1, ways.Length - 1));
        int way = _lastWay.TryGetValue(key, out int last) ? (last + step) % ways.Length : step % ways.Length;
        _lastWay[key] = way;
        return ways[way];
    }

    private delegate void Ad(double weight, bool when, string text, params object[] about);

    private void MoreNotices(Town t, Func<string, TownEvent?> lately, Ad add)
    {
        TripNotices(t, lately, add);
        if (Maps.Find(m => m.Kind == MapKind.Drawn && DaysSince(m.Drawn) < 12) is { } fresh) add(1.6, true, "New at the market: a map of floor {0}, drawn by {1} this week. It is still damp in one corner, and so was the corner.", fresh.Floor, fresh.MakerName);
        if (Maps.Find(m => DaysSince(m.Drawn) > 60) is { } old) add(1.6, true, "Map of floor {0} for sale, from year {1}. We can say with certainty that it once was right.", old.Floor, old.Drawn / Def.TicksPerDay / Def.DaysPerYear + 1);
        if (Maps.Find(m => m.Kind == MapKind.Forged && m.Floor > t.DeepestKnown) is { } brave) add(3, true, "Only here: a map of floor {0}, by {1}. Ask us how. {1} asks you not to.", brave.Floor, brave.MakerName);
        if (Wagers.FindLast(w => w.Open && w.Stakes.Count >= 3) is { } bet) add(3, true, "At the betting table: {0}. {1} The innkeeper does not give advice, and smiles in both directions.", bet.Title, bet.Question);
        if (lately("cheat") is { } cheat) add(8, true, "The inn reminds all guests: luck is to be left alone. This is about {0}, and about {1}.", cheat.C, cheat.A);
        if (Dojos.FindLast(s => s.Lost == 0 && s.Living > 0) is { } school) add(1.8, true, "Pupils wanted for {0}. It looks like {1}, but it is not. Sweeping included.", ArtName(school), school.Skill.Name);
        if (Dojos.Find(s => s.Lost > 0 && s.Notebook) is { } gone) add(1.8, true, "Whoever finds a notebook with the name {0} in it: please do not try page four at home.", gone.Founder);
        if (Dojos.Find(s => s.Lost == 0 && s.Enemy > 0 && SchoolOf(s.Enemy) is { Lost: 0 }) is { } proud) add(2, true, "There is only one {0}. {1} is something else. We say this without anger, and in public.", proud.Name, ArtName(SchoolOf(proud.Enemy)!).Capital());
        if (lately("forger") is { } artist) add(6, true, "{0} does not draw maps any more, and offers landscapes. They are the same landscapes.", artist.A);
    }

    private void TripNotices(Town t, Func<string, TownEvent?> lately, Ad add)
    {
        if (lately("school trip") is { } trip)
        {
            add(4, true, "After the trip to floor one: found, seven gloves. We had not expected an odd number of gloves to be the smallest of our questions. {0}.", trip.A);
            add(4, trip.B != "", "The parents of {0} ask {1} to explain where one can buy the moss, since the old one is \"not the real one\".", First(trip.B), First(trip.A));
            add(4, trip.C != "", "{0} is asked to give back the lunch box from the school trip. It was {1}'s. Everything else may be kept.", trip.C, First(trip.B));
        }
        if (lately("teacher hurt") is { } brave) add(6, true, "For {0}, from the class: thank you. We have bought a new stick. We have tried it out. It is good.", brave.A);
        if (Missed is { } lost)
        {
            add(20, true, "Whoever goes down these days is asked to call for {0}, not too loud, and to wait for an answer.", First(lost.Who));
            add(12, true, "The baker leaves a bag at the stairs every morning. It is for {0}. Please do not count what is in it.", First(lost.Who));
        }
        if (lately("child found") is { } found) { add(8, true, "{0} is at home. The family thanks everybody who has called, and asks for a little quiet now.", First(found.A)); add(8, found.C != "", "To {0} on floor one, if somebody reads this to you: there is a plate for you at the stairs. It is meant.", found.B); }
        if (lately("child gone") is { } gone) add(20, true, "The lamp at the stairs is for {0}. It may be filled by anybody. It may not be put out.", First(gone.A));
        if (lately("child returned") is { } grown) add(12, true, "{0} has come back and is learning to use a door handle again. Please do not clap.", First(grown.A));
    }
}
