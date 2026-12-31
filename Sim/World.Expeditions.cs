namespace IsekaiSim;

public sealed class ExpeditionLine
{
    public long Tick { get; init; }
    public int Floor { get; init; }
    public string Text { get; init; } = "";
    public int Who { get; init; } = -1;
}

/// <summary>One party about which the whole town talks, from the morning they leave to the evening somebody comes back, or does not.</summary>
public sealed class Expedition
{
    public required int Id { get; init; }
    public string Name { get; init; } = "";
    /// <summary>What they want down there.</summary>
    public string Aim { get; init; } = "";
    public long Since { get; init; }
    public int Target { get; init; }
    /// <summary>The creature they have come for, or -1.</summary>
    public int Wanted { get; init; } = -1;
    public List<int> Crew { get; } = [];
    /// <summary>Who they were when they left: name, class and level.</summary>
    public List<string> Faces { get; } = [];
    public string Inn { get; init; } = "";
    public string Behind { get; init; } = "";
    public List<ExpeditionLine> Way { get; } = [];
    public int Deepest { get; internal set; }
    public List<int> Lost { get; } = [];
    public List<int> Home { get; } = [];
    public bool Turned { get; internal set; }
    public bool Reached { get; internal set; }
    public long Ended { get; internal set; }
    public string Result { get; internal set; } = "";
    public bool Open => Ended == 0;
}

/// <summary>Expeditions: when a party goes deeper than anybody before, or for somebody everybody is afraid of, the town watches them leave.</summary>
public sealed partial class World
{
    public List<Expedition> Expeditions { get; } = [];
    private int _nextExpedition = 1;
    private long _restExpedition;

    public Expedition? CurrentExpedition => Expeditions.Count > 0 && Expeditions[^1].Open ? Expeditions[^1] : null;

    /// <summary>Called when a party leaves the guild.</summary>
    private void SendOff(Party party)
    {
        if (Town is not { } t || CurrentExpedition != null || TickCount < _restExpedition || party.Members.Count < 3) return;
        var wanted = party.Quest is { Kind: QuestKind.Bounty, Wanted: { VictimsOfGuild: >= Feared } w } ? w : null;
        bool deeper = party.TargetFloor > t.DeepestKnown && party.TargetFloor >= 2;
        bool conquest = party.Quest is { Kind: QuestKind.Conquest };
        if (wanted == null && !deeper && !conquest) return;

        // Somebody always stays behind.
        Creature? left = null;
        string link = "";
        foreach (var m in party.Members)
        {
            if (m.Person!.Spouse is { Alive: true } s && !party.Members.Contains(s) && InTown(s)) { (left, link) = (s, m.Name); break; }
            if (left == null && Creatures.Where(c => c.Alive && c.Person != null && InTown(c) && !party.Members.Contains(c) && FeelingFor(c, m) >= Trust).MaxBy(c => FeelingFor(c, m)) is { } friend) (left, link) = (friend, m.Name);
        }
        double force = party.Members.Sum(m => m.Threat0 * Skill(m)), against = wanted != null ? wanted.Threat0 * 1.6 : (4 + party.TargetFloor * 9) * 1.4;
        double odds = force / Math.Max(0.1, force + against);
        var e = new Expedition
        {
            Id = _nextExpedition++, Since = TickCount, Target = party.TargetFloor, Wanted = wanted?.Id ?? -1,
            Name = wanted != null ? $"The Hunt for {wanted.Name}" : conquest ? $"The March of {party.Leader.Name}" : $"{party.Leader.Name} Goes to Floor {party.TargetFloor}",
            Aim = wanted != null ? $"{wanted.FullName} has killed {wanted.VictimsOfGuild} members of the guild. They want to be the last who had to go" : conquest ? "They have not come for bones and moss. They want the core" : $"Nobody has ever come back from floor {party.TargetFloor}. They think that is because nobody has asked nicely",
            Inn = odds > 0.7 ? "At the inn nobody takes a bet against them" : odds > 0.5 ? "At the inn the odds are good, and the beer was free" : odds > 0.35 ? "At the inn they bet on both sides, quietly" : "The innkeeper has asked them to pay in advance, and then has said that it was a joke",
            Behind = left == null ? Pun([
                "Nobody stays behind who would wait for them. The guild clerk has written that down, and then has waited at the window anyway",
                "Nobody stays behind who would wait for them, except for a dog. It is not clear whose dog it is",
                "They have left a box at the inn. If nobody comes for it within a year, the innkeeper may open it. He has already asked how long a year is"]) : Pun([
                $"{left.Name} stays behind, and has asked {link} twice about the rope",
                $"{left.Name} stays behind. {link} got an onion, a bandage and no advice",
                $"{left.Name} stays behind, and has not come to the gate. There was a loaf of bread on {link}'s bag, still warm"]),
        };
        foreach (var m in party.Members)
        {
            e.Crew.Add(m.Id);
            string arm = m.Items.Find(i => i.Def.Slot == ItemSlot.Weapon && i.Name != "") is { } blade ? $", with {blade.Name}" : "";
            e.Faces.Add($"{m.Name}, {m.Person!.Class?.Name.ToLowerInvariant() ?? "adventurer"}, level {m.TotalLevel}{arm}");
            m.Log(TickCount, wanted != null ? $"Has set out to hunt {wanted.FullName}, with half the town at the gate" : $"Has set out for floor {party.TargetFloor}, with half the town at the gate");
        }
        Expeditions.Add(e);
        if (Expeditions.Count > 40) Expeditions.RemoveAt(0);
        BetOnExpedition(e, party, odds);
        ExpeditionsSent++;
        e.Way.Add(new ExpeditionLine { Tick = TickCount, Text = $"Left in the {(Hour < 11 ? "morning" : Hour < 17 ? "afternoon" : "evening")}, {Number(party.Members.Count)} of them, {(Season == 3 ? "in the snow" : (_nextExpedition % 4) switch { 0 => "and somebody waved with a towel", 1 => "and the baker gave them the bread from yesterday for nothing", 2 => "and the children walked with them as far as the first stairs", _ => "and one of them went back for the rope" })}" });
        Record(News("expedition", 6), wanted != null
            ? $"{party.Leader.FullName} and {Number(party.Members.Count - 1)} others have left for {wanted.FullName}. Half of {t.Name} has come to the gate"
            : conquest ? $"{party.Leader.FullName} and {Number(party.Members.Count - 1)} others have left to end the dungeon. The bells of {t.Name} have rung, a little too early perhaps"
            : $"{party.Leader.FullName} and {Number(party.Members.Count - 1)} others want to go to floor {party.TargetFloor}, where nobody has been. Half of {t.Name} has come to the gate", party.Leader);
    }

    public int ExpeditionsSent { get; private set; }

    private void Tell(Expedition e, string text, int floor, int who = -1)
    {
        if (e.Way.Count > 0 && e.Way[^1].Text == text || e.Way.Count > 60) return;
        e.Way.Add(new ExpeditionLine { Tick = TickCount, Floor = floor, Text = text, Who = who });
    }

    /// <summary>Everything the chronicle writes about one of them belongs to their way.</summary>
    private void Report(Expedition e, string text, Creature c)
    {
        if (!e.Crew.Contains(c.Id) || e.Since == TickCount || e.Home.Contains(c.Id)) return;
        foreach (string dull in new[] { " leads ", " bought ", " has returned from", " has completed a quest", " was killed by ", " died of ", " have left ", " merged skills into ", " is the first ", " gained ", " advanced ", "want to go to floor", " has become a " }) if (text.Contains(dull)) return;
        Tell(e, text.Replace(c.FullName, c.Name), FloorNumber(FloorOf(c.Y)), c.Id);
    }

    /// <summary>A few times a day: how far they are.</summary>
    private void ExpeditionTurn()
    {
        if (CurrentExpedition is not { } e || Town is not { } t) return;
        if (e.Wanted > 0 && !e.Reached && Creatures.Find(c => c.Id == e.Wanted) is not { Alive: true }) e.Reached = true;
        int here = 0, down = 0;
        foreach (int id in e.Crew)
        {
            if (e.Lost.Contains(id) || e.Home.Contains(id)) continue;
            var c = Creatures.Find(o => o.Id == id);
            if (c is not { Alive: true })
            {
                if (_elsewhere.Exists(x => x.Who.Id == id)) { e.Lost.Add(id); Tell(e, "One of them was called into another world. Nobody knows how to write that down", e.Deepest); continue; }
                e.Lost.Add(id);
                string name = e.Faces[e.Crew.IndexOf(id)].Split(',')[0];
                Tell(e, $"{name} has fallen", e.Deepest, id);
                continue;
            }
            int floor = FloorNumber(FloorOf(c.Y));
            if (c.Person?.Party == null && InTown(c)) { e.Home.Add(id); continue; }
            here++;
            if (c.Person is { Wounded: true }) down++;
            if (floor > e.Deepest)
            {
                e.Deepest = floor;
                if (floor == e.Target) { e.Reached |= e.Wanted < 0; Tell(e, $"Floor {floor}. {(e.Wanted >= 0 ? "This is where it lives" : "Nobody has been here before")}", floor); }
                else Tell(e, $"Floor {floor}{(BiomeAt(c.Y * W + c.X) is { } b ? $", {b.Name.ToLowerInvariant()}" : "")}. {(e.Lost.Count == 0 ? "Everybody is still there" : $"{Number(e.Crew.Count - e.Lost.Count).Capital()} are left")}", floor);
            }
            if (!e.Turned && c.Person?.Party is { State: PartyState.Returning }) { e.Turned = true; Tell(e, "They have turned round, and are on the way up", floor); }
        }
        if (here > 0 && TickCount - e.Since < 25L * Def.TicksPerDay) return;
        e.Ended = TickCount;
        _restExpedition = TickCount + 8L * Def.TicksPerDay;
        bool won = e.Reached;
        int home = e.Home.Count;
        e.Result = home == 0 ? (here > 0 ? "They have not been seen for so long that the guild has closed the page" : "Nobody has come back")
            : home == e.Crew.Count ? (won ? "All of them have come back, and they have done it" : "All of them have come back. It was not enough, but they are here")
            : $"{Number(home).Capital()} of {Number(e.Crew.Count)} have come back{(won ? ", and they have done it" : "")}";
        SettleWager(WagerKind.Expedition, e.Id, won && home > 0, e.Result, home == 0);
        string crew = $"{e.Faces[0].Split(',')[0]} and the others";
        Record(News(won ? "expedition won" : "expedition lost", 5), home == 0
            ? $"{e.Name}: nobody has come back. {(e.Inn.Contains("bets") || e.Inn.Contains("bet ") ? "Nobody has collected the bets" : "The free beer is not mentioned any more")}"
            : home == e.Crew.Count && won ? $"{e.Name}: all of them are back, and they have done it. {t.Name} did not sleep that night"
            : $"{e.Name}: {char.ToLowerInvariant(e.Result[0])}{e.Result[1..]}. {(home == 1 ? "There were too many chairs at the table" : "They have eaten without saying much")}", Creatures.Find(c => e.Home.Contains(c.Id)));
        if (won && home > 0) foreach (int id in e.Home) if (Creatures.Find(c => c.Id == id) is { Alive: true, Person: not null } hero) GainFame(hero, 6);
    }
}
