namespace IsekaiSim;

/// <summary>
/// What a skill can do besides changing numbers. Any skill in data/skills can carry one with "rule": "shed_skin".
/// Saves store the number, and one bit of a mask stands for each: only add new ones at the end, and never more than 63.
/// </summary>
public enum SkillRule
{
    None, RearGuard, ScarLesson, MothersCall, BuyMyLife, ShedSkin, Breakblade, WrongNumber, YoungerSelf, NotMe, Eulogy, Martyr, LongSleep,
    EveryStone, LastMemory, BorrowedLevels, LastOfTheLine, SoulSwap, GrandmothersLook, WrongAppraisal, UnfinishedDuel, EchoOfThePlace, DeadAir, SecretWord,
    SharedLife, ReverseLeash, JoinTwoLegends, CloseTheDoor, LivingPocket, MakeRoom, NameEater, SideCharacter, MakersMark,
}

/// <summary>Something that a rule has left on somebody: a change of one value, for a while or for good.</summary>
public sealed class RuleMark
{
    public SkillRule Rule { get; init; }
    public Stat Stat { get; init; }
    public double Value { get; internal set; }
    /// <summary>0 for ever.</summary>
    public long Until { get; init; }
    /// <summary>Whom it has it from.</summary>
    public string From { get; init; } = "";
}

/// <summary>What the rules have to remember about one creature. Null for nearly everybody. Others are stored by id, so that nobody is kept in memory.</summary>
public sealed class RuleState
{
    public List<RuleMark> Marks { get; } = [];
    /// <summary>By rule: when it can be used again.</summary>
    internal Dictionary<int, long> Ready { get; } = [];
    /// <summary>Skills it has given up. They do not come back by themselves.</summary>
    internal HashSet<string> Forgotten { get; } = [];
    internal bool Eager;
    internal int Scars;
    /// <summary>The one who got away, and how often.</summary>
    public int FoeId { get; internal set; }
    public string FoeName { get; internal set; } = "";
    public int Rounds { get; internal set; }
    internal long StandUntil;
    /// <summary>Levels that belong to the System, and the day on which it wants them back.</summary>
    public int Loan { get; internal set; }
    public long LoanDue { get; internal set; }
    /// <summary>Called away from its dinner: where it was, and when it goes back.</summary>
    internal int BackTile;
    internal long BackTick;
    internal int CallerId;
    /// <summary>Carried inside. They are not in the world as long as they are in here.</summary>
    public List<Creature> Inside { get; } = [];
    public int SharedWith { get; internal set; }
    /// <summary>The companion that decides where this one goes, without this one knowing it.</summary>
    internal int LedBy;
    internal bool Leads;
    internal long SleepsUntil, SleepsSince;
    internal int NamesEaten, LineLeft, LineTold;
}

public sealed partial class World
{
    /// <summary>The rule of a skill in plain words, for the player.</summary>
    public static string RuleText(SkillRule rule) => rule switch
    {
        SkillRule.RearGuard => "When its group runs, it stays behind. For fifteen seconds it can hardly be hurt, and all hunters turn to it.",
        SkillRule.ScarLesson => "Learns a skill of whoever has almost killed it. Three times in a life.",
        SkillRule.MothersCall => "When it is in danger, its grown children appear beside it, wherever they were and whatever they have become.",
        SkillRule.BuyMyLife => "When it is losing, it offers what it carries. Most attackers take it and go.",
        SkillRule.ShedSkin => "Leaves an empty skin and all its wounds behind when it is badly hurt. The hunters attack the skin.",
        SkillRule.Breakblade => "When it is losing against somebody strong, it breaks its own weapon for one enormous blow. The more the weapon has killed, the harder it hits.",
        SkillRule.WrongNumber => "In danger it calls for help, and somebody arrives who was busy elsewhere. It is angry, and not always at the right one. Half a day later it is back home, and remembers.",
        SkillRule.YoungerSelf => "In danger it calls itself, as it was before it evolved. The younger one fights for half a day.",
        SkillRule.NotMe => "When it is hurt, its attacker suddenly prefers whoever stands beside it.",
        SkillRule.Eulogy => "Speaks beside its fallen. The body will not rise again, and all who listen find it easier to learn what the dead one knew.",
        SkillRule.Martyr => "If it dies in front of its followers, they stay braver and stronger for the rest of their lives.",
        SkillRule.LongSleep => "When it starves, it lies down and sleeps for one to three years. Nobody can find it until it wakes up.",
        SkillRule.EveryStone => "Stronger and quicker on the floor where it was born, weaker on every other.",
        SkillRule.LastMemory => "Touches a dead relative and sees who did it.",
        SkillRule.BorrowedLevels => "Gives ten levels at once. One year later the System takes fifteen.",
        SkillRule.LastOfTheLine => "Its bloodline has one fixed amount of power, shared by all who are alive. The fewer relatives, the stronger it is.",
        SkillRule.SoulSwap => "At the point of death it changes bodies with its killer. Works once, then the skill is gone.",
        SkillRule.GrandmothersLook => "Fears nobody who was a child on its home floor when it was already grown, and none of them attacks it.",
        SkillRule.WrongAppraisal => "Takes the strong for weak and the weak for strong.",
        SkillRule.UnfinishedDuel => "Whoever has escaped from it again and again becomes its rival. With every meeting both hit each other harder, until one falls.",
        SkillRule.EchoOfThePlace => "In a fight it casts the last spell that somebody else has cast at this place, once in some days.",
        SkillRule.DeadAir => "Nobody can use magic within four steps of it. That includes its healer.",
        SkillRule.SecretWord => "Very strong as long as only one being knows it. Everybody who learns it makes it weaker.",
        SkillRule.SharedLife => "It and its companion take over one skill of each other. If one dies, the other loses half its strength for a year.",
        SkillRule.ReverseLeash => "If it is tamed by somebody with less mind, it goes where it likes, and its master follows.",
        SkillRule.JoinTwoLegends => "Forges two weapons with a name into one that keeps both histories.",
        SkillRule.CloseTheDoor => "When it is chased, it closes the way behind it with rock. Never the last one.",
        SkillRule.LivingPocket => "Swallows a badly hurt friend beside it and carries it out of the fight. Within the same day it comes out again, in better health.",
        SkillRule.MakeRoom => "When all its slots are full, it forgets its least useful skill, and learns the next one twice as fast.",
        SkillRule.NameEater => "Eats the name together with the body. Wherever the dead one stood in the chronicle there is only a black bar, and every name makes it stronger.",
        SkillRule.SideCharacter => "Nobody attacks it before it has attacked them, no bounty is set on it, and the chronicle does not know its name.",
        SkillRule.MakersMark => "No weapon that it has made hurts it or its children.",
        _ => "",
    };

    /// <summary>How a skill is found that no deed teaches. Empty for all others.</summary>
    public static string RuleSource(SkillRule rule) => rule switch
    {
        SkillRule.BorrowedLevels => "The System offers it to somebody who is losing a fight and begs. Rarely, and only to a clear mind.",
        SkillRule.LastOfTheLine => "Comes to the awakened members of a bloodline when half of the family is dead.",
        SkillRule.SecretWord => "Very rarely it is written on the inside of a chest.",
        _ => "",
    };

    /// <summary>What somebody has to do, for the deeds that came with the rules. Empty for all others.</summary>
    public static string RuleDeed(Deed deed, double n) => deed switch
    {
        Deed.WeaponsBroken => $"wear {Times("weapon", n)} down to less than half",
        Deed.LastToLeave => $"leave a lost fight as the last one, {(n == 1 ? "once" : $"{n:0} times")}",
        Deed.HelpersLost => $"lose {Times("creature", n)} that they have summoned",
        Deed.Evolutions => $"evolve {(n == 1 ? "once" : $"{n:0} times")}",
        Deed.DaysTogether => $"spend {Times("day", n)} beside a companion or a master",
        Deed.GrandchildrenEvolved => $"live to see {Times("grandchild", n)} evolve",
        Deed.SoleSurvivor => $"survive {(n == 1 ? "a party" : $"{n:0} parties")} as the only one",
        Deed.NamesEaten => $"eat {Times("body", n)} that had a name",
        Deed.DaysAtHome => $"stay {Times("day", n)} in a row on the floor where they were born",
        Deed.SpellsSurvived => $"survive {Times("spell", n)}",
        Deed.DaysCleverer => $"spend {Times("day", n)} as the companion of somebody with less mind",
        Deed.RivalEscaped => $"let the same enemy escape {(n == 1 ? "once" : $"{n:0} times")}",
        _ => "",
    };

    /// <summary>The same as an activity.</summary>
    public static string RuleDoing(Deed deed) => deed switch
    {
        Deed.WeaponsBroken => "wearing out weapons", Deed.LastToLeave => "leaving lost fights last", Deed.HelpersLost => "losing what it has summoned", Deed.Evolutions => "evolving",
        Deed.DaysTogether => "being together", Deed.GrandchildrenEvolved => "seeing its grandchildren evolve", Deed.SoleSurvivor => "surviving its party", Deed.NamesEaten => "eating those with a name",
        Deed.DaysAtHome => "staying at home", Deed.SpellsSurvived => "surviving spells", Deed.RivalEscaped => "letting the same enemy escape", Deed.DaysCleverer => "being cleverer than its master", _ => "",
    };

    private static string Times(string what, double n) => n == 1 ? $"one {what}" : $"{n:0} {(what == "grandchild" ? "grandchildren" : what.Plural())}";
}
