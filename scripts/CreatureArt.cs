using System;
using System.Collections.Generic;
using Godot;
using IsekaiSim;

namespace IsekaiDungeon;

/// <summary>Puts a creature together from its sprites: body, outfit and what it holds.</summary>
public static class CreatureArt
{
    /// <summary>Which hair, clothes and patterns somebody has. Set by Main, because the world knows the chosen ones.</summary>
    public static Func<Creature, int> VariantOf = c => c.Id;

    /// <summary>What somebody with a job wears, see data/jobs. Set by Main.</summary>
    public static Func<string, string> JobOutfit = job => job == "priest" ? "class_priest" : $"job_{job}";

    public static Look LookOf(Creature c) => new((float)c.Shade, (float)c.Hue, c.Mask != null ? c.MaskId : VariantOf(c),
        c.Concept != null ? Color.FromString(c.Concept.Color, Colors.White) : c.Attunement != null ? Color.FromString(c.Attunement.Color, Colors.White) : Colors.White, c.Concept != null ? 1 : (float)c.AttunementStrength * (c.Species.Planar ? 1 : 0.65f)); // a wolf of fire is still a wolf

    public static string? Outfit(SpriteBook book, Creature c)
    {
        if (c.Person is not { } p || c.Mask == null && c.Species.Lineage != "people") return null; // no uniform fits a slime
        if (p.Job != "") return JobOutfit(p.Job) is var worn && book.Has(worn) ? worn : "job_villager";
        if (p.Class == null) return "job_villager";
        string own = p.Class.Outfit != "" ? p.Class.Outfit : $"class_{p.Class.Id}";
        if (book.Has(own)) return own;
        // No picture for this class yet: wear what was worn before.
        for (int i = p.Mastered.Count - 1; i >= 0; i--)
            if (book.Has($"class_{p.Mastered[i].Id}")) return $"class_{p.Mastered[i].Id}";
        return p.Class.Role switch { "healer" => "class_priest", "back" => p.Class.Weapons.Contains("bow") ? "class_ranger" : "class_mage", _ => "class_warrior" };
    }

    private static readonly Dictionary<(string, string), string> _shaped = [];

    /// <summary>The picture of a body. "elemental_fire" instead of "elemental" for one that is shaped by fire, if somebody has drawn it.</summary>
    private static string Body(SpriteBook book, Creature c)
    {
        string id = (c.Mask ?? c.Species).Id;
        if (c.Mask != null || c.Attunement is not { } mana || c.AttunementStrength < 0.5) return id;
        if (!_shaped.TryGetValue((id, mana.Id), out var shaped)) _shaped[(id, mana.Id)] = shaped = book.Has($"{id}_{mana.Id}") ? $"{id}_{mana.Id}" : id;
        return shaped;
    }

    /// <summary>False if there is no picture for this species, so that the letter can be drawn instead.</summary>
    public static bool Draw(SpriteBook book, CanvasItem target, Creature c, Vector2 center, float tile, float alpha, float scale, bool flip)
    {
        var look = LookOf(c);
        if (c.Species.Undead && c.InLife != null && c.Species.Origin == "" && !book.Has(c.Species.Id)) return book.Draw(target, $"{c.InLife.Id}_skeleton", center, tile, look, alpha, scale, flip);
        if (!book.Draw(target, Body(book, c), center, tile, look, alpha, scale, flip)) return false;
        // The sign of its concept floats above a spirit.
        if (c.Concept is { } idea && c.Species.Tier >= 1) book.Draw(target, $"concept_{idea.Id}", center - new Vector2(0, tile * scale * (0.55f + 0.3f * c.Species.Tier)), tile * 0.8f, look, alpha * 0.9f, scale);
        else if (c.Contract is { Alive: true, Concept: { } lent }) book.Draw(target, $"concept_{lent.Id}", center - new Vector2(0, tile * scale * (0.7f + 0.3f * c.Species.Tier)), tile * 0.6f, new Look(0.5f, 0.5f, 0, Color.FromString(lent.Color, Colors.White), 1), alpha * 0.85f, scale);
        if (Outfit(book, c) is { } outfit) book.Draw(target, outfit, center, tile, look, alpha, scale, flip);
        if (c.Species.Lineage == "thing") return true; // it is what it would hold
        string held = c.Goal == Goal.Dig && c.HasPickaxe ? "held_pickaxe"
            : c.Equipped(ItemSlot.Weapon) is { Condition: > 0 } w && w.Def.Kind != "" ? $"held_{w.Def.Kind}" : "";
        // A thing with an element in it glows a little in the hand.
        if (held != "" && c.Equipped(ItemSlot.Weapon) is { Core: { } heart })
        {
            var glow = Color.FromString(heart.Color, Colors.White);
            var hand = center + new Vector2((flip ? -0.36f : 0.36f) * tile * scale, 0.02f * tile);
            target.DrawCircle(hand, tile * 0.34f * scale, glow with { A = 0.16f * alpha });
            target.DrawCircle(hand, tile * 0.2f * scale, glow with { A = 0.24f * alpha });
        }
        if (held != "") book.Draw(target, held, center, tile, look, alpha, scale, flip);
        return true;
    }
}

/// <summary>A large picture of the selected creature.</summary>
public partial class Portrait : Control
{
    public Main Main = null!;

    public override void _Ready() { CustomMinimumSize = new Vector2(64, 64); SizeFlagsVertical = SizeFlags.ShrinkBegin; }
    public override void _Process(double delta) => QueueRedraw();

    public override void _Draw()
    {
        DrawStyleBox(Ui.Box(Ui.Sunken), new Rect2(Vector2.Zero, Size));
        if (Main.CoreSelected) { Main.Sprites.Draw(this, "dungeon_core", Size / 2, 28, default); return; }
        if (Main.SelectedPlace is { } place) { if (!Main.Sprites.Draw(this, $"place_{place.Def.Id}", Size / 2, 20, default)) DrawCircle(Size / 2, 14, Color.FromString(place.Def.Color, Colors.White)); return; }
        if (Main.SelectedDead is { } gone)
        {
            var look = new Look(0.45f, 0.4f, gone.Id, Colors.White, 0);
            Main.Sprites.Draw(this, gone.SpeciesId, Size / 2 + new Vector2(0, 2), 30, look, 0.45f);
            return;
        }
        if (Main.Selected is { } c) CreatureArt.Draw(Main.Sprites, this, c, Size / 2 + new Vector2(0, 2), c.Species.Tier >= 4 ? 23 : c.Species.Tier == 3 ? 27 : 36, c.Alive ? 1 : 0.45f, 1, false);
    }
}
