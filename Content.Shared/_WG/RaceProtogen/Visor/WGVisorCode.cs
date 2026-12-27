using System.Globalization;
using System.Linq;
using Content.Shared._WG.Biotype;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Preferences;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.RaceProtogen.Visor;

/// <summary>
/// A <see cref="WGVisorDesign"/> as one line, for the profile, the body and the database: numbers, colors and the names of
/// shapes. Reading it clamps every number and drops every name it doesn't know, so <see cref="Clean"/> only ever returns
/// what <see cref="Write"/> wrote.
/// </summary>
/// <remarks>
/// <c>1|outline and shape|screen|mood:screen;part;part;part;part;motion|...</c>, with commas between the values. The order of
/// the values is what saved characters have, so new ones go to the end of their group, where an older build doesn't look.
/// Those are left out while they say nothing new, and a line saved without them stays as it is.
/// </remarks>
public static class WGVisorCode
{
    /// <summary>Longer than any visor writes; anything beyond isn't read.</summary>
    public const int MaxLength = 6000;

    private const string Version = "1";
    private const string MoodPrefix = "WGVisor";
    private const string None = "-";

    /// <summary>Marks the entry in a profile's stored markings. It has no '@', so a build without it skips the entry.</summary>
    private const string StoredPrefix = "wg-visor:";

    /// <summary>
    /// The visor of a species' body, or null for one without. An IPC, a Synth and a Protogen have it with either biotype, any other
    /// species with a synthetic body only.
    /// </summary>
    /// <param name="biotype">The character's, Default being the species' own.</param>
    public static WGProtogenVisorComponent? VisorOf(
        ProtoId<SpeciesPrototype> species,
        IPrototypeManager prototypes,
        IComponentFactory factory,
        WGBiotype biotype = WGBiotype.Default)
    {
        return WGBiotypeExtras.TryGet<WGProtogenVisorComponent>(species, biotype, prototypes, factory, out var visor) ? visor : null;
    }

    /// <summary>The visor of a character's body, or null for one without.</summary>
    public static WGProtogenVisorComponent? VisorOf(HumanoidCharacterProfile profile, IPrototypeManager prototypes, IComponentFactory factory)
    {
        return VisorOf(profile.Species, prototypes, factory, profile.Biotype);
    }

    /// <summary>The visor a character of this species and biotype can have: what was given, made safe, or empty.</summary>
    public static string Validate(
        string? code,
        ProtoId<SpeciesPrototype> species,
        IPrototypeManager prototypes,
        IComponentFactory factory,
        WGBiotype biotype = WGBiotype.Default)
    {
        return string.IsNullOrEmpty(code) || VisorOf(species, prototypes, factory, biotype) == null ? string.Empty : Clean(code, prototypes);
    }

    /// <summary>What a line says, written anew. Empty when it says nothing.</summary>
    public static string Clean(string? code, IPrototypeManager prototypes)
    {
        return Read(code, prototypes) is { } design ? Write(design, prototypes) : string.Empty;
    }

    /// <summary>The entry kept with a profile's markings, or null for the visor its marking draws.</summary>
    public static string? ToStored(string? code)
    {
        return string.IsNullOrEmpty(code) ? null : $"{StoredPrefix}{code}";
    }

    /// <summary>The visor among a profile's stored markings, still to be validated.</summary>
    public static string FromStored(IEnumerable<string>? markings)
    {
        var entry = markings?.FirstOrDefault(marking => marking.StartsWith(StoredPrefix, StringComparison.Ordinal));
        return entry == null || entry.Length > StoredPrefix.Length + MaxLength ? string.Empty : entry[StoredPrefix.Length..];
    }

    public static string Write(WGVisorDesign design, IPrototypeManager prototypes)
    {
        // A line from before there were materials has none of these.
        var added = design.Material == WGVisorMaterial.Glass && design.Speed == WGVisorDesign.SpeedRange.Default
                    && design.Strength == WGVisorDesign.StrengthRange.Default
            ? string.Empty
            : $",{Number((int) design.Material)},{Number(design.Speed)},{Number(design.Strength)}";
        var groups = new List<string>
        {
            Version,
            string.Join(',', new[]
            {
                Short(design.Outline, WGVisorOutlinePrototype.Prefix), Number(design.Width), Number(design.Height),
                Number(design.Side), Number(design.Drop), Number(design.Tilt), Number(design.Curve), Number(design.Wrap),
            }),
            string.Join(',', new[]
            {
                Hex(design.Screen), Hex(design.Face), Hex(design.RimColor), Number(design.Rim), Flag(design.MoodColors),
                Number(design.Shine), Number(design.Scanlines), Number(design.Pixel), Flag(design.Blink), Number((int) design.Idle),
                Flag(design.Glow),
            }) + added,
        };

        // Always in one order, so the same visor is the same line.
        foreach (var mood in Moods(prototypes))
        {
            if (design.Faces.TryGetValue(mood.ID, out var face))
                groups.Add(Write(mood, face));
        }

        return string.Join('|', groups);
    }

    private static string Write(WGVisorMoodPrototype mood, WGVisorFace face)
    {
        var values = new List<string> { face.Screen is { } screen ? Hex(screen) : None };
        for (var i = 0; i < WGVisorFace.PartCount; i++)
        {
            var part = face.Part(i);
            values.Add(string.Join(',', new[]
            {
                Short(part.Shape, WGVisorGlyphPrototype.Prefix), Short(part.Other, WGVisorGlyphPrototype.Prefix),
                Flag(part.Pair), Flag(part.Even), Number(part.Size), Number(part.Spacing), Number(part.Side), Number(part.Drop),
                Number(part.Turn), part.Color is { } color ? Hex(color) : None, Flag(part.Glow),
            }));
        }

        if (face.Motion is { } motion)
            values.Add(string.Join(',', new[] { Number((int) motion.Idle), Number(motion.Speed), Number(motion.Strength) }));

        return $"{Short(mood.ID, MoodPrefix)}:{string.Join(';', values)}";
    }

    /// <summary>The visor a line describes, within every limit. Null when it isn't one.</summary>
    public static WGVisorDesign? Read(string? code, IPrototypeManager prototypes)
    {
        if (string.IsNullOrEmpty(code) || code.Length > MaxLength)
            return null;

        var groups = code.Split('|');
        if (groups.Length < 3 || groups[0] != Version)
            return null;

        var shape = groups[1].Split(',');
        var screen = groups[2].Split(',');
        var outline = WGVisorOutlinePrototype.Prefix + shape[0];
        var fallback = new WGVisorDesign();
        var design = new WGVisorDesign
        {
            Outline = prototypes.HasIndex<WGVisorOutlinePrototype>(outline) ? outline : WGVisorDesign.DefaultOutline,
            Width = Number(shape, 1, WGVisorDesign.WidthRange),
            Height = Number(shape, 2, WGVisorDesign.HeightRange),
            Side = Number(shape, 3, WGVisorDesign.SideRange),
            Drop = Number(shape, 4, WGVisorDesign.DropRange),
            Tilt = Number(shape, 5, WGVisorDesign.TiltRange),
            Curve = Number(shape, 6, WGVisorDesign.CurveRange),
            Wrap = Number(shape, 7, WGVisorDesign.WrapRange),
            Screen = Hex(screen, 0) ?? fallback.Screen,
            Face = Hex(screen, 1) ?? fallback.Face,
            RimColor = Hex(screen, 2) ?? fallback.RimColor,
            Rim = Number(screen, 3, WGVisorDesign.RimRange),
            MoodColors = Flag(screen, 4, fallback.MoodColors),
            Shine = Number(screen, 5, WGVisorDesign.ShineRange),
            Scanlines = Number(screen, 6, WGVisorDesign.ScanlineRange),
            Pixel = Number(screen, 7, WGVisorDesign.PixelRange),
            Blink = Flag(screen, 8, fallback.Blink),
            Idle = (WGVisorIdle) Number(screen, 9, WGVisorDesign.IdleRange),
            Glow = Flag(screen, 10, fallback.Glow),
            Material = (WGVisorMaterial) Number(screen, 11, WGVisorDesign.MaterialRange),
            Speed = Number(screen, 12, WGVisorDesign.SpeedRange),
            Strength = Number(screen, 13, WGVisorDesign.StrengthRange),
        };

        for (var i = 3; i < groups.Length; i++)
        {
            var colon = groups[i].IndexOf(':');
            if (colon < 0)
                continue;

            var mood = MoodPrefix + groups[i][..colon];
            if (prototypes.TryIndex<WGVisorMoodPrototype>(mood, out var proto) && proto.Label != null)
                design.Faces.TryAdd(mood, ReadFace(groups[i][(colon + 1)..], prototypes));
        }

        return design;
    }

    private static WGVisorFace ReadFace(string text, IPrototypeManager prototypes)
    {
        var values = text.Split(';');
        var face = new WGVisorFace { Screen = Hex(values, 0) };
        for (var i = 1; i <= WGVisorFace.PartCount; i++)
        {
            var part = i < values.Length ? values[i].Split(',') : new[] { string.Empty };
            face.Parts.Add(new WGVisorPart
            {
                Shape = Glyph(part, 0, prototypes),
                Other = Glyph(part, 1, prototypes),
                Pair = Flag(part, 2, false),
                Even = Flag(part, 3, true),
                Size = Number(part, 4, WGVisorPart.SizeRange),
                Spacing = Number(part, 5, WGVisorPart.SpacingRange),
                Side = Number(part, 6, WGVisorPart.SideRange),
                Drop = Number(part, 7, WGVisorPart.DropRange),
                Turn = Number(part, 8, WGVisorPart.TurnRange),
                Color = Hex(part, 9),
                Glow = Flag(part, 10, true),
            });
        }

        if (values.Length > WGVisorFace.PartCount + 1)
        {
            var motion = values[WGVisorFace.PartCount + 1].Split(',');
            face.Motion = new WGVisorMotion(
                (WGVisorIdle) Number(motion, 0, WGVisorDesign.IdleRange),
                Number(motion, 1, WGVisorDesign.SpeedRange),
                Number(motion, 2, WGVisorDesign.StrengthRange));
        }

        return face;
    }

    /// <summary>The moods that can have a face, in the order the editor lists them.</summary>
    public static IEnumerable<WGVisorMoodPrototype> Moods(IPrototypeManager prototypes)
    {
        return prototypes.EnumeratePrototypes<WGVisorMoodPrototype>()
            .Where(mood => mood.Label != null)
            .OrderBy(mood => mood.Order)
            .ThenBy(mood => mood.ID, StringComparer.Ordinal);
    }

    private static string Short(string id, string prefix)
    {
        return id.StartsWith(prefix, StringComparison.Ordinal) ? id[prefix.Length..] : string.Empty;
    }

    private static string Glyph(string[] values, int index, IPrototypeManager prototypes)
    {
        if (index >= values.Length || values[index].Length == 0)
            return string.Empty;

        var id = WGVisorGlyphPrototype.Prefix + values[index];
        return prototypes.HasIndex<WGVisorGlyphPrototype>(id) ? id : string.Empty;
    }

    private static string Number(int value)
    {
        return value.ToString(CultureInfo.InvariantCulture);
    }

    private static int Number(string[] values, int index, WGVisorRange range)
    {
        return index < values.Length && int.TryParse(values[index], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var value)
            ? range.Clamp(value)
            : range.Default;
    }

    private static string Flag(bool value)
    {
        return value ? "1" : "0";
    }

    private static bool Flag(string[] values, int index, bool fallback)
    {
        return index < values.Length && values[index] is "0" or "1" ? values[index] == "1" : fallback;
    }

    private static string Hex(Color color)
    {
        return color.ToHexNoAlpha()[1..];
    }

    /// <summary>A color of six digits, always solid.</summary>
    private static Color? Hex(string[] values, int index)
    {
        return index < values.Length && values[index].Length == 6 && values[index].All(char.IsAsciiHexDigit)
            ? Color.FromHex($"#{values[index]}")
            : null;
    }
}
