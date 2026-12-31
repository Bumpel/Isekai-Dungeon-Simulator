using System.Linq;
using Godot;
using IsekaiSim;

namespace IsekaiDungeon;

/// <summary>Cards with one strict rule and one goal, for everyone who finds being a god too easy.</summary>
public partial class CardsWindow : GameWindow
{
    protected override string Title => "Cards for a god";
    protected override float Wide => 560;
    private VBoxContainer _list = null!;
    private string _shown = "";

    protected override void Build() => _list = Scrolling(Ui.Gap(new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill }, 5));
    protected override void Opened() => _shown = "";

    private Label Say(string text, int size = 14, string color = Ui.Soft, Font? font = null)
    {
        var l = Ui.Text(text, size, color, font);
        l.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        l.CustomMinimumSize = new Vector2(Wide - 60, 0);
        _list.AddChild(l);
        return l;
    }

    private void Row(params Button[] buttons)
    {
        var row = Ui.Gap(new HBoxContainer(), 6);
        foreach (var b in buttons) row.AddChild(b);
        _list.AddChild(row);
    }

    public override void Refresh()
    {
        var w = World;
        var (now, wanted) = w.CardProgress;
        // Only built again when something has changed, so that no button disappears under the mouse.
        string key = $"{w.Seed} {w.Card?.Id} {now} {w.Card?.Deeds} {w.CardResults.Count} {(w.Card == null ? Main.Selected?.Id : 0)} {w.TickCount / w.Def.TicksPerDay / (w.Card == null ? 40 : 1)}";
        if (key == _shown) return;
        _shown = key;
        Ui.Clear(_list);
        if (w.Card is { } card && w.CardRules is { } mine)
        {
            Say(mine.Name, 17, Ui.Ink, Ui.SerifBold);
            Say(mine.Rule, 15, Ui.Soft, Ui.Serif);
            double years = (w.TickCount - card.Since) / (double)w.Def.TicksPerDay / w.Def.DaysPerYear;
            Say(mine.Goal switch
            {
                "town_years" => $"{now} of {wanted} years.",
                "kinds_after" => $"{now} peoples are living in the dungeon, {wanted} are needed. {(int)years} of {mine.Years} years have passed.",
                "generations" => $"The house of {card.Founder}: {(w.HouseNow.Count() is 1 ? "one member is" : $"{w.HouseNow.Count()} members are")} alive, in the {now switch { 1 => "first", 2 => "second", 3 => "third", _ => $"{now}th" }} generation. {wanted} are needed.",
                "named_tier" => now == 0 ? "Nobody with a name from you is alive." : $"The best of those you have named has reached tier {now}. Tier {wanted} is needed.",
                _ => $"The best one so far has reached tier {now}. Tier {wanted} is needed.",
            });
            Say(card.Deeds == 0 ? "You have done nothing so far." : $"You have done {TextTools.Counted(card.Deeds, "thing")} so far.", 13, Ui.Dim);
            var back = Ui.Button("Put the card back", "It will not count. Nobody will say anything", () => { w.PutCardBack(); _shown = ""; Refresh(); });
            if (mine.House) Row(Ui.Button("Mark them on the map", "", () => Main.Follow($"mark:{string.Join(",", w.HouseNow.Take(400).Select(c => c.Id))}")), back); else Row(back);
        }
        else
        {
            Say("Take a card if it is too easy to be a god. It stops your hand whenever you want to do something that it forbids. The world itself knows nothing about it.", 15, Ui.Soft, Ui.Serif);
            foreach (var d in Main.Content.Cards)
            {
                _list.AddChild(new HSeparator());
                string problem = w.CardProblem(d, Main.Selected);
                var take = Ui.Button(d.House && Main.Selected is { Alive: true } c && problem == "" ? $"Take it, for the family of {c.FullName}" : "Take it", problem, () => { Main.Tell(w.TakeCard(d.Id, Main.Selected).Text, 5); _shown = ""; Refresh(); });
                take.Disabled = problem != "";
                var row = Ui.Gap(new HBoxContainer(), 6);
                var name = Ui.Text(d.Name, 16, Ui.Ink, Ui.SerifBold);
                name.SizeFlagsHorizontal = SizeFlags.ExpandFill;
                row.AddChild(name);
                row.AddChild(take);
                _list.AddChild(row);
                Say(d.Rule);
                Say(d.Hint, 13, Ui.Dim);
                if (problem != "" && d.House) Say(problem + ".", 13, Ui.Dim);
            }
        }
        if (w.CardResults.Count == 0) return;
        _list.AddChild(new HSeparator());
        Say("What has become of the others", 15, Ui.Ink, Ui.SerifBold);
        foreach (var r in w.CardResults.Take(6))
        {
            Say(r.Text, 14, r.Won ? Ui.Soft : Ui.Dim);
            Row(Ui.Button("Copy it, to show it to somebody", "", () => { DisplayServer.ClipboardSet(r.Text); Main.Tell("Copied", 2); }));
        }
    }
}
