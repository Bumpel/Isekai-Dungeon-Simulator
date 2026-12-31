using System.Linq;
using System.Text;
using IsekaiSim;

namespace IsekaiDungeon;

/// <summary>What the temple makes of everything that has no other explanation.</summary>
public partial class TownWindow
{
    private static string ShareText(double share) => share switch { > 0.75 => "nearly everybody", > 0.55 => "more than half of the town", > 0.42 => "about half of the town", > 0.28 => "about a third of the town", > 0.17 => "some streets", > 0.08 => "a few families", _ => "a handful of people" };

    private void Temple(StringBuilder sb, Town t)
    {
        var w = World;
        var open = w.Schools.Where(s => !s.Ended && w.CreedOf(s) != null).OrderByDescending(s => s == w.Ruling).ThenByDescending(s => s.Share).ToList();
        double years = (w.TickCount - w.LastSign) / (double)w.Def.TicksPerDay / w.Def.DaysPerYear;
        string quiet = years < 1 ? "" : (int)years == 1 ? "There has been no sign for a year." : $"There has been no sign for {(int)years} years.";
        sb.Append(Ui.Paint(Ui.Soft, $"In the temple of {Ui.Safe(t.Name)} they pray to the One Who Looks. The prayer has four words: Look, if you like. {(w.Signs.Count == 0 && open.Count == 0 ? "Nobody has ever seen a sign, and so far nobody has made anything of it. The roof has been mended." : quiet)}") + "\n");
        foreach (var s in open)
        {
            var def = w.CreedOf(s)!;
            Ui.Head(sb, Ui.Safe(def.Name), ShareText(s.Share) + (s == w.Ruling && open.Count > 1 ? ", and the key of the temple" : ""));
            sb.Append(Ui.Safe(def.Idea) + "\n");
            string founder = s.Founder == s.HeadName ? $"{Ui.Page(s.Head.ToString(), s.HeadName)} began it, in {w.DateText(s.Since).Replace("Year", "year").Replace("Day", "day")}, and speaks for it to this day." : $"{Ui.Safe(s.Founder)} began it, in {w.DateText(s.Since).Replace("Year", "year").Split(',')[0]}. {Ui.Page(s.Head.ToString(), s.HeadName)} speaks for it now.";
            sb.Append(Ui.Paint(Ui.Dim, founder) + "\n");
            foreach (var x in s.Teachings) sb.Append($"{Ui.Paint(x.Spared ? Ui.Good : Ui.Bad, x.Spared ? "spared" : "hunted")}  {Ui.Paint(Ui.Soft, Main.Links.Make(x.Text))}.\n");
            if (s.Teachings.Count > 0 && s != w.Ruling) sb.Append(Ui.Paint(Ui.Dim, "The guild does not listen to it. Not yet, they say.") + "\n");
        }
        if (open.Count == 2) sb.Append("\n" + Ui.Paint(Ui.Dim, w.Discord > 0.66 ? "The two schools do not greet each other any more." : w.Discord > 0.33 ? "The two schools sit on different sides of the temple." : w.TempleFights > 0 && w.Discord <= 0.2 ? "The two schools get on with each other, since they have fought." : "The two schools still drink from the same well.") + "\n");
        if (w.FaithLimited && w.Devotion >= 0.5) sb.Append(Ui.Paint(Ui.Dim, $"What they believe gives you {w.Devotion:0.#} faith a day.") + "\n");
        if (w.Signs.Count > 0)
        {
            Ui.Head(sb, "What has been seen", "and what they say about it");
            foreach (var s in w.Signs.AsEnumerable().Reverse().Take(12))
            {
                sb.Append($"{Ui.Paint(Ui.Dim, w.DateText(s.Tick).Replace("Year", "Year").Replace(", Day", ", day"))}  {Main.Links.Make(s.Text)}.\n");
                foreach (var (id, said) in s.Readings.OrderBy(r => r.Key != w.Ruling?.Id).ThenBy(r => r.Key, System.StringComparer.Ordinal))
                    sb.Append($"      {Ui.Paint(Ui.Dim, Ui.Safe((Main.Content.Creeds.Find(c => c.Id == id)?.Short ?? "").Capitalize2()) + ":")} {Ui.Paint(Ui.Soft, Ui.Safe(said))}.\n");
            }
        }
        if (w.Schools.Where(s => s.Ended && w.CreedOf(s) != null).ToList() is { Count: > 0 } gone)
        {
            Ui.Head(sb, "What nobody believes any more");
            foreach (var s in gone) sb.Append(Ui.Paint(Ui.Dim, $"{Ui.Safe(w.CreedOf(s)!.Name)}, founded by {Ui.Safe(s.Founder)}, {w.DateText(s.Since).Split(',')[0].ToLowerInvariant()} to {w.DateText(s.EndedTick).Split(',')[0].Split(' ')[1]}") + "\n");
        }
        if (w.UnseenDeeds > 0) sb.Append("\n" + Ui.Paint(Ui.Dim, $"{(w.UnseenDeeds == 1 ? "One thing you have done was" : $"{w.UnseenDeeds} things you have done were")} not seen by anybody who could have told it. The temple knows nothing about {(w.UnseenDeeds == 1 ? "it" : "them")}.") + "\n");
    }
}
