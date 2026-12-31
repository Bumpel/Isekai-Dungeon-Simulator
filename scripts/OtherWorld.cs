using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Godot;
using IsekaiSim;

namespace IsekaiDungeon;

/// <summary>
/// "What if I had done nothing?" The world is remembered as it was before the first touch of a god. On request that other world runs on by itself,
/// beside the real one and as far as this has come, and then the two are compared.
/// </summary>
public sealed class OtherWorld
{
    public static string Folder = ProjectSettings.GlobalizePath("user://other");
    private static string FileOf(World w) => Path.Combine(Folder, $"{w.Seed}_{w.Def.Id}.isekai");

    public long Since { get; private set; } = -1;
    public string What { get; private set; } = "";
    public double Done { get; private set; }
    public bool Running => _task is { IsCompleted: false };
    public List<string>? Differences { get; private set; }
    public long ComparedAt { get; private set; }
    public string Failed { get; private set; } = "";
    private Task? _task;
    private CancellationTokenSource? _stop;
    private World? _of;

    /// <summary>Called right before a god does something. Only the first touch is remembered, everything after it belongs to the same "with you".</summary>
    public void Before(World w, string what)
    {
        if (Knows(w)) return;
        try
        {
            Directory.CreateDirectory(Folder);
            SaveGame.Save(w, FileOf(w));
            (_of, Since, What, Differences, Failed) = (w, w.TickCount, what, null, "");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Failed = e.Message; }
    }

    public bool Knows(World w) => ReferenceEquals(_of, w) && Since >= 0;

    /// <summary>Forgets the old moment, so that the next touch begins a new comparison.</summary>
    public void Forget()
    {
        _stop?.Cancel();
        if (_of != null) try { File.Delete(FileOf(_of)); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        (_of, Since, What, Differences) = (null, -1, "", null);
    }

    /// <summary>Lets the other world run up to the present of this one, in the background.</summary>
    public void Ask(World w)
    {
        if (!Knows(w) || Running) return;
        var here = Glance.Of(w);
        var (content, file, since) = (w.Content, FileOf(w), Since);
        var stop = _stop = new CancellationTokenSource();
        (Done, Differences, Failed) = (0, null, "");
        _task = Task.Run(() =>
        {
            try
            {
                var other = SaveGame.Load(content, file);
                long from = other.TickCount;
                while (other.TickCount < here.Tick)
                {
                    if (stop.IsCancellationRequested) return;
                    other.Tick();
                    if (other.TickCount % 60 == 0) Done = (other.TickCount - from) / (double)Math.Max(1, here.Tick - from);
                }
                var found = Glance.Compare(here, Glance.Of(other), since);
                (ComparedAt, Done, Differences) = (here.Tick, 1, found);
            }
            catch (Exception e) when (e is SaveException or IOException or InvalidOperationException) { Failed = e.Message; }
        });
    }
}

public partial class OtherWorldWindow : GameWindow
{
    protected override string Title => "The other world";
    protected override float Wide => 620;
    private RichTextLabel _text = null!;

    protected override void Build() => _text = Story(true);

    public override void Refresh()
    {
        var o = Main.Other;
        var sb = new StringBuilder();
        string Day(long tick) => World.DateText(tick).Split(", ") is [var y, var d] ? $"{d.ToLowerInvariant()} of {y.ToLowerInvariant()}" : World.DateText(tick);
        string Do(string link, string text) => $"[url={link}][color={Ui.Link}]{text}[/color][/url]";
        if (!o.Knows(World))
        {
            sb.Append("You have not touched this world yet, or not since the game was started. There is only one of it.\n\n");
            sb.Append(Ui.Paint(Ui.Dim, "When you do something as a god, or give your word to somebody, the moment before is kept. After that you can ask here how it would have been without you."));
        }
        else
        {
            sb.Append($"On {Day(o.Since)} you began to take part. {Ui.Paint(Ui.Soft, $"It started with: {Ui.Safe(o.What)}.")}\n\n");
            if (o.Failed != "") sb.Append(Ui.Paint(Ui.Bad, Ui.Safe(o.Failed)) + "\n\n");
            if (o.Running) sb.Append($"Somewhere else it is still that morning, and nobody is looking. The days pass there now, {o.Done * 100:0} of a hundred are over.\n\n" + Do("other:stop", "Never mind"));
            else if (o.Differences is { } found)
            {
                sb.Append($"This is how it would be on {Day(o.ComparedAt)}, if you had done nothing:\n\n");
                if (found.Count == 0) sb.Append("Exactly the same. Not one mouse would be anywhere else.\n\n");
                foreach (string f in found) sb.Append($"{Main.Links.Make(f)}.\n");
                sb.Append('\n');
                if (found.Count > 0) sb.Append(Ui.Paint(Ui.Dim, "Nobody there knows that they are not the real ones. They have the same right to it.") + "\n\n");
                sb.Append(Do("other:ask", "Ask again, up to today") + "     " + Do("other:forget", "Forget it, and begin anew with the next thing I do"));
            }
            else sb.Append(Do("other:ask", "How would it be now, if I had done nothing?") + "\n\n" + Ui.Paint(Ui.Dim, "The other world has to live through every day since then. For a year that takes about half a minute, and this one goes on meanwhile."));
        }
        string text = sb.ToString();
        if (_text.Text != text) _text.Text = text;
    }

    /// <summary>Clicks on "other:" links end here.</summary>
    public void Do(string what)
    {
        var o = Main.Other;
        switch (what) { case "ask": o.Ask(World); break; default: o.Forget(); break; }
        Refresh();
    }
}
