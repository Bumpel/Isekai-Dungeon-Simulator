using System.Collections;
using System.IO.Compression;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace IsekaiSim;

/// <summary>Marks fields that are rebuilt instead of saved.</summary>
[AttributeUsage(AttributeTargets.Field)]
internal sealed class NotSavedAttribute : Attribute;

public sealed class SaveException(string message) : Exception(message);

/// <summary>What can be shown about a save without loading it.</summary>
public sealed record SaveInfo(string World, ulong Seed, string Date, int Creatures, List<string> Mods);

/// <summary>
/// Saves a whole world. It walks through all fields of the simulation classes, so new fields are saved without extra
/// work. Content such as species and skills is stored by id and taken from the current game when loading.
/// Values of enums are stored as numbers: only ever add new ones at the end of Deed, Stat, Goal and SkillSource.
/// </summary>
public static class SaveGame
{
    private const string Magic = "ISEKAI-SAVE";
    private const int Version = 3;
    /// <summary>The oldest format that can still be read.</summary>
    private const int Oldest = 2;

    public static void Save(World world, string file)
    {
        world.ForgetWays();
        string temp = file + ".tmp";
        using (var stream = File.Create(temp))
        {
            using var head = new BinaryWriter(stream, System.Text.Encoding.UTF8, leaveOpen: true);
            head.Write(Magic);
            head.Write(Version);
            head.Write(world.Def.Name);
            head.Write(world.Seed);
            head.Write(world.DateText(world.TickCount));
            head.Write(world.Creatures.Count);
            head.Write(world.Content.Mods.Count);
            foreach (var m in world.Content.Mods) head.Write(m.Id);
            head.Flush();
            using (var zip = new GZipStream(stream, CompressionLevel.Fastest, leaveOpen: true))
            using (var body = new BinaryWriter(new BufferedStream(zip, 1 << 16)))
            {
                body.Write(world.Def.Id);
                body.Write(world.Content.Species.Count);
                foreach (var s in world.Content.Species) body.Write(s.Id);
                new Writer(body).Run(world);
            }
            stream.Flush(flushToDisk: true); // a power cut must not leave half a file in place of the old one
        }
        // Replace the old file only once the new one is complete.
        File.Move(temp, file, overwrite: true);
    }

    private static SaveInfo ReadHead(BinaryReader r)
    {
        string magic;
        try { magic = r.ReadString(); } catch (Exception e) when (e is IOException or ArgumentException or FormatException) { magic = ""; }
        if (magic != Magic) throw new SaveException("This is not a saved world");
        if (r.ReadInt32() is < Oldest or > Version) throw new SaveException("This save was made with a different version of the game");
        var (name, seed, date, creatures) = (r.ReadString(), r.ReadUInt64(), r.ReadString(), r.ReadInt32());
        var mods = new List<string>();
        for (int i = r.ReadInt32(); i > 0; i--) mods.Add(r.ReadString());
        return new SaveInfo(name, seed, date, creatures, mods);
    }

    public static SaveInfo Peek(string file)
    {
        try
        {
            using var r = new BinaryReader(File.OpenRead(file));
            return ReadHead(r);
        }
        catch (Exception e) when (e is not SaveException) { throw new SaveException($"The save cannot be read ({e.Message})"); }
    }

    public static World Load(Content content, string file)
    {
        try
        {
            using var stream = File.OpenRead(file);
            using var head = new BinaryReader(stream, System.Text.Encoding.UTF8, leaveOpen: true);
            var info = ReadHead(head);
            var missing = info.Mods.Where(m => !content.Mods.Exists(o => o.Id == m)).ToList();
            if (missing.Count > 0) throw new SaveException($"This world needs the mod {string.Join(", ", missing)}");
            using var zip = new GZipStream(stream, CompressionMode.Decompress);
            using var body = new BinaryReader(new BufferedStream(zip, 1 << 16));
            string worldId = body.ReadString();
            if (!content.Worlds.TryGetValue(worldId, out var def)) throw new SaveException($"The world type '{worldId}' no longer exists");
            int count = body.ReadInt32();
            if (count is < 0 or > 100_000) throw new InvalidDataException("impossible number of species");
            var species = new string[count];
            for (int i = 0; i < species.Length; i++) species[i] = body.ReadString();
            var world = (World)RuntimeHelpers.GetUninitializedObject(typeof(World));
            new Reader(body, content).Run(world);
            // Reading to the very end makes the compression check its checksum.
            if (body.BaseStream.ReadByte() != -1) throw new InvalidDataException("unexpected data at the end");
            world.AfterLoad(content, def, species);
            return world;
        }
        catch (Exception e) when (e is not SaveException && Environment.GetEnvironmentVariable("ISEKAI_DEBUG") == null) // a damaged file can cause almost any error
        { throw new SaveException($"The save is damaged ({e.Message})"); }
    }

    // ---- Shared knowledge about types ----

    private static readonly Dictionary<Type, FieldInfo[]> FieldCache = [];
    private static FieldInfo[] FieldsOf(Type t)
    {
        lock (FieldCache)
        {
            if (FieldCache.TryGetValue(t, out var known)) return known;
            var fields = t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                .Where(f => f.GetCustomAttribute<NotSavedAttribute>() == null && f.FieldType != typeof(Content) && f.FieldType != typeof(WorldDef))
                .OrderBy(f => f.Name, StringComparer.Ordinal).ToArray();
            return FieldCache[t] = fields;
        }
    }

    /// <summary>Content that is stored by id.</summary>
    private static string? IdOf(object o) => o switch
    {
        SpeciesDef s => s.Id, SkillDef s => s.Id, EvolutionDef e => e.Id, PartDef p => p.Id, ItemDef i => i.Id, TrapDef t => t.Id, ManaDef m => m.Id, BiomeDef b => b.Id, PlaceDef p => p.Id, MoodDef m => m.Id, TradeDef t => t.Id, ComponentDef d => d.Id, ProvisionDef p => p.Id, ConceptDef k => k.Id, EnchantmentDef e => e.Id, ClassDef k => k.Id, _ => null,
    };
    private static bool IsContent(Type t) => t == typeof(SpeciesDef) || t == typeof(SkillDef) || t == typeof(EvolutionDef)
        || t == typeof(PartDef) || t == typeof(ItemDef) || t == typeof(TrapDef) || t == typeof(ManaDef) || t == typeof(BiomeDef) || t == typeof(PlaceDef) || t == typeof(MoodDef) || t == typeof(TradeDef) || t == typeof(ComponentDef) || t == typeof(ProvisionDef) || t == typeof(ConceptDef) || t == typeof(EnchantmentDef) || t == typeof(ClassDef);

    private static bool IsList(Type t) => t.IsGenericType && (t.GetGenericTypeDefinition() is var g && (g == typeof(List<>) || g == typeof(IReadOnlyList<>) || g == typeof(HashSet<>)));
    private static bool IsMap(Type t) => t.IsGenericType && t.GetGenericTypeDefinition() == typeof(Dictionary<,>);

    /// <summary>Objects are written one after the other instead of nested, so long chains of references are no problem.</summary>
    private sealed class Writer(BinaryWriter w)
    {
        private readonly Dictionary<object, int> _ids = new(ReferenceEqualityComparer.Instance);
        private readonly Queue<object> _open = new();
        private readonly HashSet<Type> _described = [];

        public void Run(World world)
        {
            _ids[world] = 1;
            _open.Enqueue(world);
            while (_open.TryDequeue(out var o))
            {
                var t = o.GetType();
                var fields = FieldsOf(t);
                if (_described.Add(t))
                {
                    w.Write(fields.Length);
                    foreach (var f in fields) w.Write(f.Name);
                }
                foreach (var f in fields) Value(f.FieldType, f.GetValue(o));
            }
        }

        private void Value(Type t, object? v)
        {
            if (t.IsEnum) { w.Write(Convert.ToInt32(v)); return; }
            if (t.IsPrimitive) { Primitive(v!); return; }
            if (Nullable.GetUnderlyingType(t) is { } inner)
            {
                w.Write(v != null);
                if (v != null) Value(inner, v);
                return;
            }
            if (t.IsValueType) { foreach (var f in FieldsOf(t)) Value(f.FieldType, f.GetValue(v)); return; }
            if (v == null) { w.Write(-1); return; }
            if (t == typeof(string)) { w.Write(1); w.Write((string)v); return; }
            if (IsContent(t)) { w.Write(1); w.Write(IdOf(v)!); return; }
            if (v is Array a)
            {
                w.Write(a.Length);
                var e = t.GetElementType()!;
                if (e.IsPrimitive)
                {
                    var bytes = new byte[Buffer.ByteLength(a)];
                    Buffer.BlockCopy(a, 0, bytes, 0, bytes.Length);
                    w.Write(bytes);
                }
                else foreach (var x in a) Value(e, x);
                return;
            }
            if (IsMap(t))
            {
                var map = (IDictionary)v;
                var types = t.GetGenericArguments();
                w.Write(map.Count);
                foreach (DictionaryEntry x in map) { Value(types[0], x.Key); Value(types[1], x.Value); }
                return;
            }
            if (IsList(t))
            {
                var e = t.GetGenericArguments()[0];
                var items = ((IEnumerable)v).Cast<object?>().ToList();
                w.Write(items.Count);
                foreach (var x in items) Value(e, x);
                return;
            }
            if (t.Namespace != nameof(IsekaiSim)) throw new NotSupportedException($"Cannot save {t}");
            if (!_ids.TryGetValue(v, out int id)) { _ids[v] = id = _ids.Count + 1; _open.Enqueue(v); }
            w.Write(id);
        }

        private void Primitive(object v)
        {
            switch (v)
            {
                case bool x: w.Write(x); break;
                case int x: w.Write(x); break;
                case long x: w.Write(x); break;
                case ulong x: w.Write(x); break;
                case float x: w.Write(x); break;
                case double x: w.Write(x); break;
                default: throw new NotSupportedException($"Cannot save {v.GetType()}");
            }
        }
    }

    private sealed class Reader(BinaryReader r, Content content)
    {
        private readonly Dictionary<int, object> _objects = [];
        private readonly Queue<object> _open = new();
        private readonly Dictionary<Type, FieldInfo[]> _layout = [];

        public void Run(World world)
        {
            _objects[1] = world;
            _open.Enqueue(world);
            while (_open.TryDequeue(out var o))
            {
                var t = o.GetType();
                if (!_layout.TryGetValue(t, out var fields))
                {
                    var now = FieldsOf(t).ToDictionary(f => f.Name);
                    fields = new FieldInfo[Count()];
                    for (int i = 0; i < fields.Length; i++)
                    {
                        string name = r.ReadString();
                        // A field may have become a property since then, or the other way round.
                        string other = name.StartsWith('<') ? name[1..name.IndexOf('>')] : $"<{name}>k__BackingField";
                        fields[i] = now.GetValueOrDefault(name) ?? now.GetValueOrDefault(other) ?? throw new SaveException($"This save was made with a different version of the game ({t.Name}.{name})");
                    }
                    _layout[t] = fields;
                }
                foreach (var f in fields) f.SetValue(o, Value(f.FieldType));
                // Collections that are newer than the save start empty.
                foreach (var f in FieldsOf(t).Except(fields))
                    if (IsMap(f.FieldType) || IsList(f.FieldType) && !f.FieldType.IsInterface) f.SetValue(o, Activator.CreateInstance(f.FieldType));
                    else if (f.FieldType == typeof(string)) f.SetValue(o, "");
                    else if (f.FieldType.IsArray) f.SetValue(o, Array.CreateInstance(f.FieldType.GetElementType()!, 0));
                // Arrays with one place per deed or stat grow with the game.
                foreach (var f in fields)
                    if (f.FieldType == typeof(double[]) && o is Creature && f.Name.Contains("_mods") | f.Name.Contains("Deeds"))
                    {
                        var a = (double[])f.GetValue(o)!;
                        int wanted = f.Name == "_mods" ? Enum.GetValues<Stat>().Length : Enum.GetValues<Deed>().Length;
                        if (a.Length < wanted) { Array.Resize(ref a, wanted); f.SetValue(o, a); }
                    }
            }
        }

        private int Count()
        {
            int n = r.ReadInt32();
            return n is >= -1 and < 4_000_000 ? n : throw new InvalidDataException("impossible size");
        }

        private object? Value(Type t)
        {
            if (t.IsEnum) return Enum.ToObject(t, r.ReadInt32());
            if (t.IsPrimitive) return Primitive(t);
            if (Nullable.GetUnderlyingType(t) is { } inner) return r.ReadBoolean() ? Value(inner) : null;
            if (t.IsValueType)
            {
                object box = RuntimeHelpers.GetUninitializedObject(t);
                foreach (var f in FieldsOf(t)) f.SetValue(box, Value(f.FieldType));
                return box;
            }
            int n = Count();
            if (n < 0) return null;
            if (t == typeof(string)) return r.ReadString();
            if (IsContent(t)) return Lookup(t, r.ReadString());
            if (t.IsArray)
            {
                var e = t.GetElementType()!;
                var a = Array.CreateInstance(e, n);
                if (e.IsPrimitive)
                {
                    var bytes = r.ReadBytes(Buffer.ByteLength(a));
                    if (bytes.Length != Buffer.ByteLength(a)) throw new EndOfStreamException("file ends too early");
                    Buffer.BlockCopy(bytes, 0, a, 0, bytes.Length);
                }
                else for (int i = 0; i < n; i++) a.SetValue(Value(e), i);
                return a;
            }
            if (IsMap(t))
            {
                var map = (IDictionary)Activator.CreateInstance(t)!;
                var types = t.GetGenericArguments();
                for (int i = 0; i < n; i++) { var key = Value(types[0])!; map.Add(key, Value(types[1])); }
                return map;
            }
            if (IsList(t))
            {
                var e = t.GetGenericArguments()[0];
                if (t.GetGenericTypeDefinition() == typeof(HashSet<>))
                {
                    var set = Activator.CreateInstance(t)!;
                    var add = t.GetMethod("Add")!;
                    for (int i = 0; i < n; i++) add.Invoke(set, [Value(e)]);
                    return set;
                }
                var list = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(e))!;
                for (int i = 0; i < n; i++) list.Add(Value(e));
                return list;
            }
            if (t.Namespace != nameof(IsekaiSim)) throw new InvalidDataException($"unexpected {t.Name}");
            if (_objects.TryGetValue(n, out var known)) return known;
            var o = RuntimeHelpers.GetUninitializedObject(t);
            _objects[n] = o;
            _open.Enqueue(o);
            return o;
        }

        private object Primitive(Type t)
        {
            // Separate returns on purpose: one combined expression would turn every number into a double.
            if (t == typeof(bool)) return r.ReadBoolean();
            if (t == typeof(int)) return r.ReadInt32();
            if (t == typeof(long)) return r.ReadInt64();
            if (t == typeof(ulong)) return r.ReadUInt64();
            if (t == typeof(float)) return r.ReadSingle();
            if (t == typeof(double)) return r.ReadDouble();
            throw new InvalidDataException($"unexpected {t.Name}");
        }

        private object Lookup(Type t, string id)
        {
            object? found = t == typeof(SpeciesDef) ? content.Species.Find(x => x.Id == id)
                : t == typeof(SkillDef) ? content.Skills.Find(x => x.Id == id)
                : t == typeof(EvolutionDef) ? content.Evolutions.Find(x => x.Id == id)
                : t == typeof(PartDef) ? content.Parts.Find(x => x.Id == id)
                : t == typeof(ItemDef) ? content.Items.Find(x => x.Id == id)
                : t == typeof(ConceptDef) ? content.Concepts.Find(x => x.Id == id) ?? content.Concepts.FirstOrDefault()
                : t == typeof(PlaceDef) ? content.Places.Find(x => x.Id == id)
                : t == typeof(MoodDef) ? content.Moods.Find(x => x.Id == id)
                : t == typeof(ComponentDef) ? content.Components.Find(x => x.Id == id)
                : t == typeof(TradeDef) ? content.Trades.Find(x => x.Id == id)
                : t == typeof(ProvisionDef) ? content.Provisions.Find(x => x.Id == id)
                : t == typeof(BiomeDef) ? content.Biomes.Find(x => x.Id == id) ?? content.Biomes.FirstOrDefault()
                : t == typeof(ManaDef) ? content.ManaKinds.Find(x => x.Id == id)
                : t == typeof(EnchantmentDef) ? content.Enchantments.Find(x => x.Id == id)
                : t == typeof(ClassDef) ? content.Classes.Find(x => x.Id == id)
                : content.Traps.Find(x => x.Id == id);
            return found ?? throw new SaveException($"This world uses '{id}', which no longer exists in the game or its mods");
        }
    }
}

public sealed partial class World
{
    /// <summary>Restores what a save does not contain.</summary>
    internal void AfterLoad(Content content, WorldDef def, string[] savedSpecies)
    {
        Content = content;
        Def = def;
        // A world keeps the size it was made with, even if new worlds of its kind are larger now.
        int area = Rock.Length / Math.Max(1, Floors.Count);
        if (area != Def.Width * Def.Height || _savedWidth > 0 && _savedWidth != Def.Width)
        {
            // Older saves did not write their width down. All worlds had the shape 3 to 2 then.
            int width = _savedWidth > 0 ? _savedWidth : (int)Math.Round(Math.Sqrt(area * 1.5));
            if (width <= 0 || area % width != 0) throw new SaveException("The size of this world type has changed since it was saved");
            Def = Def.Resized(width, area / width);
        }
        _savedWidth = Def.Width;
        // Older worlds called far too much a great event, until nobody could find the real ones among them.
        if (_told.Count == 0)
            for (int i = 0; i < Chronicle.Count; i++)
            {
                var e = Chronicle[i];
                bool small = e.Importance == Importance.Major && (e.Text.Contains(" carries a ") || e.Text.Contains(" evolved into ") && !e.Text.Contains("the first of its form") || e.Text.Contains(" has read ")
                    || e.Text.Contains(" died of ") || e.Text.Contains(" has got up and walks by itself")) || e.Importance == Importance.Historic && i > 100 && (e.Text.StartsWith("The last ") || e.Text.Contains(" brings back the "));
                if (small) Chronicle[i] = e with { Importance = Importance.Normal };
            }
        FitBiomes(content);
        FitPlaces();
        // Tables with one column per species: follow the species if their order has changed.
        if (!savedSpecies.SequenceEqual(content.Species.Select(s => s.Id)))
        {
            var from = content.Species.Select(s => Array.IndexOf(savedSpecies, s.Id)).ToArray();
            int[] Sort(int[] old) => from.Select(i => i < 0 ? 0 : old[i]).ToArray();
            for (int i = 0; i < History.Count; i++) History[i] = Sort(History[i]);
            Population = Sort(Population);
            _recordLevel = Sort(_recordLevel);
        }
        // The same for the kinds of mana. A kind that is gone turns into pure mana.
        var kinds = content.ManaKinds.Select(m => m.Id).ToList();
        if (!_manaIds.SequenceEqual(kinds))
        {
            var to = _manaIds.Select(id => kinds.IndexOf(id) + 1).ToArray();
            for (int i = 0; i < ManaKind.Length; i++) if (ManaKind[i] > 0) ManaKind[i] = to[ManaKind[i] - 1];
            var source = kinds.Select(id => _manaIds.IndexOf(id)).ToArray();
            foreach (var c in Creatures) { var old = c.Dwell; c.Dwell = source.Select(i => i >= 0 && i < old.Length ? old[i] : 0).ToArray(); }
            _manaIds = kinds;
        }
        if (Def.Core == null && Core != null)
        {
            // A mod has taken the core out of this kind of world.
            Core = null;
            foreach (var c in Creatures) c.IsGuardian = false;
        }
        foreach (var c in Town?.Folk ?? []) c.Law = Law;
        // Mods may have changed what skills, items and body parts do.
        foreach (var c in Creatures.Concat(_newborn).Concat(Away()).ToList()) // also those who arrive in this very moment, or are not here at the moment
        {
            c.FitTables();
            c.Law = Law;
            // Older saves knew no level caps. Without one everybody would evolve at once.
            if (c.LevelCap <= 0) c.LevelCap = Math.Max(c.Species.LevelCap, c.Person?.Class?.LevelCap ?? 0);
            double before = c.MaxHp;
            c.SkillsChanged();
            if (c.MaxHp != before) c.Hp = Math.Min(c.Hp, c.MaxHp);
        }
        _pathQueue = new Queue<int>();
        _pathStamp = 0;
        InitGrid();
        if (Town is { Plan: null }) AdoptTown(); // from before towns had a plan
    }
}
