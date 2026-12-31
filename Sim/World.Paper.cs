namespace IsekaiSim;

/// <summary>One page of the town newspaper.</summary>
public sealed class NewsPage
{
    public long Tick { get; init; }
    public List<(string Head, string Text)> Parts { get; } = [];
    /// <summary>What was printed, as numbers, so that the next issues print something else.</summary>
    internal List<int> Used { get; } = [];
    /// <summary>Counted when this page was made: chests opened and quests done so far.</summary>
    internal int Chests, Quests;
    /// <summary>What was said about a monster, for the correction in the next issue.</summary>
    internal string SaidAbout = "";
    internal int SaidFeet;
}

/// <summary>Somebody who has died, with one true sentence about their life.</summary>
internal sealed class Departed
{
    public long Tick;
    public string Name = "", What = "";
    /// <summary>True sentences about them, the best one first.</summary>
    public List<string> Details = [];
    /// <summary>What each of them is about, so that the paper does not say the same about two people.</summary>
    public List<int> Kinds = [];
    /// <summary>Somebody from the guild.</summary>
    public bool Fallen;
    /// <summary>Had things at the inn, and not a house.</summary>
    public bool Guest;
}

/// <summary>
/// The Lantern comes out every ten days. It prints what really happened, a part of what did not, and small notices. It has its own dice
/// and its own memory: whatever stands in it, the world goes on in the same way.
/// </summary>
public sealed partial class World
{
    private readonly List<Departed> _departed = [];
    private string _letters = "", _letterA = "", _letterB = "";
    private int _letterStep, _letterPause, _letterIdA, _letterIdB;
    private readonly List<string> _lettersPrinted = [];

    private void PaperDay()
    {
        if (Town is not { } t || TickCount / Def.TicksPerDay % 10 != 0) return;
        // Its own dice: what the paper prints must never change what happens.
        var dice = new Rng((ulong)TickCount * 31 + 7 + Seed * 0xD6E8FEB86659FD93UL);
        long since = TickCount - 10L * Def.TicksPerDay;
        var before = t.Papers.FirstOrDefault();
        var page = new NewsPage { Tick = TickCount, Chests = ChestsOpened, Quests = t.QuestsDone };
        var recent = t.Papers.Take(5).SelectMany(p => p.Used).ToHashSet();

        /// One of these that has not been printed in the last five issues. If all have, the page goes without.
        string Pick(params string[] ways)
        {
            var fresh = ways.Where(w => !recent.Contains(Mark(w)) && !page.Used.Contains(Mark(w))).ToList();
            if (fresh.Count == 0) return "";
            string way = dice.Pick(fresh);
            page.Used.Add(Mark(way));
            return way;
        }
        string Detail(Departed? d)
        {
            for (int i = 0; d != null && i < d.Details.Count; i++)
                if (!recent.Contains(d.Kinds[i]) && !page.Used.Contains(d.Kinds[i])) { page.Used.Add(d.Kinds[i]); return $" {d.Details[i]}."; }
            return "";
        }
        void Part(string head, string text) { if (text != "") page.Parts.Add((head, text)); }

        Part(Headline(t, since, dice, Pick, recent, page, out string news), news);
        if (_lastFeastTick > since && _lastFeastText != "") Part(FeastDefOf(_lastFeast)?.Name ?? "The feast", $"{_lastFeastText}. {Pick([.. FeastDefOf(_lastFeast)?.After ?? []])}".Trim());

        string Fell(int floor, string by, int i) => floor <= 0 ? "died in our own streets"
            : by == "" ? string.Format(((TickCount / Def.TicksPerDay / 10 + i) % 3) switch { 0 => "was last seen on floor {0}", 1 => "went down to floor {0} and has not been seen since", _ => "has not come back from floor {0}" }, floor)
            : string.Format(((TickCount / Def.TicksPerDay / 10 + i) % 4) switch { 0 => "fell on floor {0} to {1}", 1 => "met {1} on floor {0}", 2 => "did not get past {1} on floor {0}", _ => "stayed on floor {0}, because of {1}" }, floor, A(by.ToLowerInvariant()));
        // The dead, with one true sentence for two of them.
        var fallen = _departed.Where(d => d.Tick > since && d.Fallen).ToList();
        var fell = t.Obituaries.Where(o => o.Tick > since).ToList();
        if (fell.Count > 0)
        {
            // First those of whom there is something to say. A list of twenty names is not read by anybody.
            var order = fell.OrderByDescending(o => fallen.Find(d => d.Name == o.Name)?.Details.Count ?? 0).ToList();
            int full = fell.Count > 4 ? 3 : 4;
            var lines = order.Take(full).Select((o, i) => $"{o.Name}, {o.What}, {Fell(o.Floor, o.By, i)}.{(i < 2 ? Detail(fallen.Find(d => d.Name == o.Name)) : "")}").ToList();
            var others = order.Skip(full).ToList();
            string rest = others.Count == 0 ? "" : others.Count <= 5 ? $" Also {string.Join(", ", others.Take(others.Count - 1).Select(o => o.Name))}{(others.Count > 1 ? " and " : "")}{others[^1].Name}."
                : $" {string.Format(Pick("And {0} more. The names hang at the temple.", "And {0} more. The priest has read all the names aloud.", "And {0} others, for whom there was no room here, and there should have been.", "There were {0} more. We know their names.", "And {0} more in ten days. The guild has asked for a second list.", "The other {0} names are on the board, beside the new quests.") is { Length: > 0 } more ? more : "And {0} more.", Number(others.Count))}";
            Part(fell.Count > 1 ? "They did not come home" : "Did not come home", string.Join(" ", lines) + rest);
        }
        t.Obituaries.RemoveAll(o => o.Tick <= since);
        var buried = _departed.Where(d => d.Tick > since && !d.Fallen).ToList();
        if (buried.Count > 0) Part("From our streets", string.Join(" ", buried.Take(3).Select(d => $"{d.Name}, {d.What}.{Detail(d)}")) + (buried.Count > 3 ? $" And {Number(buried.Count - 3)} more." : ""));

        // Every story grows on its way through the inn.
        var known = Creatures.Where(c => c.Alive && c.Person == null && c.VictimsOfGuild > 0).OrderByDescending(c => c.VictimsOfGuild).FirstOrDefault();
        if (known != null) Gossip(known, 0.8); // printed words weigh more than spoken ones
        string word = WordOfMouth(dice) is { } said && !recent.Contains(Mark(said)) ? said : "";
        if (known != null && (word == "" || dice.Chance(0.6))) Part("Heard at the inn", InnTale(known, before, page, dice, Pick));
        else if (word != "") { page.Used.Add(Mark(word)); Part("People say", word); }

        Part("Market and weather", $"{MarketLine(t, dice, Pick)} {WeatherLine(t, Pick)}".Trim());
        if (TempleColumn(since, dice) is { } temple) Part("From the temple", temple);
        if (LettersPage(t, dice) is { } letter) page.Parts.Add(letter);
        Part("Small notices", string.Join("\n", Notices(t, since, before, dice, recent, page)));

        t.Papers.Insert(0, page);
        if (t.Papers.Count > 24) t.Papers.RemoveAt(24);
        _departed.RemoveAll(d => d.Tick <= TickCount - 20L * Def.TicksPerDay);
        _events.RemoveAll(e => e.Tick <= TickCount - 20L * Def.TicksPerDay);
    }

    private string Headline(Town t, long since, Rng dice, Func<string[], string> pick, HashSet<int> recent, NewsPage page, out string news)
    {
        var events = new List<ChronicleEntry>();
        for (int i = Chronicle.Count - 1; i >= 0 && Chronicle[i].Tick > since; i--) events.Add(Chronicle[i]);
        // The town only hears about what has to do with it.
        static int Plain(string text) => Mark(new string(text.Where(x => !char.IsDigit(x)).ToArray()));
        var heard = events.Where(e => e.Importance >= Importance.Major && !recent.Contains(Plain(e.Text)) && e.Text != _lastFeastText && !e.Text.Contains("Not a word of it is true") && !OnlyWeKnow(e.Text) && (e.Text.Contains(t.Name) || e.Text.Contains("returned") || e.Text.Contains("The System speaks") || e.Text.Contains("in the whole world") || e.Text.Contains("quest") || t.Obituaries.Exists(o => e.Text.Contains(o.Name)))).OrderByDescending(e => e.Importance).ToList();
        if (heard.Count > 0)
        {
            // Bounties are paid every week, and the living are more interesting than the levels of the dead.
            string text = heard.Find(e => e.Importance == heard[0].Importance && !e.Text.Contains("quest: Bounty")) is { Tick: > 0 } better ? better.Text : heard[0].Text;
            page.Used.Add(Plain(text));
            if (text.IndexOf(" has completed a quest: Bounty: ", StringComparison.Ordinal) is > 0 and var at)
                text = string.Format(pick(["{0} has come home and put a bag on the table of the guild. The bounty on {1} is paid", "{0} has brought back what was left of {1}. The guild has paid, and has asked for a bag next time", "The notice about {1} has been taken down. {0} has seen to it"]) is { Length: > 0 } way ? way : "{0} has earned the bounty on {1}", text[..at], text[(at + 32)..].Split(',')[0]);
            else if (text.LastIndexOf(" at level ", StringComparison.Ordinal) is > 0 and var level) text = text[..level];
            news = text + ".";
            string head = pick(["Word of the week", $"All of {t.Name} talks about it", "We were told", "It is official", "From a good source", "What everybody knows already", "It has been confirmed", "This happened"]);
            return head == "" ? "Word of the week" : head;
        }
        news = pick(["Nothing happened. The mayor calls it a success.", "The well has been cleaned. It was time.", "Two people disagreed about a fence. The fence is well.", "A cart stood in the main street for a whole afternoon, and then it did not.",
            "The editor has walked through all the streets and has found nothing to report. The shoes are ready for the smith.", "Somebody has painted a door blue. We will keep an eye on it.", "The bell rang once on Tuesday. It was the wind. We print this because people have asked.",
            "There was a noise from below on two evenings. It has stopped, and now people are worried.", "A sack fell from a roof and hit nobody. We asked for the reason and were told: gravity.", "The guild has held a meeting about the length of its meetings. It lasted until dark.",
            "Everybody who went down came up again, or is still on the way. We would like to have more weeks like this one.", "Rain was expected and came. Rarely has this paper been so right.", "A stranger was seen on the square. It was the smith, without the apron.", "It was so quiet that the inn could hear its own sign."]);
        if (news == "") news = "Nothing worth paper has happened. Here it is anyway.";
        string quiet = pick(["A quiet week", "Nothing new", "All is well, as far as we know", "No news", "The week in short"]);
        return quiet == "" ? "A quiet week" : quiet;
    }

    private string InnTale(Creature known, NewsPage? before, NewsPage page, Rng dice, Func<string[], string> pick)
    {
        // What stood in the last issue has to be put right now and then.
        if (before is { SaidFeet: > 0 } && before.SaidAbout == known.Name && dice.Chance(0.5))
        {
            string fix = pick(["Correction: we wrote that {0} is {1} metres tall. A survivor points out that it was lying down.", "Correction: {0} is not {1} metres tall, as we wrote, but {2}. The ruler has been found. The one who held it has not.", "Correction: in the last issue we made {0} {1} metres tall. The guild asks us not to help it."]);
            if (fix != "") return string.Format(fix, known.Name, Number(before.SaidFeet), Number(before.SaidFeet + dice.Between(1, 3)));
        }
        int said = known.VictimsOfGuild * dice.Between(2, 5), feet = dice.Between(3, 9), floor = FloorNumber(FloorOf(known.Y));
        string way = pick(["The {3} on floor {4} is said to have eaten {1} people. A guest swears that it was {2} metres tall.", "\"I looked it in the eyes,\" says a survivor about {0}. \"All {2} of them.\"", "{0} can walk through walls, says somebody who left through one.",
            "{0} is said to know the names of all members of the guild. It says them slowly.", "Two guests have seen {0} on the same evening, on two different floors. They have not talked to each other since.", "If you meet {0}, stand still, says the smith. If you meet {0}, run, says the innkeeper, who has met more people who came back.",
            "{0} is said to sleep with its eyes open. Others say that it does not sleep. Nobody has asked it twice.", "Somebody has shaken hands with {0}, and would like to have the hand back.", "A guest has shown us with both arms how large {0} is, and has knocked over {2} mugs.",
            "It is said that {0} on floor {4} does not eat healers. The healers do not want to be the first to rely on that.", "\"It was only {5},\" says somebody about {0}, from under a very large bandage.", "They say that {0} keeps the boots. All {1} of them, in pairs.", "{0} is said to be afraid of umbrellas. There is only one in town, and everybody wants to borrow it now.", "The youngest at the inn asked what {0} eats. It was the first time that nobody had a story ready.", "They say that one can hear {0} through three walls, and that at the fourth it gets quiet, and that this is worse."]);
        if (way == "") return "";
        if (way.Contains("metres")) (page.SaidAbout, page.SaidFeet) = (known.Name, feet);
        return string.Format(way, known.Name, Number(Math.Max(4, said)), Number(feet), known.Species.Name.ToLowerInvariant(), floor, A(known.Species.Name.ToLowerInvariant()));
    }

    private string MarketLine(Town t, Rng dice, Func<string[], string> pick)
    {
        string trade = pick(t.Prosperity > 1.3
            ? ["Trade is good, and the inn is loud.", "Everybody has money, and it shows on the hats.", "The merchant has whistled twice.", "Business is so good that there is a queue for the queue.", "The stalls were empty by noon, and so were the pockets.", "A stranger asked for a discount and was given a chair.", "Gold is said to be going round. We have seen some of it.", "A chair was sold twice on the same day. Both owners are sitting on it.", "The merchant has bought a second ledger. The first one asked for it.", "Onions have become a matter of taste. Until now they were a matter of money.", "Two traders from the south have come for a day and have asked about houses.", "Everything was sold, also the tablecloth.", "The cash box of the market no longer closes. Everybody has been to look at it."]
            : t.Prosperity > 0.7
            ? ["Trade goes its way.", "The market was as full as usual, and so was the merchant.", "Prices are where they were. Somebody has checked.", "Much was looked at, and some of it was bought.", "The scales on the market have been tested. They agree with the merchant.", "A quiet market. Onions were steady.", "Buyers and sellers were about the same people."]
            : ["The market was half empty again.", "On the market the pigeons have been counted. There were more of them than buyers.", "Two stalls stayed closed. The third one sold a chair, its own.", "Business is slow. The merchant has begun to be friendly.", "One hears coins fall again, because it is so quiet.", "A buyer was seen on the market, and was looking for the way out.", "Everything is cheap, and nobody finds that cheap."]);
        var scarce = Content.Materials.Where(m => t.PriceFactor(m.Id) > 1.7 && t.Known.Count > 0).Select(m => m.Name.ToLowerInvariant()).ToList();
        var plenty = Content.Materials.Where(m => t.PriceFactor(m.Id) < 0.55 && t.Stock.GetValueOrDefault(m.Id) > 10).Select(m => m.Name.ToLowerInvariant()).ToList();
        string more = "";
        if (scarce.Count > 0 && (plenty.Count == 0 || dice.Chance(0.6)))
        {
            string one = dice.Pick(scarce), other = dice.Pick(scarce);
            more = pick(["The smith pays well for {0}.", "Wanted: {0}. Paid for at once, and without a joke about it.", "{0} is hard to get, and those who have it have it under the bed.", "For {0} one can ask almost anything at the moment.", "There is no {0} left. The merchant points at the empty place on the shelf as if it were a grave."]);
            more = string.Format(more, one != other && more.StartsWith("The smith") ? $"{one} and {other}" : one).Capital();
        }
        else if (plenty.Count > 0)
            more = string.Format(pick(["There is too much {0}. The merchant uses it to keep the door open.", "Nobody needs any more {0}. We were asked to print this twice.", "{0} is cheaper than the sack it comes in.", "Whoever buys anything gets {0} along with it, wanted or not."]), dice.Pick(plenty)).Capital();
        return $"{trade} {more}".Trim();
    }

    private string WeatherLine(Town t, Func<string[], string> pick)
    {
        if (WaveStrength > 0 && WaveReach <= FirstDungeonFloor + 1) { string hum = pick(["Weather: clear above, humming below.", "The weathercock points down.", "Fog, but only over the stairs, and it leans."]); if (hum != "") return hum; }
        return pick((int)((TickCount - Def.TicksPerDay) / Def.TicksPerDay % Def.DaysPerYear * 4 / Def.DaysPerYear) switch // of the days before
        {
            0 => ["Rain, then sun, then an apology of both.", "The first flowers are out. The second ones are waiting to see how it goes for them.", "Mild. The coats are being carried.", "Wind from the west, and with it a hat. It may be fetched.", "Mud on all streets, evenly.", "It smells of earth, and near the stairs of something else.", "April weather, says the priest. Nobody knows what April is."],
            1 => ["Hot. The dogs have taken over the shade.", "No clouds. The farmers look up as if somebody owed them something.", "Thunder on two evenings, and one of them was the weather.", "Warm nights. Everybody sleeps with the window open and one eye too.", "So dry that the well echoes.", "Sun. The guards at the stairs report cool air from below and do not wish to be relieved.", "Long evenings. The bench on the square is booked until autumn."],
            2 => ["Fog in the mornings. Two people have greeted the same tree.", "The leaves are falling. The carpenter does not sweep, out of principle.", "Storm from the north. A roof has changed its street.", "Clear and cold. One can see the mountains, and they can see us.", "Rain. The gutters are talking.", "The geese have gone. They did not look back.", "Apples, wind and an early dusk."],
            _ => ["Snow. The town is quiet and finds its own footprints.", "Frost. The pump speaks only when it is spoken to.", "It snows sideways. The northern walls of the houses are free of charge now.", "Cold. Only around the stairs the snow does not stay.", "Ice on the water. It holds one child, but not two.", "Grey, with a brighter hour that everybody missed.", "Short days. The lamplighter puts out what was lit a moment ago."],
        });
    }

    // ---- Letters ----

    /// <summary>Letters that answer each other over several issues. "A" and "B" are two people of the town, everything else signs as it stands.</summary>
    private static readonly (string Id, (string By, string Text)[] Letters)[] LetterCases =
    [
        ("lantern", [("A", "The lantern in front of my bedroom burns all night. I have asked for it to be put somewhere else. I was told that it is there so that one can see. I do not want to see. I want to sleep."),
            ("B", "To the reader who cannot sleep: it was I who asked for the lantern, because of the thing that stands there when it is dark."),
            ("A", "What thing?"), ("B", "That one."), ("The editor", "Both readers have asked us to print that the lantern may stay.")]),
        ("slime", [("A", "The sign at the well says that animals must be kept on a rope. I have a slime. Is that an animal? Please answer soon, the rope is getting shorter."),
            ("B", "A slime is not an animal. It is a liquid with plans."),
            ("A", "Thank you. I have put it in a jug. It seems to like the jug. It has eaten the lid."),
            ("A", "This is to say that the jug is gone too. I am not looking for it any more. The kitchen has never been so clean.")]),
        ("rooster", [("A", "The rooster of my neighbour crows at four. I ask my neighbour, who knows who is meant, to have a word with it."),
            ("B", "I know who is meant. It is not my rooster. I have thought all the time that it was yours."),
            ("A", "Then whose is it?"), ("B", "We have sat up together and waited. At four it crowed, and there was no rooster. We have agreed to sleep more deeply.")]),
        ("bench", [("A", "Somebody sits on my bench. It has stood in front of my house for years, so it is mine."),
            ("B", "A bench belongs to whoever sits on it. I have been sitting on it since the snow melted, and I can recommend it."),
            ("A", "I have now sat down beside the reader who wrote last time. It is true that one sees more from the left side."),
            ("A", "Who has taken the bench? There are two of us now.")]),
        ("first step", [("A", "One of my children says that the first step of the stairs belongs to the town. The other one says that it belongs to the dungeon. Could the paper decide this before dinner?"),
            ("A guard", "From the gate: the first step is ours. The second one is being discussed. From the third one on, take a bandage."),
            ("A", "Thank you. Now they want to know who sweeps the second one."), ("A guard", "It is always swept. We have never asked by whom.")]),
        ("button", [("A", "There was a button in my soup at the inn. I do not complain. I only want to know whether there will be more. I need four."),
            ("The kitchen of the inn", "There are no buttons in our soup. If there was one, it was fresh."),
            ("A", "I have all four now. The coat is very warm, and I thank the kitchen."), ("The kitchen of the inn", "The kitchen would like to have its coat back.")]),
        ("noise", [("Somebody from floor two", "Dear people above. You are very loud. We would be grateful for some quiet between midnight and four."),
            ("A", "This paper should not print letters from down there. Next they will want a page of their own."),
            ("Somebody from floor two", "Dear people above. We thank you for the quiet. We would like to have a page of our own. We enclose a recipe."),
            ("A", "I have to say that the recipe was good. Which mushrooms are meant by \"the slow ones\"?")]),
        ("statue", [("A", "The nose of the statue on the square is wrong. I have asked people who knew the hero. It was larger."),
            ("B", "The nose is right. It is the rest that is too large."),
            ("A", "I have measured the nose with a loaf of bread. I will bring the loaf to the office of the paper as evidence."),
            ("The editor", "The evidence was still warm. We regret that we can no longer decide this question.")]),
        ("number", [("A", "On Counting Day I was number twelve. The year before I was number forty. What have I done?"),
            ("B", "Nothing. I have been number thirteen for years. One gets used to the view."),
            ("A", "Next year I will stand somewhere else in the line."), ("B", "Then who will be number twelve? One cannot leave it empty. Things move in.")]),
        ("glove", [("The finder", "To the person who lost a glove at the well: I have it. It is a left one. I would like to get to know the right one."),
            ("Two hands", "To the finder: the glove is not mine. But I was at the well too, and I have two hands."),
            ("The finder", "To two hands: on the square, on market day, at noon. I will be holding the glove."),
            ("A reader", "It was my glove. I stood behind the two of you the whole time. Keep it.")]),
        ("bread", [("A", "The bread is getting smaller. I have drawn a line around it on the table, every week. I have enough lines now."),
            ("B", "The bread is not getting smaller. The table of the reader is getting larger. I made it, and the wood is still alive."),
            ("A", "I have measured the table. I take back everything about the bread. What do I do about the table?"), ("B", "Water it less.")]),
        ("prayer", [("A", "The prayer has four words. When I say it, there is always a fifth one at the end. It is not mine."),
            ("B", "What does it say?"), ("A", "It says yes."), ("The editor", "The temple has asked us to say that there is no reason to worry, and has ordered more chairs.")]),
    ];

    private bool CanBegin(Town t, string letters) => letters switch
    {
        "slime" => t.Known.ContainsKey("slime"), "rooster" => t.Animals.Exists(a => a.Kind == "chicken"), "statue" => t.Things.Exists(o => o.Kind == "statue_hero"), "number" => FeastsHeld.GetValueOrDefault("counting_day") > 1,
        "noise" => t.DeepestKnown >= 2, "lantern" => t.Things.Exists(o => o.Kind == "lantern"), "first step" => t.Folk.Exists(c => c.Person!.Job == "guard"), _ => true,
    };

    private (string Head, string Text)? LettersPage(Town t, Rng dice)
    {
        if (_letters == "")
        {
            if (--_letterPause > 0) return null;
            if (_letterPause < 0 && _lettersPrinted.Count == 0 && TickCount < 25L * Def.TicksPerDay) return null;
            var open = LetterCases.Where(k => !_lettersPrinted.Contains(k.Id) && CanBegin(t, k.Id)).ToList();
            var writers = t.Folk.Where(c => c.Alive && c.Adult && !c.Person!.Leaves && c.Person.Job != "guard").ToList();
            if (open.Count == 0 && _lettersPrinted.Count >= 6) { _lettersPrinted.RemoveRange(0, 4); return null; }
            if (open.Count == 0 || writers.Count < 4) return null;
            var a = dice.Pick(writers);
            var b = dice.Pick(writers.Where(c => c != a && c.Person!.Home != a.Person!.Home).DefaultIfEmpty(writers.First(c => c != a)).ToList());
            (_letters, _letterStep, _letterA, _letterIdA, _letterB, _letterIdB) = (dice.Pick(open).Id, 0, a.Name, a.Id, b.Name, b.Id);
        }
        var letters = Array.Find(LetterCases, k => k.Id == _letters).Letters;
        if (letters == null || _letterStep >= letters.Length) { _letters = ""; return null; }
        var (by, text) = letters[_letterStep++];
        // It can happen that one of them does not write any more.
        int id = by == "A" ? _letterIdA : by == "B" ? _letterIdB : 0;
        bool silent = id != 0 && FindCreature(id) is not { Alive: true };
        string name = by == "A" ? _letterA : by == "B" ? _letterB : by;
        if (silent)
        {
            string other = by == "A" ? _letterB : _letterA;
            bool dead = _departed.Exists(d => d.Name == name) || t.Graves.Exists(g => g.Who == id);
            text = dead ? $"The next letter of {name} was expected this week, and will not come. {other} has asked us to leave an empty line here.\n" : $"{name} has moved away and leaves the last word to {other}. {other} does not want it like this.";
            name = "The editor";
            _letterStep = letters.Length;
        }
        if (_letterStep >= letters.Length) { _lettersPrinted.Add(_letters); _letters = ""; _letterPause = dice.Between(2, 5); }
        return ("Letters to the Lantern", $"\"{text.TrimEnd('\n')}\" {name}".Replace($"\"The next letter", "The next letter").Replace("an empty line here.\" The editor", "an empty line here.").Replace($"\"{name} has moved", $"{name} has moved").Replace("like this.\" The editor", "like this."));
    }

    // ---- One true sentence ----

    /// <summary>Written down in the hour of death, because the living forget and the dead are let go.</summary>
    private void WriteObituary(Town t, Creature c, bool fallen)
    {
        var (p, dice) = (c.Person!, DiceFor(c.Id, 30));
        _lives.TryGetValue(c.Id, out var n);
        // The kind is what the sentence is about, so that the paper does not say the same about two people.
        var found = new List<(double Weight, string Text, string Kind)>();
        void Add(double weight, bool when, string text, string kind = "") { if (when) found.Add((weight, text, kind != "" ? kind : text)); }
        string mate = p.Spouse is { } s ? First(s) : "", job = p.Job.Replace('_', ' ');
        int years = n != null && n.JobSeen == p.Job ? YearsSince(n.JobSince) : 0;
        // What anybody can leave behind.
        Add(3, mate != "", $"Leaves behind {mate}, and a coat that {mate} is wearing now", "mate");
        Add(2, n is { Friend: not 0, QuarrelSince: 0 } && DaysSince(n.FriendSince) > Def.DaysPerYear, $"Was the friend of {n?.FriendName} for {Years(n == null ? 1 : Math.Max(1, YearsSince(n.FriendSince)))}. {First(n?.FriendName ?? "")} has asked for this line", "friend");
        Add(4, n is { Friend: not 0, QuarrelSince: > 0 }, $"Had not talked to {n?.FriendName} for a while. {First(n?.FriendName ?? "")} was the first to ask when the funeral is", "quarrel");
        Add(5, n is { Love: not 0 }, $"The wedding with {n?.LoveName} was planned for this season", "love");
        Add(5, n is { Known.Length: > 0 } && !n.Known.StartsWith("whose name"), $"In town they said: {First(c)}, {n?.Known}. Now somebody else has to be", "known");
        if (fallen)
        {
            Add(4, p.Trips == 0, "It was the first trip");
            Add(3, p.Trips == 1, "Had come home once, and had said that it was not so bad");
            Add(2, p.Trips >= 10, $"Had come home {p.Trips} times. One gets used to it", "trips");
            Add(4, c.MotherId >= 0 && c.MotherName != "", c.LifeLog.Count > 0 && c.LifeLog[0].Text.StartsWith("Born", StringComparison.Ordinal) ? "Was born here, and played on these stairs as a child" : "Grew up here, and played on these stairs as a child");
            Add(5, p.Carried > 0, $"Had carried {(p.Carried == 1 ? "one of the dead" : $"{Number(p.Carried)} of the dead")} home, and never talked about it", "carried");
            var prey = c.KillsBySpecies.OrderByDescending(k => k.Value).ThenBy(k => k.Key, StringComparer.Ordinal).FirstOrDefault();
            if (prey.Value >= 15 && Content.Species.Find(x => x.Id == prey.Key) is { } sort) Add(1.5, true, $"Had killed {prey.Value} {Many(sort)}, and was a little afraid of them to the end", "prey");
            var meal = p.Meals.OrderByDescending(k => k.Value).ThenBy(k => k.Key, StringComparer.Ordinal).FirstOrDefault();
            Add(2, meal.Value >= 4, $"Had eaten {meal.Key?.Replace('_', ' ')} at the inn {Number(meal.Value)} times, and always asked for bread with it", "meal");
            Add(2.5, c.Kills >= 40, $"Had won {c.Kills} fights, and has lost one", "fights");
            Add(3, p.QuestsDone >= 4, $"Had done {Number(p.QuestsDone)} quests, and had filled in all the forms", "quests");
            Add(2, c.Memories.Exists(m => m.Cause == Cause.Comrade && m.Feeling >= Trust), $"Had gone down with {c.Memories.Find(m => m.Cause == Cause.Comrade && m.Feeling >= Trust)?.Name} again and again", "comrade");
            Add(4, _lives.OrderBy(l => l.Key).FirstOrDefault(l => l.Value.Guest == c.Id).Key is > 0 and var who && FindCreature(who) is not null, $"{FindCreature(_lives.OrderBy(l => l.Key).FirstOrDefault(l => l.Value.Guest == c.Id).Key)?.Name} from our town has asked for this line", "guest");
            Add(4, p.Lie, "Had once come home alone, with a great story. It will not be told again");
            Add(2.5, YearsOld(c) >= 120, $"Was {YearsOld(c)} years old, and had plans for longer", "age");
            Add(1.5, c.Items.Find(i => i.Name != "") is not null && !InTown(c), $"{c.Items.Find(i => i.Name != "")?.Name}, known to many, is still down there", "item");
            Add(2, p.Gold < 4, "Left behind three buttons and a bill at the inn, which has been torn up");
            Add(2, p.Gold > 250, $"Had saved {p.Gold:0} gold, and told everybody that it was for later", "saved");
            Add(3, c.Contract is not null, "Had made a contract with a spirit. It was seen at the stairs, and then it was not");
            Add(3, t.Pawns.Exists(x => x.Owner == c.Id), $"A skill of {First(c)} still lies in the pawnshop. The price has been lowered", "pawn");
            Add(2, c.PeopleSaved > 0, $"Had saved {(c.PeopleSaved == 1 ? "somebody" : $"{Number(c.PeopleSaved)} others")} down there", "saver");
            Add(1.5, c.Personality.Sociability < 0.2, "Always sat at the table for one");
            Add(1.5, c.Personality.Bravery < 0.2 && p.Trips > 2, "Was afraid every time, and went every time");
            Add(1.5, c.Personality.Curiosity > 0.85, "Wanted to know what is behind the next corner. Now one of them does");
            Add(1.5, c.Personality.Sociability > 0.85, "Knew everybody at the inn by name, and the names of their dogs");
            Add(1, true, p.Motive switch
            {
                "gold" => "Had come here for gold, and had found some",
                "fame" => "Had come here to become famous. This line is what we can do",
                "curiosity" => "Had come here out of curiosity",
                "revenge" => "Had come here to take revenge, and had not told us on whom",
                "family debts" => "Had come here because of debts in the family. The guild has sent what was there",
                "a promise" => "Had come here because of a promise. It counts as kept",
                "to belong somewhere" => "Had come here to belong somewhere, and did",
                _ => "Had come here because there was no better idea. There were better ones since then, it is said",
            });
        }
        else
        {
            var here = c.MotherId >= 0 && n is { First: false } && c.LifeLog.Count > 0 && c.LifeLog[0].Text.StartsWith("Born", StringComparison.Ordinal);
            Add(3, n is { First: true }, $"Had been here since the first day of {t.Name}");
            Add(2, here, "Was born here, and has never been further away than the river");
            Add(3, n is { Dishes: > 0 }, $"Had invented {(n?.Dishes == 1 ? "one dish" : $"{Number(n?.Dishes ?? 0)} dishes")}. One of them will stay", "dishes");
            Add(5, n is { WaitsFor.Length: > 0 }, $"Had waited at the stairs for {n?.WaitsFor} every evening. The chair has been left there", "waited");
            Add(2.5, c.Children > 2, $"{Number(c.Children).Capital()} children, and all of them have the same laugh", "children");
            Add(2, n is { Storms: > 0 }, "Had stood behind the door with a bread knife when the monsters came, like all of us");
            Add(2.5, years >= 2 && job is not ("elder" or "villager" or "child"), $"Was {A(job)} for {Years(years)}, and the town was used to it", "job");
            Add(3, n is { HeroName.Length: > 0 } && !c.Adult, $"Wanted to be like {n?.HeroName}");
            Add(0.4, c.Adult, "There were more people at the grave than chairs");
            Add(2, YearsOld(c) >= 60, $"{YearsOld(c)} years are a good number, and this one was counted to the end", "age");
            Add(2, p.Home is { Kind: "house" } roof && DaysSince(roof.Built) > 3 * Def.DaysPerYear, $"Had lived in the same house for years. The light in the kitchen is off now", "house");
            Add(0.4, c.Adult && YearsOld(c) > 50, "Had an answer ready for every question, and it was mostly \"wait and see\"");
        }
        var gone = new Departed { Tick = TickCount, Name = c.FullName, Fallen = fallen, Guest = p.Home == null, What = c.Adult ? $"{(job == "" ? "member of the guild" : job)}, {YearsOld(c)} years old" : $"{YearsOld(c)} years old" };
        while (found.Count > 0 && gone.Details.Count < 6)
        {
            double roll = dice.NextDouble() * found.Sum(f => f.Weight);
            var one = found[^1];
            foreach (var f in found) if ((roll -= f.Weight) < 0) { one = f; break; }
            found.Remove(one);
            gone.Details.Add(one.Text);
            gone.Kinds.Add(Mark(one.Kind));
        }
        _departed.Add(gone);
        if (_departed.Count > 80) _departed.RemoveAt(0);
    }
}
