namespace IsekaiSim;

/// <summary>A strict rule and a goal, for a god who likes to make it hard for themselves. See data/cards.</summary>
public sealed class CardDef
{
    public required string Id { get; init; }
    public string Name { get; init; } = "";
    public string Rule { get; init; } = "";
    public string Hint { get; init; } = "";
    /// <summary>The only deeds that are possible. Empty: all of them.</summary>
    public List<GodPower> Allows { get; init; } = [];
    /// <summary>Deeds in one year. -1: as many as one likes.</summary>
    public int MostAYear { get; init; } = -1;
    /// <summary>Only the family of one creature can receive anything.</summary>
    public bool House { get; init; }
    /// <summary>"town_years", "kinds_after", "named_tier", "lineage_tier" or "generations".</summary>
    public string Goal { get; init; } = "";
    public int Amount { get; init; }
    public int Years { get; init; }
    public string Lineage { get; init; } = "";
    public string Won { get; init; } = "";
    public string Lost { get; init; } = "";
}

/// <summary>A card that is being played.</summary>
public sealed class Card
{
    public required string Id { get; init; }
    public long Since { get; init; }
    public int Deeds { get; internal set; }
    internal long YearSince;
    internal int ThisYear;
    /// <summary>The first of the house, and everybody who comes from it, with the number of the generation.</summary>
    public string Founder { get; init; } = "";
    public Dictionary<int, int> House { get; } = [];
    public int Generation { get; internal set; } = 1;
    public int EverInHouse { get; internal set; } = 1;
    internal List<int> Named { get; } = [];
}

/// <summary>How it ended, in a few lines that can be shown to somebody.</summary>
public sealed class CardResult
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public bool Won { get; init; }
    public long Tick { get; init; }
    public string Text { get; init; } = "";
}

/// <summary>Cards change nothing in the world. They only stop the hand of the one who has taken them.</summary>
public sealed partial class World
{
    public Card? Card { get; private set; }
    public List<CardResult> CardResults { get; } = [];
    public CardDef? CardRules => Card == null ? null : Content.Cards.Find(d => d.Id == Card.Id);
    /// <summary>Whom the deed is meant for that is just being tried. Set by the check whether somebody is still alive.</summary>
    [NotSaved] private Creature? _aim;

    /// <summary>Why a card cannot be taken now, or "".</summary>
    public string CardProblem(CardDef d, Creature? c)
    {
        if (Card != null) return "One card at a time";
        if (d.House && (c is not { Alive: true } || c.Species.Untouchable || c.Species.Undead)) return "First select somebody whose family it shall be";
        if (d.Goal == "town_years" && Town == null) return "There is no town here";
        if (d.Goal == "lineage_tier" && Tallest(d.Lineage) is var tall && (tall < 0 || tall >= d.Amount - 1)) return tall < 0 ? $"There are no {KindName(d.Lineage).Plural()} here" : "Somebody has been faster than you";
        return "";
    }

    private int Tallest(string lineage) => Creatures.Where(c => c.Alive && c.Species.Lineage == lineage).Select(c => c.Species.Tier).DefaultIfEmpty(-1).Max();

    public GodAnswer TakeCard(string id, Creature? c = null)
    {
        if (Content.Cards.Find(d => d.Id == id) is not { } def) return No("There is no such card");
        if (CardProblem(def, c) is { Length: > 0 } why) return No(why);
        Card = new Card { Id = id, Since = TickCount, YearSince = TickCount, Founder = def.House ? c!.FullName : "" };
        if (def.House) { Card.House[c!.Id] = 1; c.Log(TickCount, "Had the feeling of being looked at. It was not unpleasant"); }
        return new GodAnswer(true, def.House ? $"From now on you only have eyes for the family of {c!.FullName}" : $"\"{def.Name}\" lies on the table");
    }

    public void PutCardBack() => Card = null;

    /// <summary>What the card says to a deed. Null if it has nothing against it.</summary>
    private string? CardSays(GodPower power)
    {
        var aim = _aim;
        _aim = null;
        if (Card is not { } card || CardRules is not { } def) return null;
        if (def.Allows.Count > 0 && !def.Allows.Contains(power)) return $"Your card \"{def.Name}\" does not allow this";
        if (def.MostAYear == 0) return $"Your card says: {def.Rule.Split('.')[0].ToLowerInvariant()}";
        if (def.MostAYear > 0 && card.ThisYear >= def.MostAYear) return $"Your card allows {(def.MostAYear == 1 ? "one deed" : TextTools.Counted(def.MostAYear, "deed"))} a year. The next one is possible from {DateText(card.YearSince + (long)Def.DaysPerYear * Def.TicksPerDay).ToLowerInvariant()}";
        if (def.House && (aim == null || !InHouse(aim))) return aim == null ? $"Your card is for the family of {card.Founder}, and for nothing else" : $"{aim.FullName} does not belong to the family of {card.Founder}";
        return null;
    }

    public bool InHouse(Creature c) => Card != null && (Card.House.ContainsKey(c.Id) || Card.House.ContainsKey(c.MotherId) || Card.House.ContainsKey(c.FatherId));
    public IEnumerable<Creature> HouseNow => Card == null ? [] : Creatures.Concat(Town?.Folk ?? []).Where(c => c.Alive && Card.House.ContainsKey(c.Id)).OrderBy(c => c.Id);

    private void CardCounts(Creature? c)
    {
        if (Card is not { } card) return;
        card.Deeds++;
        card.ThisYear++;
        if (c != null && CardRules?.Goal == "named_tier") card.Named.Add(c.Id);
    }

    private void CardDay()
    {
        if (Card is not { } card) return;
        if (CardRules is not { } def) { Card = null; return; }
        long year = (long)Def.DaysPerYear * Def.TicksPerDay;
        if (TickCount - card.YearSince >= year) (card.YearSince, card.ThisYear) = (card.YearSince + year, 0);
        if (def.House)
        {
            foreach (var c in Creatures.Concat(Town?.Folk ?? []))
            {
                if (card.House.ContainsKey(c.Id)) continue;
                int parent = Math.Max(card.House.GetValueOrDefault(c.MotherId), card.House.GetValueOrDefault(c.FatherId));
                if (parent == 0) continue;
                card.House[c.Id] = parent + 1;
                card.EverInHouse++;
                if (parent + 1 <= card.Generation) continue;
                card.Generation = parent + 1;
                c.Log(TickCount, $"Is the {Ordinal(card.Generation)} generation after {card.Founder}, and has the same way of looking up");
            }
            // The dead are kept for a while, because a child can be born after its father has died.
            if (card.House.Count > 4000) { var living = Creatures.Concat(Town?.Folk ?? []).Select(c => c.Id).ToHashSet(); foreach (int id in card.House.Keys.Where(id => !living.Contains(id)).ToList()) card.House.Remove(id); }
        }
        var (now, wanted) = CardProgress;
        int years = (int)((TickCount - card.Since) / year);
        bool? won = def.Goal switch
        {
            "town_years" => Town!.Folk.Count < 4 ? false : years >= def.Amount ? true : null,
            "kinds_after" => years >= def.Years ? now >= wanted : null,
            "lineage_tier" => now >= wanted ? true : Tallest(def.Lineage) < 0 ? false : null,
            "generations" => now >= wanted ? true : !HouseNow.Any() ? false : null,
            _ => now >= wanted ? true : null,
        };
        if (won is { } end) EndCard(card, def, end);
    }


    /// <summary>How far it has come, and how far it has to go.</summary>
    public (int Now, int Wanted) CardProgress
    {
        get
        {
            if (Card is not { } card || CardRules is not { } def) return (0, 1);
            int years = (int)((TickCount - card.Since) / Def.TicksPerDay / Def.DaysPerYear);
            return def.Goal switch
            {
                "town_years" => (years, def.Amount),
                "kinds_after" => (Content.Lineages.Count(l => l.Id is not ("people" or "undead") && !l.Members[0].Untouchable && l.Members.Sum(m => Population[m.Index]) > 0), def.Amount),
                "named_tier" => (Creatures.Where(c => c.Alive && card.Named.Contains(c.Id)).Select(c => c.Rung).DefaultIfEmpty(0).Max(), def.Amount),
                "lineage_tier" => (Tallest(def.Lineage) + 1, def.Amount),
                _ => (card.Generation, def.Amount),
            };
        }
    }

    private void EndCard(Card card, CardDef def, bool won)
    {
        int from = (int)(card.Since / Def.TicksPerDay / Def.DaysPerYear) + 1, to = YearNow;
        string world = $"{Def.Name}, world number {Seed}, {(from == to ? $"year {from}" : $"year {from} to {to}")}", deeds = card.Deeds == 0 ? "Not a single deed" : card.Deeds == 1 ? "One deed" : $"{Number(card.Deeds).Capital()} deeds";
        string about = def.House ? $" The house of {card.Founder}: {TextTools.Counted(card.EverInHouse, "member")} in {TextTools.Counted(card.Generation, "generation")}." : Town != null ? $" {Town.Name} has {TextTools.Counted(Town.Folk.Count, "citizen")}, and {TextTools.Counted(Creatures.Count(c => c.Person == null), "creature")} live below it." : "";
        CardResults.Insert(0, new CardResult { Id = def.Id, Name = def.Name, Won = won, Tick = TickCount, Text = $"{def.Name}: {(won ? "won" : "lost")}. {world}. {deeds}.{about} {(won ? def.Won : def.Lost)}." });
        Card = null;
        Record(Importance.Major, won ? "Somebody who only watches has won a bet with themselves. Nobody here knows that there was one" : "Somewhere a card was laid back on the table. Nobody here has heard it");
    }
}
