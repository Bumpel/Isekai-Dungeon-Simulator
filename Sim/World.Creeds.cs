namespace IsekaiSim;

/// <summary>One way of explaining what a god does. See data/creeds.</summary>
public sealed class CreedDef
{
    public required string Id { get; init; }
    public string Name { get; init; } = "";
    /// <summary>What people call it: "the Steady Hand".</summary>
    public string Short { get; init; } = "";
    /// <summary>The school that is founded because of this one.</summary>
    public string Against { get; init; } = "";
    /// <summary>
    /// What wins people over: "same" (a kind is always treated alike), "change" (it is not), "kind", "hard", "sign" (anything at all) or "silence".
    /// </summary>
    public string Likes { get; init; } = "";
    /// <summary>Founded only when nothing has happened for years.</summary>
    public bool Quiet { get; init; }
    public double Weight { get; init; } = 1;
    public string Idea { get; init; } = "";
    public string Founded { get; init; } = "";
    /// <summary>By kind of deed: blow, gift, hurt_us, help_us, touch, making, return, land, disaster, bounty, word, omen.</summary>
    public Dictionary<string, List<string>> Readings { get; init; } = [];
    /// <summary>1: those who were touched are spared after such a deed. -1: they are hunted.</summary>
    public Dictionary<string, double> Verdicts { get; init; } = [];
    public Dictionary<string, string> Teachings { get; init; } = [];
    public List<string> Silence { get; init; } = [];
    public List<string> Lives { get; init; } = [];
    public string Ended { get; init; } = "";
}

/// <summary>Something that has no other explanation, and what has been said about it.</summary>
public sealed class Sign
{
    public long Tick { get; init; }
    /// <summary>The kind of deed, as in <see cref="CreedDef.Readings"/>.</summary>
    public string What { get; init; } = "";
    /// <summary>The lineage it has touched, or "".</summary>
    public string Lineage { get; init; } = "";
    public string Text { get; init; } = "";
    /// <summary>By school.</summary>
    public Dictionary<string, string> Readings { get; } = [];
}

/// <summary>A rule that has come out of it.</summary>
public sealed class Teaching
{
    public string Lineage { get; init; } = "";
    /// <summary>True: nobody hunts them. False: the temple pays for it.</summary>
    public bool Spared { get; init; }
    public string Text { get; init; } = "";
    public long Since { get; init; }
    /// <summary>The last sign that spoke for it. Without a new one it is forgotten after two years.</summary>
    public long Renewed { get; internal set; }
}

public sealed class School
{
    public required string Id { get; init; }
    public int Head { get; internal set; }
    public string HeadName { get; internal set; } = "";
    public string Founder { get; init; } = "";
    public long Since { get; init; }
    /// <summary>How many of the town believe it, 0 to 1.</summary>
    public double Share { get; internal set; }
    public Dictionary<string, double> Standing { get; } = [];
    public List<Teaching> Teachings { get; } = [];
    public long EndedTick { get; internal set; }
    public bool Ended => EndedTick > 0;
}

/// <summary>What was done and has not been explained yet.</summary>
internal sealed class Wonder
{
    public GodPower Power;
    public string Lineage = "", Name = "", Where = "";
    public int Count;
    public bool Person;
    /// <summary>For things that are not a deed: what they are, and how they are told.</summary>
    public string What = "", Text = "";
}

/// <summary>
/// The temple tries to understand the one who looks. It hears only what somebody has seen, it finds a meaning in everything, and it is not of one mind.
/// Nothing here touches the dice of the world, so a world in which nobody does anything goes on as before until a teaching has a consequence.
/// </summary>
public sealed partial class World
{
    public List<Sign> Signs { get; } = [];
    public List<School> Schools { get; } = [];
    /// <summary>Deeds that nobody has seen who could have told it.</summary>
    public int UnseenDeeds { get; private set; }
    /// <summary>0 to 1: how badly the two schools get on.</summary>
    public double Discord { get; private set; }
    public int TempleFights { get; private set; }
    private readonly List<Wonder> _wonders = [];
    private readonly Dictionary<string, int> _struck = [];
    /// <summary>By lineage: whether the last deed was good (1) or bad (-1) for it.</summary>
    private readonly Dictionary<string, int> _kindness = [];
    private GodPower? _deed;
    private long _lastSign, _lastTeaching, _peaceSince;
    private int _silentYears, _discordStage;
    private string _ruling = "";

    public CreedDef? CreedOf(School s) => Content.Creeds.Find(c => c.Id == s.Id);
    /// <summary>The school whose word counts at the temple, or null.</summary>
    public School? Ruling => Schools.Where(s => !s.Ended).MaxBy(s => s.Share + (s.Id == _ruling ? 0.06 : 0)); // nobody hands over a key because of one voice
    public long LastSign => _lastSign;

    /// <summary>What somebody in town believes. Null: nothing in particular.</summary>
    public CreedDef? BeliefOf(Creature c)
    {
        if (Schools.Count == 0 || c.Person == null || c.Mask != null) return null;
        double at = (uint)Mark($"faith {c.Id}") / (double)uint.MaxValue;
        foreach (var s in Schools)
            if (!s.Ended && (at -= s.Share) < 0) return CreedOf(s);
        return null;
    }

    // ---- What is seen ----

    /// <summary>Called for every deed of the player, when it is done.</summary>
    private void Witness(Creature? c, int y)
    {
        if (_deed is not { } power || Town == null || Content.Creeds.Count == 0) { _struck.Clear(); return; }
        _deed = null;
        bool everywhere = power is GodPower.Plague or GodPower.Famine or GodPower.ManaStorm or GodPower.Earthquake or GodPower.Blessings or GodPower.Stampede or GodPower.Heroes or GodPower.DemonLord or GodPower.CoreShatter;
        if (c != null && y < 0) y = c.Y;
        if (WhatIs(power, false) == "" || !everywhere && (y < 0 || !TownRow(y) && FloorNumber(FloorOf(y)) > Math.Max(1, Town.DeepestKnown))) { UnseenDeeds++; _struck.Clear(); return; }
        string where = everywhere || y < 0 ? "" : Where(y);
        if (_struck.Count > 0)
            foreach (var (lineage, n) in _struck.OrderBy(s => s.Key, StringComparer.Ordinal)) Add(lineage, "", n, false);
        else Add(everywhere || c == null ? "" : c.Species.Lineage, c == null ? "" : c.Person != null || c.Notable ? c.FullName : "", 1, c?.Person != null);
        _struck.Clear();

        void Add(string lineage, string name, int n, bool person)
        {
            var w = _wonders.Find(o => o.Power == power && o.Lineage == lineage && o.Where == where);
            if (w == null) _wonders.Add(w = new Wonder { Power = power, Lineage = lineage, Name = name, Where = where, Person = person });
            else if (w.Name != name) w.Name = "";
            w.Count += n;
        }
    }

    /// <summary>A promise nobody has heard. But luck of that kind is noticed.</summary>
    private void LuckIsNoticed(Promise p, Creature? c)
    {
        if (Town == null || c == null || Content.Creeds.Count == 0 || c.Person == null && FloorNumber(FloorOf(c.Y)) > Math.Max(1, Town.DeepestKnown) || p.Bent == 0 && p.Kind != PromiseKind.Gift) return;
        string it = c.Person != null ? "they have" : "it has";
        _wonders.Add(new Wonder
        {
            What = "word", Lineage = c.Species.Lineage, Count = 1, Person = c.Person != null,
            Text = p.Kind switch { PromiseKind.Gift => $"A child of {c.FullName} was born with something in its eyes that nobody in the family has", PromiseKind.Home => $"{c.FullName} has come home from a way from which one does not come home", PromiseKind.Enemy => $"{c.FullName} went a way without knowing why, and somebody was waiting there", _ => $"{c.FullName} should have died this year, and more than once, and {it} not" },
        });
    }

    private static string WhatIs(GodPower p, bool us) => p switch
    {
        GodPower.Smite or GodPower.Poison or GodPower.Weaken or GodPower.BreakItems or GodPower.Forget or GodPower.Unmake => us ? "hurt_us" : "blow",
        GodPower.Heal or GodPower.Experience or GodPower.Level or GodPower.Skill or GodPower.Biomass or GodPower.Evolve or GodPower.Bloodline or GodPower.Attune or GodPower.GiveItem or GodPower.Enchant or GodPower.Repair or GodPower.Strengthen => us ? "help_us" : "gift",
        GodPower.Name or GodPower.Carry or GodPower.Reincarnate => "touch",
        GodPower.Create or GodPower.Colony => "making",
        GodPower.Resurrect or GodPower.RaiseUndead => "return",
        GodPower.OpenRock or GodPower.CloseRock or GodPower.Mana or GodPower.Moss or GodPower.Trap => "land",
        GodPower.Plague or GodPower.Famine or GodPower.ManaStorm or GodPower.Earthquake or GodPower.Stampede or GodPower.DemonLord or GodPower.CoreShatter => "disaster",
        GodPower.Blessings or GodPower.Heroes or GodPower.Chest => "bounty",
        _ => "",
    };

    private static string KindName(string lineage) => lineage.Replace('_', ' ');

    private string TellWonder(Wonder w)
    {
        bool many = w.Count > 1;
        string who = w.Lineage == "" ? "" : many ? $"{Number(w.Count)} {(w.Lineage == "people" ? "people" : KindName(w.Lineage).Plural())}" : w.Name != "" ? w.Name : w.Lineage == "people" ? "somebody" : A(KindName(w.Lineage));
        string has = many ? "have" : "has", its = many || w.Person ? "their" : "its", at = w.Where == "" ? "" : " " + w.Where;
        return (w.Power switch
        {
            GodPower.Smite => who == "" ? $"lightning without a cloud has hit an empty place{at}" : $"lightning without a cloud has hit {who}{at}",
            GodPower.Poison => $"{who} {has} turned green from one breath to the next{at}",
            GodPower.Weaken => $"{who} {has} lost all strength, in the middle of the day{at}",
            GodPower.BreakItems => $"everything that {who} carried has broken at the same time{at}",
            GodPower.Forget => $"{who} {has} forgotten in the middle of a movement how it goes on{at}",
            GodPower.Unmake => $"{who} {has} stopped being there{at}, and people have to think hard to remember",
            GodPower.Heal => $"the wounds of {who} have closed while people were looking{at}",
            GodPower.Experience or GodPower.Level => $"{who} knew more in the evening than in the morning, and had only sat there{at}",
            GodPower.Skill => $"{who} {has} woken up and could do something that nobody had shown {(many || w.Person ? "them" : "it")}{at}",
            GodPower.Biomass => $"food has come out of nothing in front of {who}{at}",
            GodPower.Evolve => $"{who} {has} lain down as one thing and will get up as another{at}",
            GodPower.Bloodline or GodPower.Attune => $"something has woken up in the blood of {who}{at}",
            GodPower.GiveItem => $"{who} {(many ? "are" : "is")} holding something that was in nobody's hands before{at}",
            GodPower.Enchant or GodPower.Repair => $"what {who} {(many ? "carry" : "carries")} has begun to shine{at}",
            GodPower.Strengthen => $"{who} {has} grown stronger from one breath to the next{at}",
            GodPower.Name => $"{who} {(many ? "have new names" : "has a new name")}, and nobody has said it aloud{at}",
            GodPower.Carry => $"{who} stood in one place and then in another, without the way between{at}",
            GodPower.Reincarnate => $"{who} {has} looked at {its} own hands as if they were new{at}",
            GodPower.Create or GodPower.Colony => $"{who} {has} come out of nothing{at}",
            GodPower.Resurrect => $"{who} {(many ? "were" : "was")} dead, and {(many ? "are" : "is")} not any more{at}",
            GodPower.RaiseUndead => $"a dead body has got up{at}, although nobody had called it",
            GodPower.OpenRock => $"a wall is gone{at}, and there is no rubble",
            GodPower.CloseRock => $"a wall stands{at} where there was a way",
            GodPower.Mana => $"the air has changed its colour{at}",
            GodPower.Moss => $"the moss{at} is not what it was yesterday",
            GodPower.Trap => $"a trap has laid itself{at}",
            GodPower.Chest => $"there is a chest{at} that was not there yesterday",
            GodPower.Plague => "a sickness has come out of nowhere",
            GodPower.Famine => "all the moss has gone grey in one night",
            GodPower.ManaStorm => "the mana has torn itself loose",
            GodPower.Earthquake => "the earth has shaken",
            GodPower.Stampede => "all the monsters have run up the stairs, as if somebody had opened a door",
            GodPower.DemonLord => "something very old has been woken up, and somebody has woken it",
            GodPower.CoreShatter => "the heart of the dungeon has broken without a blow",
            GodPower.Blessings => "warm rain has fallen, below the ground",
            _ => "heroes have come, and nobody had sent for them",
        }).Capital();
    }

    // ---- What is said about it ----

    private Dictionary<string, string> CreedWords(string lineage, string head = "") => new()
    {
        ["who"] = lineage == "" ? "they" : lineage == "people" ? "people" : KindName(lineage).Plural(), ["Who"] = lineage == "" ? "They" : lineage == "people" ? "People" : KindName(lineage).Plural().Capital(),
        ["one"] = lineage == "" ? "one of them" : lineage == "people" ? "somebody" : A(KindName(lineage)), ["town"] = Town?.Name ?? "", ["head"] = head,
    };

    /// <summary>What the belief of the town gives to the one who is believed in, a day.</summary>
    public double Devotion => Schools.Count == 0 ? 0 : 4 * Schools.Sum(s => s.Ended ? 0 : s.Share);

    private Creature? Priest => Creatures.Find(c => c.Alive && c.Person?.Job == "priest");

    private void CreedDay()
    {
        if (Town is not { } t || Content.Creeds.Count == 0) return;
        var dice = DiceFor(0, 85);
        foreach (var s in Schools) if (!s.Ended) FindHead(t, s, dice);
        // The strongest impression first. The others are only written down.
        bool told = false;
        foreach (var w in _wonders.OrderByDescending(w => w.Lineage != "").ThenByDescending(w => w.Count).ThenBy(w => w.Power).ThenBy(w => w.Lineage, StringComparer.Ordinal).Take(4).ToList())
        {
            TakeAsSign(t, w.What != "" ? w.What : WhatIs(w.Power, w.Lineage == "people"), w.Lineage == "people" ? "" : w.Lineage, w.Text != "" ? w.Text : TellWonder(w), dice, !told);
            told = true;
        }
        _wonders.Clear();
        if (Schools.Count > 0 || DaysSince(_lastSign) >= Def.DaysPerYear) SilenceDay(t, dice);
        if (Schools.TrueForAll(s => s.Ended)) return;
        ShareDay(t, dice);
        RuleOfTheTemple(t, dice);
        DiscordDay(t, dice);
        if (dice.Chance(0.1) && Townspeople(t).Where(c => YearsOld(c) >= 6 && DaysSince(NotesOf(c).LastEntry) > 6 && BeliefOf(c) != null).ToList() is { Count: > 0 } faithful && dice.Pick(faithful) is var one && BeliefOf(one) is { Lives.Count: > 0 } belief)
            Live(one, [.. belief.Lives]);
    }

    /// <summary>Something has happened. Every school explains it, and draws its conclusions.</summary>
    private void TakeAsSign(Town t, string what, string lineage, string text, Rng dice, bool tell)
    {
        double quiet = DaysSince(_lastSign);
        bool omen = what == "omen";
        if (!omen) (_lastSign, _silentYears) = (TickCount, 0);
        var sign = new Sign { Tick = TickCount, What = what, Lineage = lineage, Text = text };
        if (Schools.TrueForAll(s => s.Ended) && Priest is { } priest) Found(t, priest, dice, null);
        int kindness = what switch { "gift" or "making" or "return" or "help_us" or "bounty" or "word" => 1, "blow" or "hurt_us" or "disaster" => -1, _ => 0 };
        int before = _kindness.GetValueOrDefault(lineage);
        foreach (var s in Schools.Where(s => !s.Ended))
        {
            if (CreedOf(s) is not { } def || !def.Readings.TryGetValue(what, out var ways) || ways.Count == 0) continue;
            var fresh = ways.Where(w => !Signs.TakeLast(8).Any(o => o.Readings.GetValueOrDefault(s.Id) == FillIn(w, CreedWords(o.Lineage)))).ToList();
            sign.Readings[s.Id] = FillIn(dice.Pick(fresh.Count > 0 ? fresh : ways), CreedWords(lineage));
            double pull = def.Likes switch
            {
                "same" => before == 0 || kindness == 0 ? 0 : before == kindness ? 1 : -1, "change" => before == 0 || kindness == 0 ? 0 : before == kindness ? -1 : 1,
                "kind" => kindness, "hard" => -kindness, "sign" => 1, "silence" => -1, _ => 0,
            };
            s.Share = Math.Clamp(s.Share + (omen ? 0.02 : 0.03 + 0.06 * pull), 0.02, 0.9);
        }
        if (kindness != 0) _kindness[lineage] = kindness;
        Signs.Add(sign);
        if (Signs.Count > 40) Signs.RemoveAt(0);
        if (Schools.Count(s => !s.Ended) == 2 && sign.Readings.Count == 2) Discord += lineage != "" && Schools.Where(s => !s.Ended).Select(s => Math.Sign(CreedOf(s)?.Verdicts.GetValueOrDefault(what) ?? 0)).Distinct().Count() > 1 ? 0.09 : 0.03;
        // The first explanation of a new school is part of its founding, so it is told in any case.
        if (tell && Ruling is { } r && sign.Readings.TryGetValue(r.Id, out string? said))
        {
            string other = Schools.Find(s => !s.Ended && s != r) is { } o && sign.Readings.TryGetValue(o.Id, out string? differs) && dice.Chance(0.5) ? $". {CreedOf(o)!.Short.Capital()} sees it differently: {differs}" : "";
            Record(omen ? News("omen", 2, Importance.Normal, Importance.Minor) : quiet > 5 ? News("sign", 3) : Importance.Minor, $"{text}. At the temple of {t.Name} they say: {said}{other}");
        }
        foreach (var s in Schools.Where(s => !s.Ended).ToList())
            if (lineage != "" && CreedOf(s) is { } def && sign.Readings.ContainsKey(s.Id) && def.Verdicts.TryGetValue(what, out double verdict)) Judge(t, s, def, lineage, what, verdict);
        // Where one explains everything, somebody begins to doubt the explanation.
        if (Schools.Count(s => !s.Ended) == 1 && Schools.Find(s => !s.Ended) is { } only && DaysSince(only.Since) > Def.DaysPerYear / 2 && Signs.Count(s => s.Tick >= only.Since) >= 4 && dice.Chance(0.3) && Doubter(t, only, dice) is { } doubter) Found(t, doubter, dice, only);
    }

    private Creature? Doubter(Town t, School of, Rng dice)
    {
        var able = Townspeople(t).Where(c => c.Adult && c.Mask == null && c.Id != of.Head && c.Person!.Job != "priest").OrderBy(c => c.Id).ToList();
        var known = able.Where(c => c.Person!.Job is "baker" or "teacher" or "innkeeper" or "carpenter" or "smith" or "enchanter").ToList();
        return known.Count > 0 && dice.Chance(0.6) ? dice.Pick(known) : able.Count > 0 ? dice.Pick(able) : null;
    }

    private void Found(Town t, Creature head, Rng dice, School? because, bool quiet = false)
    {
        CreedDef? def = null;
        if (because != null) def = Content.Creeds.Find(c => c.Id == CreedOf(because)?.Against && !Schools.Exists(s => s.Id == c.Id && !s.Ended));
        else
        {
            double total = 0;
            // What has been given up once comes back only when everything else has been tried.
            foreach (var d in Content.Creeds) if (d.Quiet == quiet) { double w = d.Weight * (Schools.Exists(s => s.Id == d.Id) ? 0.05 : 1); total += w; if (dice.Chance(w / total)) def = d; }
        }
        if (def == null) return;
        Schools.RemoveAll(s => s.Id == def.Id);
        Schools.Add(new School { Id = def.Id, Head = head.Id, HeadName = head.FullName, Founder = head.FullName, Since = TickCount, Share = because == null ? 0.35 : 0.2 });
        if (because != null) (_discordStage, Discord) = (0, 0.1);
        Tell(News("school", 4), FillIn(def.Founded, CreedWords("", head.FullName)), head);
        head.Log(TickCount, because == null ? $"Has found an explanation, and it is called {def.Name.Replace("School", "the School")} now" : $"Did not believe it, and said so. That is called {def.Name.Replace("School", "the School")} now");
        NotesOf(head).LastEntry = TickCount;
    }

    /// <summary>Somebody has to speak for them.</summary>
    private void FindHead(Town t, School s, Rng dice)
    {
        if (FindCreature(s.Head) is { Alive: true } h && (h.Person?.Leaves == false)) return;
        string gone = s.HeadName;
        // The first school belongs to the temple. The other one has a priest only if it has won.
        var next = Priest is { } p && (s == Ruling || Schools.Count(o => !o.Ended) == 1) && !Schools.Exists(o => o != s && !o.Ended && o.Head == p.Id) ? p : Townspeople(t).Where(c => c.Adult && c.Mask == null && BeliefOf(c)?.Id == s.Id && !Schools.Exists(o => o.Head == c.Id)).OrderBy(c => c.Id).ToList() is { Count: > 0 } own ? dice.Pick(own) : null;
        if (next == null) return;
        (s.Head, s.HeadName) = (next.Id, next.FullName);
        string name = CreedOf(s)?.Short ?? "it";
        Tell(News("school head", 1, Importance.Normal, Importance.Minor), $"{next.FullName} speaks for {name} in {t.Name} now, in the place of {gone}. {Pun(["The first sermon was short", "They began with a cough, and it was a good one", "They have the voice for it, people say, and will find the words", "The chair has been moved closer to the window"])}", next);
        next.Log(TickCount, $"Speaks for {name} now, in the place of {gone}");
    }

    private void Judge(Town t, School s, CreedDef def, string lineage, string what, double verdict)
    {
        double now = s.Standing[lineage] = Math.Clamp(s.Standing.GetValueOrDefault(lineage) + verdict, -2, 2);
        if (s.Teachings.Find(x => x.Lineage == lineage) is { } old)
        {
            if (old.Spared == verdict > 0) { old.Renewed = TickCount; return; }
            if (old.Spared == now > 0 && now != 0) return;
            s.Teachings.Remove(old);
            _lastTeaching = 0;
            if (Math.Abs(now) < 1) { if (s == Ruling) Record(News("teaching gone", 2, Importance.Normal, Importance.Minor), $"The temple of {t.Name} has taken back what it said about {KindName(lineage).Plural()}. {Pun(["Nobody has asked why, and that was kind", "It has been explained as a question of handwriting", "The sentence is still on the wall, and somebody has put a cupboard in front of it"])}"); return; }
        }
        // The first rules come quickly. Later on they want to see it twice.
        if (Math.Abs(now) < (s.Teachings.Count >= 2 ? 1.5 : 1) || s.Teachings.Count >= 5 || _lastTeaching > 0 && DaysSince(_lastTeaching) < 5 || !def.Teachings.TryGetValue(what, out string? rule) || Content.Lineages.Find(l => l.Id == lineage).Members is not { } kin || kin[0].Untouchable) return;
        var teaching = new Teaching { Lineage = lineage, Spared = now > 0, Text = FillIn(rule, CreedWords(lineage)), Since = TickCount, Renewed = TickCount };
        s.Teachings.Add(teaching);
        _lastTeaching = TickCount;
        if (s != Ruling) { Record(Importance.Minor, $"{def.Short.Capital()} in {t.Name} has a rule of its own now: {teaching.Text}"); return; }
        Record(News(teaching.Spared ? "teaching spared" : "teaching hunted", 2), $"A new sentence stands on the wall of the temple of {t.Name}: {teaching.Text}{(teaching.Spared && Shrine(t, lineage, what, dice: DiceFor(1, 85)) ? $". {Pun([$"Beside the temple stands a small shrine for {KindName(lineage).Plural()}, and somebody has already put something to eat in front of it", $"There is a small shrine beside the temple too. The mason has never seen {A(KindName(lineage))} from close by, and it shows", $"A shrine has been put up as well, not a large one. It is about the size of {A(KindName(lineage))}, if it sits"])}" : "")}");
    }

    // ---- What follows from it ----

    public const string ShrineKind = "shrine_";

    /// <summary>A stone with one of them on it, close to the temple.</summary>
    private bool Shrine(Town t, string lineage, string what, Rng dice)
    {
        if (t.Plan == null || t.Things.Exists(o => o.Kind == ShrineKind + lineage) || t.Things.Count(o => o.Kind.StartsWith(ShrineKind, StringComparison.Ordinal)) >= 6 || t.Buildings.Find(b => b.Kind == "temple") is not { } temple) return false;
        var near = new List<(int X, int Y)>();
        for (int y = temple.Y - 1; y <= temple.DoorY + 6; y++)
            for (int x = temple.X - 6; x <= temple.X + temple.W + 5; x++)
                if (InPlan(x, y) && Surface[y * W + x] == Ground.Grass && !Rock[y * W + x] && Uses()[y * W + x] is not (Use.Street or Use.Lot) && !t.Plan.Graveyard.Has(x, y) && !t.Things.Exists(o => Dist(o.X, o.Y, x, y) < 2)) near.Add((x, y));
        near = near.OrderBy(p => Dist(p.X, p.Y, temple.DoorX, temple.DoorY + 1)).ThenBy(p => p.Y * W + p.X).ToList();
        foreach (var (x, y) in near.Take(20))
        {
            string text = $"Shrine for {KindName(lineage).Plural()}\n{(what switch { "blow" => "For those who were in the way", "gift" => "For those who were given something, and we would like to know why", "making" => "For those who came out of nothing", "return" => "For those who came back", _ => "Somebody keeps it clean" })}";
            if (Put(t, ShrineKind + lineage, x, y, 1, text) == null) continue;
            TownChanged();
            return true;
        }
        return false;
    }

    /// <summary>What the ruling school teaches counts for the guild.</summary>
    private void RuleOfTheTemple(Town t, Rng dice)
    {
        if (Ruling is not { } r) return;
        foreach (var s in Schools)
            foreach (var x in s.Teachings.Where(x => DaysSince(x.Renewed) > 2 * Def.DaysPerYear).ToList())
            {
                s.Teachings.Remove(x);
                s.Standing.Remove(x.Lineage);
                bool stone = t.Things.Exists(o => o.Kind == ShrineKind + x.Lineage);
                if (s == r) Record(Importance.Minor, $"Nobody in {t.Name} talks about {KindName(x.Lineage).Plural()} at the temple any more{(stone ? ". The shrine is still there. People put something in front of it when nobody is looking, and do not know what for" : "")}");
            }
        if (_ruling != r.Id)
        {
            if (_ruling != "" && Schools.Find(s => s.Id == _ruling) is { Ended: false } old && CreedOf(old) is { } was && CreedOf(r) is { } now)
            {
                var turned = r.Teachings.Find(x => old.Teachings.Exists(o => o.Lineage == x.Lineage && o.Spared != x.Spared));
                Record(News("temple turns", 2), $"In {t.Name} more people listen to {now.Short} than to {was.Short} now, and the key of the temple has changed hands{(turned != null ? $". {(turned.Spared ? $"{KindName(turned.Lineage).Plural().Capital()} are not hunted any more. They have not been told" : $"{KindName(turned.Lineage).Plural().Capital()} are hunted again. They have not been told")}" : "")}");
            }
            _ruling = r.Id;
        }
        foreach (var x in r.Teachings)
        {
            int living = Content.Lineages.Find(l => l.Id == x.Lineage).Members?.Sum(m => Population[m.Index]) ?? 0;
            if (x.Spared)
            {
                // Two days at a time, so that it ends with the teaching.
                if (t.Protected.GetValueOrDefault(x.Lineage) < TickCount + Def.TicksPerDay) t.Protected[x.Lineage] = TickCount + 2L * Def.TicksPerDay;
                t.Quests.RemoveAll(q => q.TakenBy == null && q.Kind == QuestKind.Hunt && q.Target == x.Lineage);
                // When the temple grows, a shrine can be in the way. It comes back.
                if (dice.Chance(0.06)) Shrine(t, x.Lineage, "", dice);
            }
            else if (living >= 20 && t.Known.TryGetValue(x.Lineage, out var known) && !t.Protected.ContainsKey(x.Lineage) && t.Quests.Count < 12 && !t.Quests.Exists(q => q.Kind == QuestKind.Hunt && q.Target == x.Lineage) && dice.Chance(0.22))
            {
                var kin = Content.Lineages.Find(l => l.Id == x.Lineage).Members!;
                double worth = kin.Max(m => m.Tier == 0 ? m.Attributes.Strength : 0);
                int n = kin.Max(m => m.Tier == 0 ? m.BodyEnergy : 0) < 25 ? dice.Between(5, 10) : dice.Between(3, 5);
                t.Quests.Add(new Quest { Kind = QuestKind.Hunt, Target = x.Lineage, Needed = n, Floor = WhereMost(o => o.Species.Lineage == x.Lineage, Math.Clamp(known.DeepestFloor, 1, t.DeepestKnown)), Rank = Math.Clamp((int)(worth / 5), kin.Exists(m => m.Colony != null) ? 2 : 0, 4), Reward = n * (3 + worth * 1.2), Expires = TickCount + 15L * Def.TicksPerDay, Text = $"Hunt {n} {KindName(x.Lineage).Plural()}, for the temple" });
                TempleQuests++;
            }
        }
    }
    public int TempleQuests { get; private set; }

    /// <summary>A kind that is spared has a day of its own, once it has been for a year.</summary>
    private IEnumerable<(string Key, FeastDef Value)> CreedFeasts()
    {
        if (Town == null || Ruling is not { } r || CreedOf(r) is not { } creed) yield break;
        var taken = Content.Buildings.SelectMany(b => b.Feasts.Values).Select(f => f.Day).ToHashSet();
        foreach (var x in r.Teachings.Where(x => x.Spared && DaysSince(x.Since) >= Def.DaysPerYear - 1).Take(2))
        {
            int day = (int)(x.Since / Def.TicksPerDay % Def.DaysPerYear) + 1;
            while (!taken.Add(day) && taken.Count < Def.DaysPerYear) day = day % Def.DaysPerYear + 1;
            string many = KindName(x.Lineage).Plural(), one = KindName(x.Lineage), big = string.Join(' ', one.Split(' ').Select(w => w.Capital()));
            yield return ($"creed {x.Lineage}", new FeastDef
            {
                Name = $"Day of the {big}", When = $"on the Day of the {big}", Day = day, From = 17, Until = 20, Place = "temple", Reason = $"says something nice about {many}",
                Description = $"{creed.Short.Capital()} has a sentence about {many} on the wall. Once a year it is read aloud.",
                Begins = InTurn(Mark(x.Lineage),
                [
                    $"For the first time {{town}} has kept the Day of the {big}. The sentence about {many} was read aloud, and then nobody knew what comes next, so there was cake",
                    $"Day of the {big} in {{town}}. A child was dressed up as {A(one)} and did not want to be anything else afterwards",
                    $"Day of the {big} in {{town}}. Somebody had carried a bowl of soup down to the first floor for them. The bowl came back empty, and nobody asked further",
                    $"Day of the {big} in {{town}}. {{people}} people came, and each of them had known somebody who had once been let go by {A(one)}",
                    $"Day of the {big} in {{town}}. The guild came late and stood at the back, because of the work it does on other days",
                    $"Day of the {big} in {{town}}. It rained, and the priest called it a comment",
                    $"Day of the {big} in {{town}}. Two people have become friends in the queue for the cake, and have missed the sentence about {many}",
                ]),
                Lives = [$"Was at the temple on the Day of the {big}, and stood beside somebody who sang every word wrong and very loudly", $"Said something nice about {many}, because it was the day for it, and found that it was true"],
                Soon = [$"The Day of the {big} is coming. The temple asks for cake, and for good memories of {many}, as far as there are any."],
                After = [$"The Day of the {big} was kept without a single {one}. They had been invited."],
            });
        }
    }

    /// <summary>The first one is always the first. The others begin somewhere else for every kind.</summary>
    private static List<string> InTurn(int start, string[] all) => [all[0], .. Enumerable.Range(0, all.Length - 1).Select(i => all[1 + (i + (start & 0xff)) % (all.Length - 1)])];

    // ---- Silence, belief and disbelief ----

    private void SilenceDay(Town t, Rng dice)
    {
        double years = DaysSince(_lastSign) / Def.DaysPerYear;
        int open = Schools.Count(s => !s.Ended);
        if ((int)years > _silentYears)
        {
            _silentYears = (int)years;
            // Those who wait for something, and those who are glad that nothing comes.
            if (_silentYears >= 3 && open == 0 && Priest is { } p) Found(t, p, dice, null, quiet: true);
            else if (_silentYears >= 6 && open == 1 && Schools.Find(s => !s.Ended) is { } one && CreedOf(one)?.Quiet == true && Doubter(t, one, dice) is { } doubter) Found(t, doubter, dice, one);
            else if (_silentYears == 1 && Priest is { } preacher)
                Tell(News("silence", 2, Importance.Normal, Importance.Minor), Ruling is { } r && CreedOf(r) is { Silence.Count: > 0 } d ? $"There has been no sign for a year. {dice.Pick(d.Silence)}, they say at the temple of {t.Name}"
                    : Signs.Count == 0 ? $"A year has gone by in {t.Name} without a sign from the One Who Looks. {preacher.FullName} has preached about it, not for long, and then everybody looked up for a while" : $"There has been no sign for a year. {preacher.FullName} has dusted the wall with the sentences on it, all the same", preacher);
            else if (_silentYears % 5 == 0 && Ruling is { } r2 && CreedOf(r2) is { Silence.Count: > 0 } d2) Record(News("long silence", 2, Importance.Normal, Importance.Minor), $"{Years(_silentYears).Capital()} without a sign. {dice.Pick(d2.Silence)}, they say at the temple of {t.Name}");
        }
        // Whoever waits long enough sees something.
        if (years < 1 || open == 0 || !dice.Chance(0.6 / Def.DaysPerYear)) return;
        var seen = Content.Lineages.Where(l => t.Known.ContainsKey(l.Id) && l.Id is not ("people" or "plant" or "elemental" or "spirit" or "mimic") && !l.Members[0].Undead && !l.Members[0].Untouchable && l.Members.Sum(m => Population[m.Index]) >= 20).Select(l => l.Id).ToList();
        if (seen.Count == 0) return;
        string lineage = dice.Pick(seen);
        // Not the same loaf of bread every year.
        var ways = Omens(t, A(KindName(lineage)));
        var fresh = Enumerable.Range(0, ways.Length).Where(i => !Signs.TakeLast(6).Any(s => s.What == "omen" && Omens(t, A(KindName(s.Lineage)))[i] == s.Text)).ToList();
        TakeAsSign(t, "omen", lineage, ways[dice.Pick(fresh)], dice, true);
    }

    private static string[] Omens(Town t, string kind) =>
    [
        $"On a loaf of bread from this morning there was the face of {kind}", $"{kind.Capital()} has sat on the top step for an hour and looked at the temple", $"At noon the shadow of the temple looked like {kind}",
        $"All chickens of {t.Name} have turned their heads to the stairs at the same time. {kind.Capital()} was sitting there", $"The priest has dreamed of {kind} that wanted to say something, and was then very polite about it", $"A potato has been found that looks exactly like {kind}. It is going round",
        $"The bell of the temple has rung in the night. On the rope there was a tooth mark of {kind}", $"{kind.Capital()} has walked past a whole party of the guild and has nodded",
    ];

    private void ShareDay(Town t, Rng dice)
    {
        bool silent = DaysSince(_lastSign) > Def.DaysPerYear;
        foreach (var s in Schools.Where(s => !s.Ended).ToList())
        {
            var def = CreedOf(s);
            double drift = (dice.NextDouble() - 0.5) * 0.008 + (def?.Likes switch { "silence" => silent ? 0.0012 : -0.001, "sign" => silent ? -0.0002 : 0.001, _ => silent ? -0.0022 : 0.0002 });
            if (def?.Quiet == true && !silent) drift -= 0.0015;
            s.Share = Math.Clamp(s.Share + drift, 0, 0.9);
            if (def != null && s.Share >= 0.04) continue;
            s.EndedTick = TickCount;
            s.Teachings.Clear();
            (Discord, _discordStage) = (0, 0);
            if (def != null) Record(News("school ends", 3, Importance.Major), FillIn(def.Ended, CreedWords("", s.HeadName)));
        }
        // Nobody can believe two things at once.
        double all = Schools.Sum(s => s.Ended ? 0 : s.Share);
        if (all > 0.92) foreach (var s in Schools) s.Share *= 0.92 / all;
    }

    private void DiscordDay(Town t, Rng dice)
    {
        var two = Schools.Where(s => !s.Ended && s.Share >= 0.1).OrderByDescending(s => s.Share).ToList();
        if (two.Count < 2) { Discord = Math.Max(0, Discord - 0.01); return; }
        if (_peaceSince > 0 && DaysSince(_peaceSince) < 3 * Def.DaysPerYear) { Discord = Math.Min(Discord, 0.2); return; }
        Discord = Math.Min(1, Discord + 0.0015 + 0.003 * dice.NextDouble());
        string a = CreedOf(two[0])!.Short, b = CreedOf(two[1])!.Short;
        int stage = Discord >= 1 ? 3 : Discord >= 0.66 ? 2 : Discord >= 0.33 ? 1 : 0;
        if (stage <= _discordStage) return;
        _discordStage = stage;
        if (stage == 1) Record(News("discord", 2, Importance.Normal, Importance.Minor), Pun(
        [
            $"In the temple of {t.Name} {a} sits on the left now and {b} on the right. The middle is empty, and is swept by both",
            $"{a.Capital()} and {b} do not sing the same verses in {t.Name} any more, but still at the same time",
            $"At the inn of {t.Name} one is asked now whether one belongs to {a} or to {b}, before one is asked what one would like to drink",
        ]));
        else if (stage == 2)
        {
            Record(News("discord line", 2, Importance.Major), Pun(
            [
                $"Somebody has drawn a line of chalk through the temple of {t.Name}. {a.Capital()} says that it was {b}, {b} says that it was {a}, and both of them keep it fresh",
                $"{b.Capital()} has carried its chairs out of the temple of {t.Name} and prays in front of the door. It rains a good deal on that side",
                $"The bell of the temple of {t.Name} is rung twice every evening now, once by {a} and once by {b}. The dogs are against both",
            ]));
            Fallout(t, dice, 3);
        }
        else TempleFight(t, two[0], two[1], a, b, dice);
    }

    /// <summary>Friends of different belief stop talking to each other. Those who have made up again are glad of it for a long time.</summary>
    private void Fallout(Town t, Rng dice, int most)
    {
        foreach (var c in Townspeople(t))
            if (most > 0 && NotesOf(c) is { Friend: not 0, QuarrelSince: 0 } n && c.Id < n.Friend && FindCreature(n.Friend) is { Alive: true } o && _lives.TryGetValue(o.Id, out var m) && m.Friend == c.Id && BeliefOf(c) is { } x && BeliefOf(o) is { } y && x != y)
            {
                most--;
                n.QuarrelSince = m.QuarrelSince = TickCount;
                Live(c, ["Has stopped talking to {0}, because of {1}. It is about something that neither of them has ever seen", "Has told {0} the truth about {1}, and has gone home alone"], First(o), y.Short);
                Live(o, ["{0} does not come by any more. It is because of {1}, and because somebody laughed", "Has told {0} that {1} is nonsense, and has regretted the word since. Not the rest"], First(c), x.Short);
            }
    }

    private void TempleFight(Town t, School a, School b, string one, string other, Rng dice)
    {
        TempleFights++;
        (Discord, _discordStage, _peaceSince) = (0, 0, TickCount);
        // Candles are not a good weapon. Once in the history of a town they are too good.
        if (TempleFights == 1 && DiceFor(a.Head, 90).Chance(0.45) && t.Buildings.Find(x => x is { Kind: "temple", State: BuildingState.Standing, Burnt: false }) is { } temple)
        {
            Record(Importance.Historic, $"In {t.Name} {one} and {other} have thrown candles at each other, in the temple, among all the paper");
            SetOnFire(t, temple);
            Record(Importance.Major, $"There was only one chain of buckets at the temple of {t.Name}, and nobody asked who stood in it. In the morning {a.HeadName} and {b.HeadName} sat on the same step, both of them black in the face, and shared an apple");
        }
        else Record(News("temple fight", 2), Pun(
        [
            $"In the temple of {t.Name} {one} and {other} have fought, with hymn books. It ended when somebody was hit by the right page and began to read it aloud. They have agreed on a common soup, for the time being",
            $"{one.Capital()} and {other} wanted to settle it for good in {t.Name}, on the square, one against one. {a.HeadName} came, and {b.HeadName} came, and it began to rain, and there was only one umbrella",
            $"{one.Capital()} and {other} have shouted at each other in {t.Name} until both had lost their voices. In the silence somebody laughed, and nobody knows any more on which side",
        ]));
        foreach (var s in new[] { a, b }) if (FindCreature(s.Head) is { Alive: true } h) { h.Log(TickCount, $"Made peace with {(s == a ? b : a).HeadName}. They do not agree about anything, but now they do it together"); NotesOf(h).LastEntry = TickCount; }
    }

    /// <summary>For the paper: what is said at the temple at the moment, or null.</summary>
    private string? TempleColumn(long since, Rng dice)
    {
        if (Signs.Count == 0 || Signs[^1].Tick <= since || Signs[^1].Readings.Count == 0) return null;
        var s = Signs[^1];
        var said = s.Readings.OrderBy(r => r.Key, StringComparer.Ordinal).Select(r => $"{Content.Creeds.Find(c => c.Id == r.Key)?.Short.Capital() ?? "The temple"}: \"{r.Value}.\"").ToList();
        return $"{s.Text}. {string.Join(" ", said)}{(said.Count > 1 ? " " + dice.Pick(new[] { "We print both, and have moved the desk away from the window.", "The editor has no opinion, and would like to keep it.", "Letters about this are read, but not answered." }) : "")}";
    }
}
