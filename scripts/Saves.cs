using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;
using IsekaiSim;

namespace IsekaiDungeon;

/// <summary>Where saved worlds are kept, and what they are called.</summary>
public static class Saves
{
    private const string AutosavePrefix = "Autosave ";
    private const int AutosavesKept = 5;
    private const string Ending = ".isekai";

    /// <summary>Can be changed for tests with -- --saves folder.</summary>
    public static string Folder = ProjectSettings.GlobalizePath("user://saves");

    public sealed record Entry(string File, string Name, SaveInfo? Info, DateTime Written);

    public static string Save(World world, string? name = null)
    {
        Directory.CreateDirectory(Folder);
        name ??= $"{world.Def.Name} {world.Seed}, {world.DateText(world.TickCount)}";
        string file = Path.Combine(Folder, string.Concat(name.Split(Path.GetInvalidFileNameChars())) + Ending);
        SaveGame.Save(world, file);
        return name;
    }

    /// <summary>One autosave per world, so that a new world never replaces the autosave of another. Only the newest are kept.</summary>
    public static string Autosave(World world)
    {
        string name = Save(world, $"{AutosavePrefix}{world.Def.Name} {world.Seed}");
        foreach (var old in All().Where(e => e.Name.StartsWith(AutosavePrefix)).Skip(AutosavesKept)) File.Delete(old.File);
        return name;
    }

    /// <summary>All saves, the newest first. Files that cannot be read are listed without details.</summary>
    public static List<Entry> All()
    {
        if (!Directory.Exists(Folder)) return [];
        return Directory.GetFiles(Folder, "*" + Ending).Select(f =>
        {
            SaveInfo? info = null;
            try { info = SaveGame.Peek(f); } catch (Exception e) when (e is SaveException or IOException) { }
            return new Entry(f, Path.GetFileNameWithoutExtension(f), info, File.GetLastWriteTime(f));
        }).OrderByDescending(e => e.Written).ToList();
    }
}
