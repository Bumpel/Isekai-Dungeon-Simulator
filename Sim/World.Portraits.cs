namespace IsekaiSim;

public sealed partial class World
{
    private static readonly string[] AgeWords = ["very young", "young", "in its best years", "getting old", "very old"];

    /// <summary>
    /// Who somebody is, in two or three sentences: what a person who knows it well would say first.
    /// Made only from what has really happened to it, and always the same words for the same life.
    /// </summary>
    public string Portrait(Creature c)
    {
        bool person = c.Person != null;
        string it = person ? "They" : "It", its = person ? "their" : "its", has = person ? "have" : "has", isare = person ? "are" : "is", was = person ? "were" : "was";
        string Pick(params string[] ways) => ways[(int)((uint)(c.Id * 7919) % ways.Length)];
        var first = new List<string>();

        // 1. What it is, and how it stands in life.
        string kind = c.Mask != null ? Describe(c) : person ? c.Person!.Job != "" ? $"{c.Person.Job}" : c.Person.Class?.Name.ToLowerInvariant() ?? "adventurer" : c.Kind.ToLowerInvariant();
        double share = c.LifespanTicks > 0 ? (TickCount - c.BirthTick) / (double)c.LifespanTicks : 0;
        string age = !c.Adult ? "not yet grown up" : c.Species.Undead || c.LifespanTicks <= 0 || share > 1.2 ? "" : AgeWords[share < 0.15 ? 0 : share < 0.35 ? 1 : share < 0.7 ? 2 : share < 0.9 ? 3 : 4].Replace("its", its);
        string mind = c.Mind >= 60 ? Pick("brilliant", "wise beyond its kind") : c.Mind >= 35 ? "clever" : c.Mind <= 3 ? "simple" : "";
        if (person) mind = mind.Replace("its kind", "their kind");
        var how = new List<string>();
        var p = c.Personality;
        if (p.Bravery > 0.8) how.Add(Pick("fearless", "brave to the point of folly")); else if (p.Bravery < 0.2) how.Add(Pick("afraid of nearly everything", "easily frightened"));
        if (p.Curiosity > 0.8) how.Add("endlessly curious"); else if (p.Curiosity < 0.2) how.Add("a creature of habit");
        if (p.Sociability > 0.8) how.Add(Pick("fond of company", "never alone if it can be helped")); else if (p.Sociability < 0.2) how.Add(Pick("best left alone", "a loner"));
        if (mind != "") how.Insert(0, mind);
        if (age != "") how.Insert(0, age);
        string article = "aeiou".Contains(kind[0]) ? "An" : "A";
        first.Add($"{article} {kind}{(how.Count > 0 ? ", " + And(how.Take(3)) : "")}.");

        // 2. The greatest thing about its life.
        double years = (TickCount - c.BirthTick) / (double)(Def.TicksPerDay * Def.DaysPerYear);
        string? great =
            c == DemonLord ? $"{it} {has} taken the throne of the Demon Lord, and the world below holds its breath"
            : Heroes.Contains(c) ? $"{it} {was} called here from another world to end a war that {isare} not {its} own".Replace("war that are", "war that is")
            : Rival?.Body == c ? $"A second heart of the dungeon beats in {its} chest, and {Rival.Floors.Count} floor{(Rival.Floors.Count == 1 ? "" : "s")} listen to it"
            : c.IsGuardian ? $"{it} stand{(person ? "" : "s")} before the dungeon core, and has to answer everyone who comes for it"
            : c.IsKeeper ? $"{FloorText(FloorOf(c.Y)).Capital()} {Pick("belongs to it", "does what it says", "is kept by it")}, and the dungeon itself feeds it"
            : c.Oath != null ? $"{it} died with something undone, and will not rest before it is finished"
            : c.SealedUntil > 0 ? "Somebody was afraid enough of it to shut it behind a door, and to pay for the door"
            : c.Captor != null ? $"{it} {isare} held for ransom, and counts the days"
            : c.Contract is { Alive: true } spirit ? $"{it} {has} a contract with {spirit.Name}, and {(person ? "pay" : "pays")} for it every day"
            : c.CoreRank >= 5 ? $"The core in {its} chest shines through the skin"
            : c.VictimsOfGuild >= 3 ? $"{c.VictimsOfGuild} adventurers never came home because of it, and the guild knows its name"
            : c.PeopleSaved > 0 ? $"{Pick("Somebody in town is alive because of", "There is a family in town that lights a candle for")} {(person ? "them" : "it")}"
            : c.Evolved >= 3 ? $"{it} {has} changed {its} body {c.Evolved} times, and was once {A(c.FormerForms.FirstOrDefault()?.ToLowerInvariant() ?? "something small")}"
            : c.Kills >= 40 ? $"{c.Kills} others have died by {its} {(person ? "hand" : "doing")}"
            : c.Children >= 12 ? $"{c.Children} children carry {its} blood"
            : c.FosterId > 0 ? $"{it} {was} raised by {c.FosterName}, who was of another kind, and {has} never been quite like the others"
            : IsReborn(c) ? $"{it} remember{(person ? "" : "s")} another world, and sometimes {(person ? "dream" : "dreams")} of it"
            : c.Species.Undead && c.FormerForms.Count > 0 ? $"In life it was {A(c.FormerForms[^1].ToLowerInvariant())}"
            : c.Deeds[(int)Deed.Escaped] >= 60 && !c.Species.Rooted ? $"{it} {has} escaped death {c.Deeds[(int)Deed.Escaped]:0} times, mostly by {(c.Species.Lineage switch { "bat" or "crow" or "moth" or "wasp" or "fae" => "flying", "frog" or "rabbit" => "hopping", "slime" => "flowing", "drifter" or "elemental" or "spirit" => "floating", "snake" or "serpent" => "sliding", "turtle" => "waiting", _ => "running" })}"
            : c.Evolved > 0 ? $"{it} {was} {A(c.FormerForms.LastOrDefault()?.ToLowerInvariant() ?? "something else")} before"
            : null;
        if (great != null) first.Add(great + ".");
        else if (c.Species.Description != "" && !person) first.Add(c.Species.Description.IndexOf(". ") is > 0 and int end ? c.Species.Description[..(end + 1)] : c.Species.Description.TrimEnd('.') + ".");

        // 3. What it can do or wants, and whom it cannot forget.
        var best = c.Skills.Where(s => s.Def.Rarity >= Rarity.Rare || s.Level >= 6).OrderByDescending(s => s.Def.Rarity).ThenByDescending(s => s.Level).FirstOrDefault();
        var foe = c.Memories.Where(m => m.Feeling <= Hatred).MinBy(m => m.Feeling);
        var friend = c.Memories.Where(m => m.Feeling >= Trust).MaxBy(m => m.Feeling);
        if (foe != null) first.Add($"{it} {has} not forgotten {foe.Name}.");
        else if (friend != null) first.Add($"{it} would follow {friend.Name} anywhere.");
        else if (best != null) first.Add(best.Level >= 9 ? $"Nobody around here is better at {best.Def.Name}." : $"{it} {has} a gift for {best.Def.Name}.");
        else if (c.EvolvingTo != null) first.Add($"Right now {its} body is becoming something else.");
        else if (c.Alive && c.Energy < c.MaxEnergy * 0.2) first.Add($"Right now {it.ToLowerInvariant()} think{(person ? "" : "s")} only of food.");
        return string.Join(" ", first);
    }

    private static string And(IEnumerable<string> parts) { var l = parts.ToList(); return l.Count < 2 ? string.Concat(l) : $"{string.Join(", ", l.Take(l.Count - 1))} and {l[^1]}"; }
}
