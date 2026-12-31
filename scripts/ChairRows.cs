using System;
using System.Linq;
using Godot;
using IsekaiSim;

namespace IsekaiDungeon;

/// <summary>The rows about the empty chair in the windows with the rules: whether it is there, and what may be said on it.</summary>
public static class ChairRows
{
    /// <summary>The long list stays closed until somebody asks for it.</summary>
    private static bool _open;

    public static void Close() => _open = false;

    public delegate void RowOf(string name, string note, params (string Text, bool On, Action Set)[] choices);

    public static void Fill(WorldRules r, RowOf row)
    {
        if (Ui.Decrees.Count == 0) return;
        row("The empty chair", "Below the last floor stands an empty chair. Once in many years, somebody very great finds the way down and may change one rule of the whole world, for ever.",
            ("Off", r.ChairOff, () => r.ChairOff = true), ("On", !r.ChairOff, () => r.ChairOff = false));
        if (!r.ChairOff) row("What may be changed there", "Choose the rules that can be changed from the chair.", ($"{Ui.Decrees.Count(d => May(r, d))} of {Ui.Decrees.Count} rules", false, () => _open = true));
    }

    /// <summary>The long list takes the place of all other rows while it is open. True if it is.</summary>
    public static bool List(Container box, WorldRules r, Action again)
    {
        if (!_open) return false;
        var about = Ui.Text("Below the last floor stands an empty chair. Once in many years, somebody very great finds the way down and may change one rule of the whole world, for ever. Which one, is up to them. Which ones are possible, is up to you.", 15, Ui.Soft, Ui.Serif);
        about.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        about.CustomMinimumSize = new Vector2(380, 0);
        box.AddChild(about);
        foreach (bool risky in new[] { false, true })
        {
            box.AddChild(Ui.Text(risky ? "These can turn a world upside down. They are only possible if you allow them." : "These have been tried over many years.", 13, Ui.Dim));
            var flow = new GridContainer { Columns = 3 };
            flow.AddThemeConstantOverride("h_separation", 3);
            flow.AddThemeConstantOverride("v_separation", 3);
            foreach (var d in Ui.Decrees.Where(d => d.Risky == risky))
            {
                var b = Ui.Button(d.Name, $"\"{d.Text}.\"\n{d.Note}", () => { Turn(r, d); again(); }, true);
                b.AddThemeFontSizeOverride("font_size", 13);
                b.Alignment = HorizontalAlignment.Left;
                b.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
                b.SetPressedNoSignal(May(r, d));
                flow.AddChild(b);
            }
            box.AddChild(flow);
        }
        var back = Ui.Button("Back to the other rules", "", () => { _open = false; again(); });
        back.SizeFlagsHorizontal = Control.SizeFlags.ShrinkEnd;
        box.AddChild(back);
        return true;
    }

    private static bool May(WorldRules r, DecreeDef d) => d.Risky ? r.ChairDared.Contains(d.Id) : !r.ChairForbidden.Contains(d.Id);

    private static void Turn(WorldRules r, DecreeDef d)
    {
        var set = d.Risky ? r.ChairDared : r.ChairForbidden;
        if (!set.Remove(d.Id)) set.Add(d.Id);
    }
}
