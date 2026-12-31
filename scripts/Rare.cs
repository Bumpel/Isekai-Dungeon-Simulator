using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Godot;
using IsekaiSim;

namespace IsekaiDungeon;

/// <summary>
/// Things that hardly ever happen. Until somebody has seen one, there is only a hint. What has been seen once stays seen, in all worlds.
/// </summary>
public sealed class RareThings(Main main)
{
    private const string File = "user://rare.cfg";
    private sealed record Thing(string Id, string Name, string Hint, string Sign);
    private static readonly Thing[] All =
    [
        new("feud_over", "Peace", "Two of them met, and they were tired", "They were tired."), new("cat_last", "The Ninth Life", "It has been counting", "has used its last life"),
        new("core_past", "A Heart With a Past", "Somebody becomes a place", "has outgrown its body"), new("turned", "The Dungeon Turns Over", "Every map in town is wrong", "has turned over in its sleep"),
        new("second_heart", "The Second Heart", "Two of them beat down there", "has stopped obeying"), new("only_heart", "The Only Heart", "The old one did not defend itself", "is the only heart that is left"),
        new("crown", "A Year Without Killing", "Iron that crumbles", "The iron has crumbled"), new("card", "One of Them", "A vote about somebody with the wrong number of legs", "has a card now: rank F"),
        new("shop", "The Shop Below", "It names a price", "has put a blanket on the ground"), new("last_quest", "Overtime", "Dead, and still on duty", "put a finished quest on the table"),
        new("last_map", "The Last Map", "Something was drawn on the back", "On the back it has drawn where"), new("called", "Called Away", "In the middle of a sentence", "has disappeared in a circle of light"),
        new("back", "Home Again", "Strange clothes, and a story nobody believes", "in strange clothes"), new("whole", "The Whole of It", "All the parts of one thought", "All that was scattered has come together"),
        new("scattered", "Small Lights", "It fell, and did not end", "small lights fly apart"), new("sovereign", "A Crown Nobody Made", "From next door, and here to stay", "has put on a crown that nobody made"),
        new("demon_lord", "The Birds Have Stopped", "Something opens its eyes", "demon lord has awoken"), new("collector", "The Collector", "It has a list, and a good hat", "calm grey figure"),
        new("list_empty", "The List Is Empty", "The book is closed", "The list is empty"), new("cat_collector", "Two Who Know", "They looked at each other for a long time", "have looked at each other for a long time"),
        new("seal", "Behind the Door", "What cannot be killed", "locked it behind a seal"), new("seal_open", "A Beautiful Door", "There was a warning on it", "found a beautiful door"),
        new("orphan", "It Stays", "Dinner that became family", "does not eat it. It stays"), new("face", "Somebody Else", "It dropped something and ran", "dropped the face and ran"),
        new("face_stays", "A Name of Its Own", "The guild argued all night", "It may stay, but under a name"), new("weapon", "It Has Got Up", "The owner fell. It did not", "has got up and walks by itself"),
        new("page", "Read Aloud", "Somebody forgot how, and now it is written down", "is now a page"), new("bird", "On the Market", "It was only ash", "has opened its wings. The bird"),
        new("breath", "One Long Breath", "More than it could hold", "in one long breath"), new("wish", "The Water Said Yes", "Ten coins, and no hope at all", "The water said yes"),
        new("mirror", "The Other One", "Nobody has noticed yet", "somebody came out who looks exactly the same"), new("altar", "A Thank You", "It keeps count", "The stone has thanked"),
        new("invitation", "An Invitation", "Enough have died there", "somebody has taken it for an invitation"), new("ring", "One Evening", "There was music", "for one evening. It came back"),
        new("door", "Not the Way Out", "It stood in the middle of a room", "has opened a door in"), new("devoured", "A Tyrant", "Somebody ate the heart", "has devoured the dungeon core"),
        new("raid", "The Other Way Round", "This time they came up the stairs", "have come home with"), new("lie", "Not a Word of It", "They cheered anyway", "Not a word of it is true"),
        new("tale", "As the Story Goes", "It was only a tale. It was", "has become what people say"), new("traffic", "The Number Is Right", "One was taken, one was sent", "The number is right"),
        new("letters", "The Post", "They have been waiting for it", "whether they have had a letter"), new("full_house", "A Full House", "It counted them twice", "Never before have so many been"),
        new("proud", "Somebody Is Proud", "Something large was paying attention", "Somebody is proud"), new("splinter", "The Splinter", "The short way down is long again", "has got the splinter out"),
        new("city", "The First Stone", "The children of today will see it finished", "The first stone of a city wall"), new("stampede", "Up the Stairs", "The ground trembles", "gone mad with fear and storm up"),
    ];

    private readonly Dictionary<string, string> _seen = [];
    private bool _loaded;
    private int _read;
    private World? _of;

    /// <summary>Reads what is new in the chronicle. "quiet" is for checks: nothing is written down and nothing is said.</summary>
    public void Look(bool quiet)
    {
        if (!_loaded)
        {
            _loaded = true;
            var f = new ConfigFile();
            if (!quiet && f.Load(File) == Error.Ok && f.HasSection("seen")) foreach (string key in f.GetSectionKeys("seen")) _seen[key] = f.GetValue("seen", key).AsString();
        }
        var log = main.World.Chronicle;
        bool first = _of != main.World;
        if (first || _read > log.Count) (_of, _read) = (main.World, 0);
        bool added = false;
        for (; _read < log.Count; _read++)
        {
            if (log[_read].Importance < Importance.Normal) continue;
            foreach (var t in All)
            {
                if (_seen.ContainsKey(t.Id) || !log[_read].Text.Contains(t.Sign)) continue;
                _seen[t.Id] = $"{main.World.DateText(log[_read].Tick).Replace("Day", "day")} of world {main.World.Seed}";
                added = true;
                if (!first && !quiet) main.Tell($"You have seen something rare: {t.Name}", 6);
            }
        }
        if (!added || quiet) return;
        var save = new ConfigFile();
        foreach (var (id, when) in _seen) save.SetValue("seen", id, when);
        save.Save(File);
    }

    public string Page()
    {
        var sb = new StringBuilder();
        Ui.Head(sb, "Things that hardly ever happen", $"{All.Count(t => _seen.ContainsKey(t.Id))} of {All.Length} seen");
        foreach (var t in All)
            sb.Append(_seen.TryGetValue(t.Id, out var when) ? $"{Ui.Paint(Ui.Ink, t.Name)}  {Ui.Paint(Ui.Dim, when)}\n" : Ui.Paint(Ui.Dim, $"{t.Hint}.") + "\n");
        return sb.ToString();
    }
}
