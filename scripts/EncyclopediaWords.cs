using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using IsekaiSim;

namespace IsekaiDungeon;

/// <summary>
/// Turns the numbers of the content files into plain words.
/// Everything is looked up by name, so a new effect or deed never breaks the encyclopedia: it simply appears under its own name.
/// </summary>
public static class EncyclopediaWords
{
    public static string Num(double v) => v.ToString(Math.Abs(v) >= 100 ? "0" : Math.Abs(v) >= 10 ? "0.#" : "0.##", CultureInfo.InvariantCulture);
    private static string Percent(double v) => $"{Num(Math.Abs(v) * 100)}%";
    private static string Sign(double v) => v < 0 ? "-" : "+";

    /// <summary>"strong_kills" or "StrongKills" become "strong kills".</summary>
    public static string Plain(string name)
    {
        var sb = new System.Text.StringBuilder();
        for (int i = 0; i < name.Length; i++)
        {
            char c = name[i];
            if (char.IsUpper(c) && i > 0 && char.IsLower(name[i - 1])) sb.Append(' ');
            sb.Append(c == '_' ? ' ' : char.ToLowerInvariant(c));
        }
        return sb.ToString();
    }

    public static string Upper(string s) => s == "" ? s : char.ToUpperInvariant(s[0]) + s[1..];

    /// <summary>What a spell does, in one sentence.</summary>
    public static string Spell(ActiveDef a, Content content)
    {
        string element = a.Element == Element.None ? "" : $"{Plain(a.Element.ToString())} ";
        string Kinds(IEnumerable<string> ids) => List(ids.Select(id => Plural((content.Species.Find(s => s.Id == id)?.Name ?? Plain(id)).ToLowerInvariant())), "or");
        return a.Kind switch
        {
            ActiveKind.Bolt => $"Throws a {element}bolt at an enemy up to {a.Range} tiles away. Base power {Num(a.Power)}, more with magic and skill level.",
            ActiveKind.Blast => $"A burst of {(element == "" ? "force" : element.Trim())} up to {a.Range} tiles away, which hits everyone within {Of(a.Radius, "tile", "tiles")} of the target. Base power {Num(a.Power)}.",
            ActiveKind.Heal => $"Heals itself or its kin within {a.Range} tiles. Base power {Num(a.Power)}, more with magic and skill level.",
            ActiveKind.Ward => $"A shield of {(element == "" ? "mana" : element.Trim())} that takes {Num(a.Power)} damage and more, for itself or a friend within {a.Range} tiles.",
            ActiveKind.RaiseDead => $"Raises a corpse within {a.Range} tiles as an undead servant.",
            ActiveKind.Summon => $"Calls {Kinds(a.Summons)} for {Of(a.Days, "day", "days")}. The higher the skill, the stronger the one who comes.",
            ActiveKind.Tame => $"Can win over {(a.Tames.Count == 0 ? "wild creatures" : Kinds(a.Tames))} within {a.Range} tiles.",
            _ => $"{Upper(Plain(a.Kind.ToString()))}, reaches {a.Range} tiles, power {Num(a.Power)}.",
        };
    }

    public static string Plural(string name)
    {
        if (name == "" || name is "people" or "undead" || name.EndsWith('s')) return name;
        return IsekaiSim.TextTools.Plural(name);
    }

    public static string List(IEnumerable<string> parts, string last = "and")
    {
        var p = parts.ToList();
        return p.Count switch { 0 => "", 1 => p[0], _ => $"{string.Join(", ", p.Take(p.Count - 1))} {last} {p[^1]}" };
    }

    // ---- Effects ----

    /// <summary>One effect, such as "+4% chance to dodge".</summary>
    public static string Effect(string stat, double v) => stat switch
    {
        "MaxHp" => $"{Sign(v)}{Percent(v)} health",
        "MaxMana" => $"{Sign(v)}{Percent(v)} mana",
        "Regeneration" => $"{Sign(v)}{Percent(v)} healing speed",
        "Hunger" => v < 0 ? $"needs {Percent(v)} less food" : $"needs {Percent(v)} more food",
        "Xp" => $"{Sign(v)}{Percent(v)} experience",
        "CorpseFood" => $"{Sign(v)}{Percent(v)} food from corpses",
        "ManaFood" => $"{Sign(v)}{Percent(v)} food from mana",
        "Sight" => $"sees {Num(Math.Abs(v))} {(Math.Abs(v) == 1 ? "tile" : "tiles")} {(v < 0 ? "less far" : "farther")}",
        "Armor" => $"{Sign(v)}{Num(Math.Abs(v))} armour",
        "Dodge" => $"{Sign(v)}{Percent(v)} chance to dodge",
        "Stealth" => v < 0 ? $"{Percent(v)} easier to see" : $"{Percent(v)} harder to see",
        "PoisonResistance" => $"{Sign(v)}{Percent(v)} poison resistance",
        "FireResistance" => $"{Sign(v)}{Percent(v)} fire resistance",
        "Acid" => $"{Sign(v)}{Num(Math.Abs(v))} poison for whoever bites it",
        "Venom" => $"{Sign(v)}{Num(Math.Abs(v))} poison with every hit",
        "Craft" => $"{Sign(v)}{Percent(v)} quality of what it makes",
        "SpellPower" => $"{Sign(v)}{Percent(v)} power of spells",
        "UndeadWard" => $"{Sign(v)}{Percent(v)} protection from undead",
        "Fear" => $"looks {Percent(v)} {(v < 0 ? "weaker" : "stronger")} to hunters",
        "Leadership" => $"{Sign(v)}{Percent(v)} damage for its kin nearby",
        "Absorb" => $"{Sign(v)}{Percent(v)} chance to take a skill from an eaten body",
        "Dig" => $"{Sign(v)}{Num(Math.Abs(v))} digging power",
        "TrapSense" => $"{Sign(v)}{Percent(v)} of traps noticed in time",
        "Strength" or "Endurance" or "Agility" or "Magic" or "Mind" or "Spirit" or "Speed" or "Damage" => $"{Sign(v)}{Percent(v)} {stat.ToLowerInvariant()}",
        _ => $"{Sign(v)}{Num(Math.Abs(v))} {Plain(stat)}",
    };

    public static string Effects<T>(IEnumerable<KeyValuePair<T, double>> effects, double times = 1) where T : notnull =>
        string.Join(", ", effects.Where(e => e.Value != 0).Select(e => Effect(e.Key.ToString()!, e.Value * times)));

    // ---- Deeds ----

    private static string Of(double n, string one, string many) => $"{Num(n)} {(n == 1 ? one : many)}";
    private static string Times(double n) => n == 1 ? "once" : n == 2 ? "twice" : $"{Num(n)} times";

    /// <summary>What has to be done, such as "kill 60 creatures".</summary>
    public static string Deed(string deed, double n) => deed switch
    {
        "Kills" => $"kill {Of(n, "creature", "creatures")}",
        "StrongKills" => $"kill {Of(n, "opponent", "opponents")} of about equal strength or stronger",
        "Hits" => $"land {Of(n, "hit", "hits")}",
        "Hurt" => $"take wounds worth {Num(n)} times the full health in total",
        "NearDeath" => n == 1 ? "survive a hit that almost kills" : $"survive {Num(n)} hits that almost kill",
        "Dodged" => $"dodge {Of(n, "attack", "attacks")}",
        "Fled" => $"run from danger {Times(n)}",
        "Escaped" => $"escape from a hunter {Times(n)}",
        "Hidden" => $"hide in a burrow {Times(n)}",
        "Poisoned" => $"suffer poison worth {Num(n)} times the full health in total",
        "Burned" => $"suffer burns worth {Num(n)} times the full health in total",
        "Starved" => $"starve for {Of(n, "day", "days")}",
        "CorpsesEaten" => $"eat {Of(n, "whole corpse", "whole corpses")}",
        "MossEaten" => $"eat moss worth {Num(n)} food",
        "ManaDrunk" => $"draw {Num(n)} food from mana",
        "ManaDays" => $"spend {Of(n, "day", "days")} where mana is dense",
        "DeathsWitnessed" => $"see {Num(n)} of their own kind die nearby",
        "Children" => $"have {Of(n, "child", "children")}",
        "Levels" => $"gain {Of(n, "level", "levels")}",
        "SkillsUsed" => $"use spells {Times(n)}",
        "SkillsAbsorbed" => $"absorb {Of(n, "skill", "skills")} from corpses",
        "Followers" => $"lead kin, {Num(n)} in total (each follower nearby counts 1 per day)",
        "Raised" => $"raise {Of(n, "corpse", "corpses")} from the dead",
        "Healed" => $"heal {Times(n)}",
        "TilesDug" => $"dig away {Of(n, "tile", "tiles")} of rock",
        "FoodCarried" => $"carry home {Num(n)} food",
        "CoresAbsorbed" => $"absorb {Of(n, "monster core", "monster cores")}",
        "TrapsSprung" => $"step into {Of(n, "trap", "traps")}",
        "ChestsOpened" => $"open {Of(n, "chest", "chests")}",
        "Reunited" => $"become one with {Of(n, "other part of itself", "other parts of itself")}",
        "ItemsCrafted" => $"make {Of(n, "item", "items")}",
        _ => $"{Plain(deed)}: {Num(n)}",
    };

    /// <summary>The same as an activity, such as "killing".</summary>
    public static string Doing(string deed) => deed switch
    {
        "Kills" => "killing", "StrongKills" => "killing strong opponents", "Hits" => "landing hits", "Hurt" => "being wounded",
        "NearDeath" => "surviving close to death", "Dodged" => "dodging attacks", "Fled" => "running from danger", "Escaped" => "escaping from hunters",
        "Hidden" => "hiding in burrows", "Poisoned" => "being poisoned", "Burned" => "being burned", "Starved" => "starving",
        "CorpsesEaten" => "eating corpses", "MossEaten" => "eating moss", "ManaDrunk" => "feeding on mana", "ManaDays" => "living where mana is dense",
        "DeathsWitnessed" => "seeing its kin die", "Children" => "having children", "Levels" => "gaining levels", "SkillsUsed" => "using spells",
        "SkillsAbsorbed" => "absorbing skills", "Followers" => "leading its kin", "Raised" => "raising the dead", "Healed" => "healing",
        "TilesDug" => "digging", "FoodCarried" => "carrying food home", "CoresAbsorbed" => "absorbing monster cores", "TrapsSprung" => "stepping into traps",
        "ChestsOpened" => "opening chests", "ItemsCrafted" => "making things", "Reunited" => "becoming one with other parts of itself", _ => Plain(deed),
    };

    public static string CoreRank(int rank) => rank switch { <= 0 => "none", 1 => "faint", 2 => "dim", 3 => "clear", 4 => "bright", 5 => "radiant", _ => "sovereign" };

    public static string Rarity(Rarity r) => r.ToString().ToLowerInvariant();

    public static string Slot(ItemSlot s) => s == ItemSlot.Armor ? "armour" : Plain(s.ToString());
}
