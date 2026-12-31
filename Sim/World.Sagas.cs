using System.Text;

namespace IsekaiSim;

public sealed class SagaEntry
{
    public long Tick { get; init; }
    public string Text { get; init; } = "";
    public double Weight { get; init; }
    /// <summary>Set if the hero has killed somebody: the name, and whether it was one of the people.</summary>
    public string Victim { get; init; } = "";
    public bool Person { get; init; }
}

/// <summary>One story of this world with a hero, a beginning and an end.</summary>
public sealed class Saga
{
    public required int Id { get; init; }
    public required int HeroId { get; init; }
    public string Hero { get; internal set; } = "";
    public string Kind { get; internal set; } = "";
    public string SpeciesId { get; internal set; } = "";
    public bool Person { get; internal set; }
    public string Title { get; internal set; } = "";
    public string Opening { get; internal set; } = "";
    public long Since { get; init; }
    public long Last { get; internal set; }
    public bool Open { get; internal set; } = true;
    public double Weight { get; internal set; }
    /// <summary>How it ended. Empty while it goes on.</summary>
    public string Ending { get; internal set; } = "";
    public string Afterwards { get; internal set; } = "";
    /// <summary>Closed, but not told to the end: it goes on when something happens.</summary>
    public bool Resting { get; internal set; }
    public List<SagaEntry> Entries { get; } = [];
    public int Floor { get; internal set; }
    public int People => Entries.Count(e => e.Person);
}

/// <summary>
/// The world notices its own stories. Whoever has done or suffered enough gets a thread of their own, every later event with them is
/// woven into it, and when it ends it is told once more, from the beginning.
/// </summary>
public sealed partial class World
{
    public List<Saga> Sagas { get; } = [];
    private int _nextSaga = 1;
    /// <summary>How much has already happened around somebody who has no saga yet.</summary>
    private readonly Dictionary<int, double> _promise = [];
    private const int MostOpen = 10, MostTold = 120;
    private const double OpensAt = 11;

    public Saga? SagaOf(int creature) => Sagas.FindLast(s => s.HeroId == creature);
    private Saga? OpenSaga(Creature c) { foreach (var s in Sagas) if (s.Open && s.HeroId == c.Id) return s; return null; }

    /// <summary>Called for every entry of the chronicle.</summary>
    private void Weave(Importance importance, string text, Creature? c)
    {
        if (c == null || c.Species.Untouchable && !c.Species.Reborn || c.Person is { Resident: true } || importance == Importance.Minor) return;
        double weight = Telling(text, importance);
        if (weight <= 0) return;
        if (OpenSaga(c) is { } saga)
        {
            if (saga.Entries.Count > 0 && saga.Entries[^1].Text == text) return;
            // What happens to it every month is no part of the story. Twice is a habit, and a habit is told once.
            string pattern = PatternOf(Shorten(text, c));
            int before = saga.Entries.Count(e => e.Victim == "" && Alike(PatternOf(e.Text), pattern));
            if (before >= (_aboutRule ? 1 : weight >= 9 ? 3 : 2)) { saga.Last = TickCount; return; }
            Add(saga, new SagaEntry { Tick = TickCount, Text = Shorten(text, c), Weight = before > 0 ? weight * 0.6 : weight });
            foreach (string last in Endings)
                if (text.Contains(last))
                {
                    // This is where a story stops, even if somebody is still alive in it.
                    saga.Entries.RemoveAt(saga.Entries.Count - 1);
                    Finish(saga, Shorten(text, c));
                    break;
                }
            return;
        }
        double sum = _promise[c.Id] = _promise.GetValueOrDefault(c.Id) + weight;
        if (sum >= OpensAt && c.Notable && c.Alive) Begin(c);
    }

    /// <summary>How much an event is worth in a story. Shopping, bounties and small change are worth nothing.</summary>
    private static double Telling(string text, Importance importance)
    {
        foreach (string dull in Dull) if (text.Contains(dull)) return 0;
        double weight = importance switch { Importance.Historic => 9, Importance.Major => 5, _ => 1.5 };
        foreach (string dear in Dear) if (text.Contains(dear)) weight += 4;
        return weight;
    }

    private static readonly string[] Dull =
    [
        " was killed by ", " died of ", "The guild offers ", " has fallen. Floor ", ". The name is worth remembering", " earned the title ", " from a corpse", " in a chest", " picked up ", " bought ", " has completed a quest: ", " remains keeper", "has been promoted to rank",
        " is the first ", " has tamed ", "The story of ", "listens to ", " carries a ", "Every floor but the last",  " mutated: ", " has returned from floor ", " merged skills into ", " leads ", " advanced ", " gained ", " had cast it there before", " received ", " learned ",
    ];
    private static readonly string[] Endings = ["it remembers being alive", "have locked it behind a seal", "has made a fortune and retires"];

    private void Finish(Saga s, string text)
    {
        (s.Open, s.Resting, s.Ending, s.Afterwards) = (false, true, $"On {DayText(TickCount)}: {text.TrimEnd('.')}.", "");
        if (s.Entries.Count < 4 || s.Weight < 24) Sagas.Remove(s);
        else if (s.Weight >= 45) Record(News("saga told", 4, Importance.Major), $"The story of {s.Hero} has come to an end. In the chronicle it is called \"{s.Title}\"");
    }

    private static readonly string[] Dear = [" feud", "revenge", "rivals from now on", "They are rivals", "stopped counting",  "Crown", "contract", "duel", "raised by", "has disappeared", "is back", "The System speaks", "has stopped obeying", "seal", "the first of its form", "has found the ", "does not eat it", "prisoner", "face"];

    /// <summary>In its own story somebody is called by the first name only.</summary>
    private static string Shorten(string text, Creature c)
    {
        text = text.Replace(c.FullName, c.Name);
        // Titles it has had before.
        for (int at = text.IndexOf(c.Name + " the ", StringComparison.Ordinal); at >= 0; at = text.IndexOf(c.Name + " the ", at + 1, StringComparison.Ordinal))
        {
            int from = at + c.Name.Length, to = from + 5;
            string stop = "";
            while (to < text.Length && (char.IsUpper(text[to]) || char.IsDigit(text[to]) || text[to..].StartsWith("of ") || text[to..].StartsWith("the ")))
            {
                int next = text.IndexOf(' ', to);
                if (next < 0) { to = text.Length; break; }
                to = next + 1;
                if (text[next - 1] is ',' or '.' or ':') { stop = text[next - 1].ToString(); break; } // the title ends with the part of the sentence
            }
            if (to > from + 5) text = text[..from] + stop + (to >= text.Length ? "" : " ") + text[Math.Min(to, text.Length)..];
        }
        return text;
    }

    private void Add(Saga s, SagaEntry e)
    {
        s.Entries.Add(e);
        s.Weight += e.Weight;
        s.Last = e.Tick;
        // A long life is told by its greatest days. The first and the last ones always stay.
        if (s.Entries.Count <= 90) return;
        int least = 3;
        for (int i = 3; i < s.Entries.Count - 6; i++) if (s.Entries[i].Weight < s.Entries[least].Weight && s.Entries[i].Victim == "") least = i;
        s.Entries.RemoveAt(least);
    }

    private const string Quiet = "Then it became quiet around the name. Nobody has heard anything new for a long time.";

    private void Begin(Creature c)
    {
        // It was only quiet. The story goes on where it had stopped.
        if (Sagas.FindLast(s => s.HeroId == c.Id && !s.Open && (s.Resting || s.Ending == Quiet)) is { } old && Sagas.Count(s => s.Open) < MostOpen)
        {
            (old.Open, old.Resting, old.Ending, old.Afterwards, old.Last) = (true, false, "", "", TickCount);
            _promise.Remove(c.Id);
            Rename(old, c);
            return;
        }
        var open = Sagas.Where(s => s.Open).ToList();
        if (open.Count >= MostOpen)
        {
            // Only so many stories fit into one head. The one that has gone quiet makes room.
            var quiet = open.Where(s => TickCount - s.Last > 15L * Def.TicksPerDay).MinBy(s => s.Weight);
            if (quiet == null) return;
            End(quiet, null, null);
        }
        var saga = new Saga { Id = _nextSaga++, HeroId = c.Id, Hero = c.FullName, SpeciesId = c.Species.Id, Kind = StoryKind(c), Since = c.BirthTick < 0 ? 0 : TickCount, Last = TickCount };
        Sagas.Add(saga);
        _promise.Remove(c.Id);
        saga.Opening = Origin(c);
        // What has led to this point.
        foreach (var e in Chronicle.Where(e => e.CreatureId == c.Id && e.Importance >= Importance.Normal).TakeLast(12))
            if (Telling(e.Text, e.Importance) is > 0 and var worth) Add(saga, new SagaEntry { Tick = e.Tick, Text = Shorten(e.Text, c), Weight = worth });
        Rename(saga, c);
    }

    private string Origin(Creature c)
    {
        double days = (TickCount - c.BirthTick) / (double)Def.TicksPerDay;
        if (c.Person != null)
        {
            string arrived = c.LifeLog.FirstOrDefault(l => l.Text.StartsWith("Came to ") || l.Text.StartsWith("Arrived")).Text ?? "";
            return $"{c.Name} was {A(c.Person.Class is { } k ? $"{(c.Mask ?? c.Species).Name.ToLowerInvariant()} {k.Name.ToLowerInvariant()}" : Describe(c))}{(c.Person.Motive != "" ? $", and had come to {Town?.Name ?? "the dungeon"} for {c.Person.Motive}" : "")}.";
        }
        string was = c.FormerForms.Count > 0 ? $", and had begun as {A(c.FormerForms[0].ToLowerInvariant())}" : "";
        string family = c.FosterId > 0 ? $" It was raised by {c.FosterName}, who was of another kind." : c.MotherId >= 0 && days < 400 && c.MotherName != "" && !c.MotherName.Contains(' ') ? $" Its mother was {c.MotherName}." : c.MotherId < 0 && c.BirthTick <= 0 && Sagas.Count(s => s.Opening.EndsWith("anybody counted.")) < 3 ? " It was here before anybody counted." : "";
        return $"{c.Name} was {A(c.Kind.ToLowerInvariant())} of {(HasTown && FloorOf(c.Y) == 0 ? "the dungeon" : FloorText(FloorOf(c.Y)))}{was}.{family}";
    }

    /// <summary>"catfolk treasure hunter": rank and tier belong into the files of the guild.</summary>
    private static string StoryKind(Creature c) => c.Person is { Job: "", Class: { } k } ? $"{(c.Mask ?? c.Species).Name.ToLowerInvariant()} {k.Name.ToLowerInvariant()}" : c.Person != null ? Describe(c) : c.Kind.ToLowerInvariant();

    private void Rename(Saga s, Creature c)
    {
        s.Hero = c.FullName;
        s.Kind = StoryKind(c);
        s.SpeciesId = c.Species.Id;
        s.Person = c.Person != null;
        s.Floor = FloorOf(c.Y);
        int people = s.People;
        s.Title = c == DemonLord ? $"The Demon Lord {c.Name}" : Heroes.Contains(c) ? $"{c.Name}, Who Was Called" : Rival?.Body == c ? $"The Second Heart of {c.Name}" : CrownHolder == c ? $"{c.Name} and the Heavy Crown"
            : c.Oath != null ? $"What {c.Name} Still Had to Do" : c.IsGuardian ? $"{c.Name} Before the Core" : c.IsKeeper ? $"{c.Name}, {(c.Title.StartsWith("Keeper of") ? c.Title : $"Keeper of Floor {FloorNumber(FloorOf(c.Y))}")}"
            : people >= 6 ? $"{c.Name} and the {(people >= 12 ? "Dozen" : "Six")} Who Did Not Come Home" : people >= 3 ? $"The Bounty on {c.Name}"
            : IsReborn(c) ? $"The Second Life of {c.Name}" : c.FosterId > 0 ? $"{c.Name}, Child of Others" : c.Evolved >= 3 ? $"What Became of {c.Name}" : c.Contract != null ? $"{c.Name} and the Spirit"
            : c.Person != null ? c.Person.Rank >= 4 ? $"{c.Name} the Famous" : $"{c.Name} Goes Down" : c.Evolved >= 1 ? $"The Changes of {c.Name}" : c.Kills >= 60 ? $"The Hunger of {c.Name}" : $"The Story of {c.Name}";
    }

    /// <summary>Called for every kill by somebody who has a saga, and for the death of somebody who has one.</summary>
    private void SagaKill(Creature dead, Creature? killer, string how)
    {
        _promise.Remove(dead.Id);
        if (killer != null)
        {
            if (OpenSaga(killer) is { } s) { if (dead.Notable || dead.Person != null) Add(s, new SagaEntry { Tick = TickCount, Text = $"It killed {dead.FullName}", Victim = dead.Name, Person = dead.Person != null, Weight = dead.Person != null ? 4 : 1.2 }); if (dead.Person != null) Rename(s, killer); }
            else if (dead.Person != null && killer.Person == null) { double sum = _promise[killer.Id] = _promise.GetValueOrDefault(killer.Id) + 5; if (sum >= OpensAt && killer.Alive) { MakeNotable(killer, "is feared by the guild", quiet: true); Begin(killer); } }
        }
        if ((OpenSaga(dead) ?? Sagas.FindLast(s => s.HeroId == dead.Id && (s.Resting || s.Ending == Quiet))) is not { } own) return;
        (own.Resting, own.Afterwards) = (false, "");
        // The end is told by the ending itself.
        own.Entries.RemoveAll(e => e.Tick == TickCount && (e.Text.StartsWith($"{dead.FullName} was killed") || e.Text.StartsWith($"{dead.FullName} died")));
        Rename(own, dead);
        End(own, killer, how, dead);
    }

    private void End(Saga s, Creature? killer, string? how, Creature? hero = null)
    {
        s.Open = false;
        if (how == null)
        {
            var alive = Creatures.Find(c => c.Id == s.HeroId && c.Alive);
            s.Resting = true;
            s.Ending = alive == null ? Quiet : Pun([$"The chronicle has turned to others. {alive.Name} is still there.", $"For now there is nothing more to tell. {alive.Name} does not seem to mind.", $"It goes on, only more quietly. {alive.Name} has been seen, and was well."]);
        }
        else if (killer != null)
        {
            double here = (TickCount - killer.BirthTick) / (double)Def.TicksPerDay;
            string came = killer.Person != null && killer.LifeLog.FindIndex(l => l.Text.StartsWith("Came to ")) is >= 0 and int i && (TickCount - killer.LifeLog[i].Tick) / Def.TicksPerDay is var d && d <= 12 ? d <= 1 ? $" {killer.Name} had been in {Town?.Name} for one day." : $" {killer.Name} had been in {Town?.Name} for only {d} days." : "";
            string what = killer.Person?.Class is { } by ? $"{(killer.Mask ?? killer.Species).Name.ToLowerInvariant()} {by.Name.ToLowerInvariant()}" : killer.Kind.ToLowerInvariant();
            s.Ending = $"On {DayText(TickCount)} it was {killer.FullName}{(killer.Name.Contains(killer.Species.Name) ? "" : $", {A(what)}")}, who ended it.{came}";
        }
        else s.Ending = $"On {DayText(TickCount)} {(hero?.Person != null ? "they" : "it")} {how}.";
        if (hero != null)
        {
            var left = new List<string>();
            int young = Creatures.Count(o => o.Alive && (o.MotherId == hero.Id || o.FatherId == hero.Id));
            if (young > 0) left.Add($"{Number(young)} {(young == 1 ? "child" : "children")}");
            foreach (var i in hero.Items.Where(i => i.Name != "").Take(2)) left.Add($"the {i.Def.Name} {i.Name}");
            var mourning = Creatures.Where(o => o.Alive && o != killer && o.Memories.Exists(m => m.Id == hero.Id && m.Feeling >= Trust)).OrderByDescending(o => o.TotalLevel).FirstOrDefault();
            if (mourning != null) left.Add($"{mourning.Name}, who will not forget");
            var glad = Town == null || hero.VictimsOfGuild < 3 ? "" : $" In {Town.Name} the bells rang, and nobody could say who had started it.";
            s.Afterwards = (left.Count > 0 ? $"What is left: {And(left)}." : "Nothing is left but this.") + glad;
        }
        // Not every thread was a story after all.
        if (s.Entries.Count < 4 || s.Weight < 24) { Sagas.Remove(s); return; }
        if (hero != null && s.Weight >= 45) Record(News("saga told", 4, Importance.Major), $"The story of {s.Hero} is over. In the chronicle it is called \"{s.Title}\"");
        if (Sagas.Count(x => !x.Open) > MostTold) Sagas.Remove(Sagas.Where(x => !x.Open).MinBy(x => x.Weight)!);
    }

    private void SagaDay()
    {
        foreach (var s in Sagas.Where(s => s.Open).ToList())
        {
            if (Creatures.Find(c => c.Id == s.HeroId) is { } c) Rename(s, c);
            else if (!_elsewhere.Exists(e => e.Who.Id == s.HeroId)) { End(s, null, null); continue; }
            if (TickCount - s.Last > 1.5 * Def.DaysPerYear * Def.TicksPerDay) End(s, null, null);
        }
        if (TickCount / Def.TicksPerDay % 10 == 0)
        {
            // Old promises fade, and the dead have none.
            var alive = Creatures.Select(c => c.Id).ToHashSet();
            foreach (int id in _promise.Keys.ToList()) if (!alive.Contains(id) || (_promise[id] *= 0.8) < 1) _promise.Remove(id);
        }
    }

    private string DayText(long tick) => $"day {tick / Def.TicksPerDay % Def.DaysPerYear + 1} of year {tick / Def.TicksPerDay / Def.DaysPerYear + 1}";
    /// <summary>One line: how things stand.</summary>
    public string SagaState(Saga s)
    {
        if (!s.Open) return s.Ending;
        int people = s.People, after = Town?.Parties.Count(p => p.Quest?.Wanted?.Id == s.HeroId) ?? 0;
        var parts = new List<string>();
        if (people > 0) parts.Add($"{Number(people)} {(people == 1 ? "adventurer" : "adventurers")} dead");
        if (after > 0) parts.Add($"{Number(after)} {(after == 1 ? "party" : "parties")} on the way");
        if (parts.Count == 0 && s.Entries.Where(e => e.Victim == "").MaxBy(e => e.Weight + (e.Tick == s.Last ? 1 : 0)) is { } best) return $"{s.Kind.Capital()}. {best.Text}";
        return $"{s.Kind.Capital()}. {string.Join(", ", parts).Capital()}";
    }

    /// <summary>"has found it" becomes "It has found it" or "They have found it".</summary>
    private static string Pronoun(string rest, bool person)
    {
        if (!person) return "It " + rest;
        foreach (var (one, many) in new[] { ("has ", "have "), ("is ", "are "), ("was ", "were "), ("does ", "do "), ("goes ", "go ") }) if (rest.StartsWith(one)) return "They " + many + rest[one.Length..];
        return "They " + rest;
    }

    /// <summary>The whole story as paragraphs, one for each year.</summary>
    public List<string> TellSaga(Saga s)
    {
        var told = new List<string> { s.Opening };
        string name = s.Hero.Split(" the ")[0];
        bool person = s.Person;
        long year = (long)Def.DaysPerYear * Def.TicksPerDay;
        double enough = s.Entries.Count <= 16 ? 0 : s.Entries.Where(e => e.Victim == "").Select(e => e.Weight).OrderDescending().Skip(15).FirstOrDefault();
        foreach (var group in s.Entries.GroupBy(e => e.Tick / year))
        {
            var sb = new StringBuilder();
            var dead = new List<string>();
            int nameless = 0;
            bool named = false;
            void Bury()
            {
                if (dead.Count > 0)
                {
                    string all = dead.Count == 1 ? dead[0] : dead.Count <= 6 ? $"{string.Join(", ", dead.Take(dead.Count - 1))} and {dead[^1]}" : $"{string.Join(", ", dead.Take(5))} and {Number(dead.Count - 5)} more";
                    sb.Append(dead.Count == 1 ? $"{all} did not come home. " : dead.Count <= 3 ? $"{all} did not come home. " : $"{all}: none of them came home. ");
                }
                if (nameless > 2) sb.Append(sb.Length == 0 ? $"{Number(nameless).Capital()} with names of their own fell. " : $"{Number(nameless).Capital()} others with names of their own fell as well. ");
                dead.Clear();
                nameless = 0;
            }
            foreach (var e in group)
            {
                if (e.Victim != "") { if (e.Person) dead.Add(e.Victim); else nameless++; continue; }
                if (e.Weight < enough) continue;
                Bury();
                string text = e.Text.TrimEnd('.');
                // Not every sentence has to begin with the name.
                if (named && text.StartsWith(name + " ")) { text = Pronoun(text[(name.Length + 1)..], person); named = false; } else named = text.StartsWith(name + " ");
                sb.Append(text).Append(". ");
            }
            Bury();
            if (sb.Length > 0) told.Add($"In year {group.Key + 1}: {sb.ToString().Trim()}");
        }
        if (s.Ending != "") told.Add($"{s.Ending} {s.Afterwards}".Trim());
        return told;
    }

    // ---- Not everything is great that happens often ----

    private readonly Dictionary<string, int> _patterns = [];

    /// <summary>A sentence without its names and numbers. Two events with the same pattern are the same kind of news.</summary>
    private static string PatternOf(string text)
    {
        var sb = new StringBuilder();
        bool first = true;
        foreach (string word in text.Split(' '))
        {
            // Names, titles and numbers begin with something large.
            if (word.Length == 0 || !first && !char.IsLower(word[0])) { first = false; continue; }
            if (!first && word is not ("the" or "of" or "a" or "an")) sb.Append(word).Append(' '); // titles come and go
            first = word.EndsWith('.') || word.EndsWith(':');
        }
        return sb.Length > 90 ? sb.ToString(0, 90) : sb.ToString();
    }

    /// <summary>The same kind of sentence, even if a kind of creature or a skill in the middle is another one.</summary>
    private static bool Alike(string a, string b)
    {
        if (a == b) return true;
        string[] x = a.Split(' ', StringSplitOptions.RemoveEmptyEntries), y = b.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return x.Length >= 6 && y.Length >= 6 && x[^5..].SequenceEqual(y[^5..]);
    }

    /// <summary>The third time the same sentence is said, it is only great if it is about somebody people talk about.</summary>
    private Importance Weigh(Importance importance, string text, Creature? c)
    {
        if (importance != Importance.Major) return importance;
        string pattern = PatternOf(text);
        int n = _patterns[pattern] = _patterns.GetValueOrDefault(pattern) + 1;
        if (n <= 2 || c != null && (Known(c) || n <= 6 && c.Person == null && c.TotalLevel >= Math.Max(18, _fame * 1.15))) return importance;
        return Importance.Normal;
    }

    private bool Known(Creature c) => Watched.Contains(c.Id) || c == DemonLord || c == CrownHolder || Rival?.Body == c || c.IsGuardian || Heroes.Contains(c) || OpenSaga(c) is { Weight: >= 40 };
}
