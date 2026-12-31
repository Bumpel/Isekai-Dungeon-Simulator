using System;
using System.Collections.Generic;
using System.Linq;
using IsekaiSim;

namespace IsekaiDungeon;

/// <summary>The creatures the player cares about. Whatever happens to them is told, even if it is small.</summary>
public sealed class Watch(Main main)
{
    public sealed record Item(long Tick, int Id, string Name, string Text);
    private sealed class One { public Creature Who = null!; public (long, string) Last; public bool Gone; }
    private readonly List<One> _all = [];
    public List<Item> News { get; } = [];
    /// <summary>How much has been heard so far. Grows with every piece of news.</summary>
    public int Heard { get; private set; }
    private const int Most = 40;

    public bool Has(Creature c) => main.World.Watched.Contains(c.Id);
    public IEnumerable<Creature> Living => _all.Where(o => !o.Gone && o.Who.Alive).Select(o => o.Who);

    public void WorldChanged()
    {
        _all.Clear();
        News.Clear();
        foreach (int id in main.World.Watched.ToList())
            if (main.World.FindCreature(id) is { } c) Add(c); else main.World.Watched.Remove(id);
    }

    private void Add(Creature c) => _all.Add(new One { Who = c, Last = c.LifeLog.Count > 0 ? c.LifeLog[^1] : default });

    /// <summary>Begins or stops to care about somebody.</summary>
    public string Toggle(Creature c)
    {
        if (main.World.Watched.Remove(c.Id)) { _all.RemoveAll(o => o.Who == c); return $"{c.Name} is on their own again"; }
        if (_all.Count >= Most) return "That is enough for one pair of eyes. Let somebody go first";
        main.World.Watched.Add(c.Id);
        Add(c);
        return $"You will hear of everything that happens to {c.Name}";
    }

    /// <summary>Collects what is new. Called a few times each second.</summary>
    public void Look()
    {
        foreach (var o in _all)
        {
            if (o.Gone) continue;
            var log = o.Who.LifeLog;
            int from = log.Count;
            while (from > 0 && log[from - 1] != o.Last && log.Count - from < 12) from--;
            for (int i = from; i < log.Count; i++) if (Matters(log[i].Text)) { News.Add(new Item(log[i].Tick, o.Who.Id, o.Who.Name, log[i].Text)); Heard++; }
            if (log.Count > 0) o.Last = log[^1];
            if (o.Who.Alive || main.World.FindCreature(o.Who.Id) != null) continue;
            o.Gone = true;
            // The world has already said why.
            var end = main.World.Chronicle.FindLastIndex(e => e.Tick >= o.Who.DeathTick - 1 && e.Text.StartsWith(o.Who.FullName, StringComparison.Ordinal));
            string how = end >= 0 ? main.World.Chronicle[end].Text[o.Who.FullName.Length..].Trim() : "is gone";
            News.Add(new Item(o.Who.DeathTick, o.Who.Id, o.Who.Name, how));
            Heard++;
            main.World.Watched.Remove(o.Who.Id);
            main.Mourn(o.Who, how);
        }
        if (News.Count > 60) News.RemoveRange(0, News.Count - 60);
    }

    /// <summary>Every tenth meal and every skill level would only be noise.</summary>
    private static bool Matters(string text) => !(text.Contains(" reached level ") || text.StartsWith("Reached level ") && !text.EndsWith('0') && !text.EndsWith('5') || text.StartsWith("Repaired ") || text.StartsWith("Ate "));
}
