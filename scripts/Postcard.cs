using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Godot;
using IsekaiSim;

namespace IsekaiDungeon;

/// <summary>A life on one page, as a picture to keep or to send to somebody.</summary>
public partial class Postcard : SubViewport
{
    public static string Folder = ProjectSettings.GlobalizePath("user://pictures");
    private const int Wide = 760;

    private sealed partial class Face : Control
    {
        public Main Main = null!;
        public Creature? Who;
        public Epitaph? Gone;
        public override void _Draw()
        {
            DrawStyleBox(Ui.Box(Ui.Sunken), new Rect2(Vector2.Zero, Size));
            if (Who is { } c) CreatureArt.Draw(Main.Sprites, this, c, Size / 2 + new Vector2(0, 4), c.Species.Tier >= 4 ? 40 : c.Species.Tier == 3 ? 48 : 64, 1, 1, false);
            else if (Gone is { } e) Main.Sprites.Draw(this, e.SpeciesId, Size / 2 + new Vector2(0, 4), 56, new Look(0.45f, 0.4f, e.Id, Colors.White, 0), 0.6f);
        }
    }

    /// <summary>Draws the page and saves it. Returns the file, or an empty text if it did not work.</summary>
    public static async System.Threading.Tasks.Task<string> Make(Main main, Creature? c, Epitaph? e)
    {
        if (c == null && e == null) return "";
        var w = main.World;
        string name = c?.Name ?? e!.Name, title = c != null ? c.Title : e!.FullName.Length > e.Name.Length ? e.FullName[(e.Name.Length + 1)..].Replace("the ", "") : "";
        string kind = c != null ? (c.Person != null ? World.Describe(c) : c.Kind.ToLowerInvariant()) : e!.Kind;
        long born = c?.BirthTick ?? e!.Born;
        string Day(long tick) => tick <= 0 ? "before the first year" : w.DateText(tick).Replace("Day", "day").ToLowerInvariant();
        string span = c is { Alive: true } ? $"born {Day(born)}, and still here in {Day(w.TickCount)}" : $"{Day(born)} to {Day(e?.Died ?? c!.DeathTick)}";
        var life = c != null ? World.TellLife(c, 22) : e!.Life.Select(l => (l.Tick, l.Text.Replace(e.FullName, e.Name))).ToList();

        var page = new Postcard { Size = new Vector2I(Wide, 400), RenderTargetUpdateMode = UpdateMode.Always, TransparentBg = false, Disable3D = true };
        main.AddChild(page);
        var back = new PanelContainer { Theme = Ui.Theme, CustomMinimumSize = new Vector2(Wide, 0) };
        back.AddThemeStyleboxOverride("panel", Ui.Box(Ui.Surface with { A = 1 }, 36, 32, 0));
        page.AddChild(back);
        var box = Ui.Gap(new VBoxContainer(), 18);
        back.AddChild(box);
        var head = Ui.Gap(new HBoxContainer(), 22);
        head.AddChild(new Face { ClipContents = true, Main = main, Who = c, Gone = e, CustomMinimumSize = new Vector2(112, 112), SizeFlagsVertical = Control.SizeFlags.ShrinkBegin });
        var words = Ui.Gap(new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill }, 2);
        words.AddChild(Ui.Text(name, 32, Ui.Ink, Ui.SerifBold));
        if (title != "") words.AddChild(Ui.Text($"the {title}", 17, Ui.Soft, Ui.Serif));
        words.AddChild(Ui.Text($"{kind.Capitalize2()}, level {c?.TotalLevel ?? e!.Level}", 15, Ui.Dim));
        words.AddChild(Ui.Text(span.Capitalize2(), 15, Ui.Dim));
        head.AddChild(words);
        box.AddChild(head);

        var sb = new StringBuilder();
        if (c != null) sb.Append(Ui.Safe(w.Portrait(c)) + "\n\n");
        else sb.Append(Ui.Safe($"{(e!.ClassId != "" ? "They" : "It")} {(e.ClassId != "" && e.End.StartsWith("was ") ? "were " + e.End[4..] : e.End)}.") + "\n\n");
        sb.Append("[table=2]");
        foreach (var (tick, text) in life)
        {
            long day = Math.Max(0, tick) / w.Def.TicksPerDay;
            sb.Append($"[cell padding=0,3,18,3][color={Ui.Dim}]{day / w.Def.DaysPerYear + 1}.{day % w.Def.DaysPerYear + 1:00}[/color][/cell][cell expand=1 shrink=false padding=0,3,0,3]{Ui.Blackened(Ui.Safe(text))}[/cell]");
        }
        sb.Append("[/table]");
        var story = Ui.Rich(null, true);
        story.FitContent = true;
        story.ScrollActive = false;
        story.Text = sb.ToString();
        box.AddChild(story);
        box.AddChild(Ui.Text($"{(w.Town != null ? $"The dungeon under {w.Town.Name}" : w.Def.Name)}, world {w.Seed}      Isekai Dungeon Simulator", 12, Ui.Faint));

        // The text needs some frames to know how long it is.
        for (int i = 0; i < 4; i++) await main.ToSignal(main.GetTree(), SceneTree.SignalName.ProcessFrame);
        page.Size = new Vector2I(Wide, (int)Math.Ceiling(back.GetCombinedMinimumSize().Y));
        back.Size = page.Size;
        for (int i = 0; i < 3; i++) await main.ToSignal(main.GetTree(), SceneTree.SignalName.ProcessFrame);
        await main.ToSignal(RenderingServer.Singleton, RenderingServerInstance.SignalName.FramePostDraw);
        string file = "";
        try
        {
            Directory.CreateDirectory(Folder);
            string safe = string.Concat(name.Select(ch => Path.GetInvalidFileNameChars().Contains(ch) ? '_' : ch));
            file = Path.Combine(Folder, $"{safe}, {w.DateText(w.TickCount).ToLowerInvariant()}.png");
            if (page.GetTexture().GetImage().SavePng(file) != Error.Ok) file = "";
        }
        catch (Exception x) when (x is IOException or UnauthorizedAccessException) { file = ""; }
        page.QueueFree();
        return file;
    }
}
