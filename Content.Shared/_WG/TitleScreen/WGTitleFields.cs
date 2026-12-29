using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.TitleScreen;

/// <summary>One text field of the lobby's title screen that the SSymphony panel can restyle or hide.</summary>
/// <param name="Id">The panel's name for the field.</param>
/// <param name="DefaultSize">The font size every skin gives its main text.</param>
/// <param name="DefaultShadow">How dark its backing shadow is from 0 to 1, or null when it has none.</param>
public sealed record WGTitleField(string Id, int DefaultSize, float? DefaultShadow)
{
    /// <summary>Whether the field sits on a backing shadow.</summary>
    public bool HasShadow => DefaultShadow != null;
}

/// <summary>The title screen's fields and the ranges their values are held to.</summary>
public static class WGTitleFields
{
    /// <summary>The round start countdown and its copy in the menu of a narrow window.</summary>
    public const string Countdown = "countdown";

    /// <summary>The server title as text; the pixel wordmark is not part of it.</summary>
    public const string Title = "title";

    /// <summary>The character's name with the balance, company and account savings under it.</summary>
    public const string NamePlate = "namePlate";

    /// <summary>The station time in the bar along the bottom.</summary>
    public const string StationTime = "stationTime";

    /// <summary>The lobby song in the bar along the bottom.</summary>
    public const string Song = "song";

    /// <summary>The text of the staff notice card.</summary>
    public const string Notice = "notice";

    public const int SizeMin = 8;
    public const int SizeMax = 48;

    public const int CountdownSize = 22;
    public const float CountdownShadow = 0.8f;
    public const int TitleSize = 32;
    public const int NamePlateSize = 14;
    public const float NamePlateShadow = 0.55f;

    /// <summary>The size of text that takes no size from the lobby's own style rules.</summary>
    public const int BodySize = 12;

    /// <summary>The size of the notice card's heading while its text is at <see cref="BodySize"/>.</summary>
    public const int NoticeHeadingSize = 16;

    /// <summary>Every field, in the panel's order.</summary>
    public static readonly WGTitleField[] All =
    {
        new(Countdown, CountdownSize, CountdownShadow),
        new(Title, TitleSize, null),
        new(NamePlate, NamePlateSize, NamePlateShadow),
        new(StationTime, BodySize, null),
        new(Song, BodySize, null),
        new(Notice, BodySize, null),
    };

    /// <summary>The field a panel name stands for.</summary>
    public static bool TryGet(string id, [NotNullWhen(true)] out WGTitleField? field)
    {
        field = All.FirstOrDefault(candidate => candidate.Id == id);
        return field != null;
    }

    /// <summary>Turns "#rrggbb" in either case into lower case; false for anything else.</summary>
    public static bool TryColor(string text, [NotNullWhen(true)] out string? color)
    {
        color = null;
        if (text.Length != 7 || text[0] != '#')
            return false;
        for (var i = 1; i < text.Length; i++)
        {
            if (text[i] is not (>= '0' and <= '9' or >= 'a' and <= 'f' or >= 'A' and <= 'F'))
                return false;
        }

        color = text.ToLowerInvariant();
        return true;
    }

    /// <summary>A size beside the field's main text that keeps its share of it, such as the notice's heading.</summary>
    public static int Scaled(int size, int own, int main)
    {
        return Math.Max(1, (int) MathF.Round(size * (float) own / main));
    }
}

/// <summary>What the panel set for one field; null leaves the skin's own value.</summary>
[Serializable, NetSerializable]
public sealed class WGTitleFieldStyle
{
    /// <summary>Font size of the field's main text.</summary>
    public int? Size;

    /// <summary>Text colour as "#rrggbb", the same on every skin.</summary>
    public string? Color;

    /// <summary>Darkness of the backing shadow, from 0 to 1.</summary>
    public float? Shadow;

    /// <summary>False hides the field; true leaves the lobby's own rules to show or hide it.</summary>
    public bool Shown = true;

    /// <summary>Whether nothing is set.</summary>
    public bool IsDefault => Size == null && Color == null && Shadow == null && Shown;

    public WGTitleFieldStyle Clone()
    {
        return new WGTitleFieldStyle { Size = Size, Color = Color, Shadow = Shadow, Shown = Shown };
    }
}

/// <summary>The panel's values for the title screen's fields, the same for every player.</summary>
[Serializable, NetSerializable]
public sealed class WGTitleFieldSettings
{
    /// <summary>The fields that have something set, by id.</summary>
    public Dictionary<string, WGTitleFieldStyle> Fields = new();

    /// <summary>What is set for a field; the defaults when nothing is.</summary>
    public WGTitleFieldStyle Get(string id)
    {
        return Fields.TryGetValue(id, out var style) ? style : new WGTitleFieldStyle();
    }

    public WGTitleFieldSettings Clone()
    {
        return new WGTitleFieldSettings { Fields = Fields.ToDictionary(pair => pair.Key, pair => pair.Value.Clone()) };
    }

    /// <summary>
    /// Holds every value to its range and drops what isn't a field, a colour or a shadow the field can take.
    /// </summary>
    public void Clamp()
    {
        foreach (var id in Fields.Keys.ToArray())
        {
            var style = Fields[id];
            if (!WGTitleFields.TryGet(id, out var field))
            {
                Fields.Remove(id);
                continue;
            }

            if (style.Size is { } size)
                style.Size = Math.Clamp(size, WGTitleFields.SizeMin, WGTitleFields.SizeMax);
            if (style.Shadow is { } shadow)
                style.Shadow = field.HasShadow && !float.IsNaN(shadow) ? Math.Clamp(shadow, 0f, 1f) : null;
            if (style.Color != null)
                style.Color = WGTitleFields.TryColor(style.Color, out var color) ? color : null;
            if (style.IsDefault)
                Fields.Remove(id);
        }
    }
}

/// <summary>The title screen's field values, sent on joining and whenever the panel changes them.</summary>
[Serializable, NetSerializable]
public sealed class WGTitleFieldsEvent : EntityEventArgs
{
    public WGTitleFieldSettings Settings;

    public WGTitleFieldsEvent(WGTitleFieldSettings settings)
    {
        Settings = settings;
    }
}
