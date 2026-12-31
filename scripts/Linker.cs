using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using IsekaiSim;

namespace IsekaiDungeon;

/// <summary>Turns the names in a text into links: creatures alive and dead, skills, things, landscapes and special places.</summary>
public sealed class Linker(Main main)
{
    private readonly Dictionary<string, List<(string Phrase, string Link)>> _phrases = [];
    private readonly Dictionary<string, string> _names = [];
    private World? _of;
    private long _madeAt = -1;
    private int _places;

    private void Prepare()
    {
        var w = main.World;
        if (_of != w || _places != w.Places.Count)
        {
            (_of, _places) = (w, w.Places.Count);
            _phrases.Clear();
            _madeAt = -1;
            var c = main.Content;
            foreach (var s in c.Skills) Add(s.Name, $"skill:{s.Id}");
            foreach (var i in c.Items) Add(i.Name, $"item:{i.Id}");
            foreach (var b in c.Biomes) Add(b.Name, $"biome:{b.Id}");
            foreach (var k in c.Classes) if (k.Name.Contains(' ')) Add(k.Name, $"class:{k.Id}");
            foreach (var p in w.Places) { Add(p.Name, $"site:{p.Id}"); Add(p.Name.Capitalize2(), $"site:{p.Id}"); }
            foreach (var list in _phrases.Values) list.Sort((a, b) => b.Phrase.Length.CompareTo(a.Phrase.Length));
        }
        // Names change while the world runs, but nobody reads that fast.
        if (_madeAt >= 0 && Math.Abs(w.TickCount - _madeAt) < 300) return;
        _madeAt = w.TickCount;
        _names.Clear();
        foreach (var e in w.Dead.Values) Name(e.Name, e.Id);
        foreach (var c in w.Creatures) if (c.Notable || c.Person != null) Name(c.Name, c.Id);
        if (w.Town is { } t) foreach (var c in t.Folk) Name(c.Name, c.Id);
    }

    private void Name(string name, int id) { if (name.Length > 2) _names[name] = id.ToString(); }

    private void Add(string phrase, string link)
    {
        if (phrase.Length < 5) return;
        string first = FirstWord(phrase);
        if (!_phrases.TryGetValue(first, out var list)) _phrases[first] = list = [];
        list.Add((phrase, link));
    }

    private static bool InWord(char c) => char.IsLetterOrDigit(c) || c is '\'' or '-';
    private static string FirstWord(string s) { int n = 0; while (n < s.Length && InWord(s[n])) n++; return s[..n]; }

    /// <summary>The text with markup. Everything that is not a link stays as it is.</summary>
    public string Make(string text, string color = Ui.Link)
    {
        Prepare();
        var sb = new StringBuilder();
        for (int i = 0; i < text.Length;)
        {
            if (!InWord(text[i])) { sb.Append(text[i] == '[' ? "[lb]" : text[i].ToString()); i++; continue; }
            string word = FirstWord(text[i..]);
            bool found = false;
            if (_phrases.TryGetValue(word, out var list))
                foreach (var (phrase, link) in list)
                {
                    if (string.CompareOrdinal(text, i, phrase, 0, phrase.Length) != 0 || i + phrase.Length < text.Length && InWord(text[i + phrase.Length])) continue;
                    // A single word at the beginning of a sentence is only a word.
                    if (!phrase.Contains(' ') && (i == 0 || i > 1 && text[i - 2] == '.')) continue;
                    sb.Append(Ui.Page(link, phrase, color));
                    i += phrase.Length;
                    found = true;
                    break;
                }
            if (found) continue;
            string bare = word.EndsWith("'s") ? word[..^2] : word;
            // "Kraga II" is somebody else than "Kraga".
            int more = i + word.Length;
            if (more < text.Length && text[more] == ' ') { string next = FirstWord(text[(more + 1)..]); if (next.Length > 0 && next.All(c => c is 'I' or 'V' or 'X') && _names.ContainsKey($"{word} {next}")) bare = word = $"{word} {next}"; }
            if (_names.TryGetValue(bare, out var id)) sb.Append(Ui.Page(id, bare, color)).Append(Ui.Safe(word[bare.Length..])); else sb.Append(word);
            i += word.Length;
        }
        return Ui.Blackened(sb.ToString());
    }
}
