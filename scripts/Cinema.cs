using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using IsekaiSim;

namespace IsekaiDungeon;

/// <summary>
/// For watching with a cup of coffee: looks for the scene that is worth seeing right now, goes there, slows the time down for it,
/// and lets it run again when it is over. Never more than one move in a few seconds.
/// </summary>
public sealed class Cinema(Main main)
{
    public bool On { get; private set; }
    private Creature? _who;
    private double _look, _since, _least;
    private const double Rush = 20;

    public void Toggle()
    {
        On = !On;
        if (!On) { main.SetSpeed(1); main.Tell("The view is yours again", 4); return; }
        (_who, _look, _since, _least) = (null, 0, 99, 0);
        main.SetSpeed(Rush);
        main.Tell("Sit back. The view looks for stories by itself. Key V ends it", 6);
    }

    /// <summary>Any touch of the map gives the view back to the player.</summary>
    public void Stop() { if (On) { On = false; } }

    public void Pass(double delta)
    {
        if (!On || main.Paused) return;
        _since += delta;
        if ((_look -= delta) > 0) return;
        _look = 0.5;
        var scene = Scenes().OrderByDescending(s => s.Score).FirstOrDefault();
        bool over = _who is not { Alive: true } || _since > _least * 2.5 || _since > _least && !Busy(_who);
        if (scene.Who == null || !over && (_since < _least || scene.Score < 14)) { if (over && main.Speed != Rush) main.SetSpeed(Rush); return; }
        if (scene.Who == _who && !over) return;
        if (_since < 4) return;
        (_who, _since, _least) = (scene.Who, 0, scene.Seconds);
        main.Watch.Look();
        main.Show(scene.Who, 26);
        main.SetSpeed(scene.Slow ? 1 : 5);
        main.Tell(scene.Text, Math.Min(9, scene.Seconds));
    }

    private static bool Busy(Creature c) => c.Goal is Goal.Fight or Goal.Hunt or Goal.Flee or Goal.StrikeCore || c.Duel != null || c.EvolvingTo != null;

    private IEnumerable<(double Score, Creature Who, string Text, double Seconds, bool Slow)> Scenes()
    {
        var w = main.World;
        string Kind(Creature c) => c.Person != null ? World.Describe(c) : c.Kind.ToLowerInvariant();
        double Fame(Creature c) => (c.Notable ? 2 : 0) + Math.Min(6, c.TotalLevel / 8.0) + (main.Watch.Has(c) ? 9 : 0) + (w.SagaOf(c.Id) is { Open: true } s ? 3 + Math.Min(4, s.Weight / 30) : 0) + (c.IsKeeper || c.IsGuardian ? 2 : 0);
        foreach (var c in w.Creatures)
        {
            if (!c.Alive || c.Hidden || c.Person is { Resident: true }) continue;
            if (c.Duel is { } duel && duel.Challenger == c) { yield return (12 + Fame(c), c, $"{c.FullName} fights {duel.Holder.FullName} for the post", 14, true); continue; }
            if (c.Goal is Goal.Fight or Goal.Hunt && c.Target is { Alive: true } foe && Math.Abs(foe.X - c.X) <= 6 && Math.Abs(foe.Y - c.Y) <= 6)
            {
                double score = Fame(c) + Fame(foe);
                if (score < 5) continue;
                bool old = c.Memories.Exists(m => m.Id == foe.Id && m.Feeling <= World.Hatred);
                double even = Math.Min(c.Threat, foe.Threat) / Math.Max(0.1, Math.Max(c.Threat, foe.Threat));
                yield return (score * (0.5 + 0.7 * even) + (old ? 6 : 0), c, old ? $"{c.FullName} has not forgotten {foe.FullName}" : $"{c.FullName}, {Kind(c)}, against {foe.FullName}, {Kind(foe)}", 9, true);
            }
            else if (c.EvolvingTo != null && c.EvolvesIn(w) < 60) yield return (5 + Fame(c) + 2 * c.Species.Tier, c, $"{c.FullName} is about to wake up as something else", 9, false);
            else if (c.Person?.Party is { } party && party.Leader == c && party.Members.Count > 1 && w.FloorOf(c.Y) > 0)
            {
                double hurt = party.Members.Average(m => m.Hp / m.MaxHp);
                if (hurt < 0.6) yield return (6 + 8 * (0.6 - hurt) + Fame(c) * 0.5, c, $"{c.FullName} and {party.Members.Count - 1} more are far from home, and hurt", 10, false);
                else yield return (1.5 + Fame(c) * 0.4, c, $"{c.FullName} leads a party over {w.Floors[w.FloorOf(c.Y)].Name}", 8, false);
            }
            else if (main.Watch.Has(c)) yield return (3 + Fame(c) * 0.3, c, w.Portrait(c), 8, false);
        }
        if (w.SomebodyToFollow((int)(w.TickCount / 3000)) is { } quiet) yield return (3.5, quiet.Who, quiet.Why, 9, false);
    }
}
