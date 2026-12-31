using System.Collections.Generic;
using IsekaiSim;

namespace IsekaiDungeon;

/// <summary>
/// Very few minds notice that they are being watched. Once they have, they talk to whoever is watching.
/// This changes only what is shown, never what happens.
/// </summary>
public static class LooksBack
{
    private static readonly string[] Greetings =
    [
        "You again.", "I know that you are there.", "Do you ever sleep?", "Look at somebody else for once.", "I wondered when you would come back.", "Is it warm where you are?",
        "I have told nobody about you. They would laugh.", "Stay a little. It is quieter when you watch.",
    ];

    public static bool Notices(Creature c) => c.Alive && c.Adult && c.Mind >= 38 && c.Person is not { Job: not "" } && c.Id % 5 == 0;

    public static string Greeting(Creature c, long tick) => Greetings[(int)((uint)(c.Id * 31 + tick / 6000) % Greetings.Length)];

    /// <summary>Its own words instead of the plain entry.</summary>
    public static string Tell(Creature c, long tick, string text)
    {
        string low = text.Length > 1 && !text.StartsWith(c.Name.Split(' ')[0]) ? char.ToLowerInvariant(text[0]) + text[1..] : text;
        var ways = new List<string>
        {
            $"You saw it: {low}.", $"{text}. You did nothing.", $"{text}. Did you like that?", $"I still think of it. {text}.", $"{text}. That was me, in case you were looking elsewhere.",
        };
        if (text.StartsWith("Lost ") || text.Contains("Will not forget")) ways = [$"{text}. Where were you?", $"{text}. You could have done something. I think you can."];
        if (text.StartsWith("Reached level")) ways = [$"{text}. Who counts these? You?"];
        if (text.StartsWith("Learned ")) ways = [$"{text}. You must be bored by now."];
        return ways[(int)((ulong)(tick * 17 + c.Id) % (ulong)ways.Count)];
    }
}
