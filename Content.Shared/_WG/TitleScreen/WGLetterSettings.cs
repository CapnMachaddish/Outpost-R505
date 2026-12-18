using Robust.Shared.Serialization;

namespace Content.Shared._WG.TitleScreen;

/// <summary>What a letter of the lobby's pixel title can do when it is clicked.</summary>
public enum WGLetterReaction : byte
{
    /// <summary>It jumps, and its neighbours bob after it.</summary>
    Hop,

    /// <summary>It flickers out like a bad tube until clicked again; all eight out restarts the sign.</summary>
    DeadTube,

    /// <summary>It steps through the logo's colours; all eight matching flashes the neon rule.</summary>
    ColourSwap,

    /// <summary>It swings from a corner, then drops onto the neon rule and climbs back.</summary>
    KnockedLoose,

    /// <summary>It throws sparks that bounce off the neon rule.</summary>
    Sparks,

    /// <summary>It plays its own note.</summary>
    EightKeys,

    /// <summary>Light runs out from it, letter to letter and along the neon rule.</summary>
    Relay,

    /// <summary>It rattles through the other letters and lands back on itself.</summary>
    SplitFlap,

    /// <summary>Each letter has a trick of its own.</summary>
    GagEach,

    /// <summary>It bursts into its pixels and comes back together.</summary>
    PixelScatter,
}

/// <summary>How the title's letters behave, set from the SSymphony panel and the same for every player.</summary>
[Serializable, NetSerializable]
public sealed class WGLetterSettings
{
    /// <summary>Most often the letters may play on their own, as a multiple of the usual.</summary>
    public const float MaxIdleRate = 4f;

    /// <summary>The reactions that may come up at random.</summary>
    public HashSet<WGLetterReaction> Pool = new(WGLetterReactions.All);

    /// <summary>What a click does for everyone, or null for one picked from the pool at each visit to the lobby.</summary>
    public WGLetterReaction? Click;

    /// <summary>How often a letter plays one of the pool by itself: 0 never, 1 about once a minute.</summary>
    public float IdleRate;

    /// <summary>A copy that can change without touching this one.</summary>
    public WGLetterSettings Clone()
    {
        return new WGLetterSettings { Pool = new HashSet<WGLetterReaction>(Pool), Click = Click, IdleRate = IdleRate };
    }
}

/// <summary>The letters' settings, sent on joining and whenever the panel changes them.</summary>
[Serializable, NetSerializable]
public sealed class WGLetterSettingsEvent : EntityEventArgs
{
    public WGLetterSettings Settings;

    public WGLetterSettingsEvent(WGLetterSettings settings)
    {
        Settings = settings;
    }
}

/// <summary>Plays one reaction on every client's title now, whether or not it is in the pool.</summary>
[Serializable, NetSerializable]
public sealed class WGLetterTriggerEvent : EntityEventArgs
{
    public WGLetterReaction Reaction;

    public WGLetterTriggerEvent(WGLetterReaction reaction)
    {
        Reaction = reaction;
    }
}

/// <summary>Clicks one letter on every client's title now, from the panel's live preview.</summary>
[Serializable, NetSerializable]
public sealed class WGLetterPressEvent : EntityEventArgs
{
    public WGLetterReaction Reaction;

    /// <summary>The letter's place in the word, from 0.</summary>
    public int Letter;

    public WGLetterPressEvent(WGLetterReaction reaction, int letter)
    {
        Reaction = reaction;
        Letter = letter;
    }
}

/// <summary>The reactions' names for the panel, and how one is picked.</summary>
public static class WGLetterReactions
{
    /// <summary>How many letters the title has.</summary>
    public const int Letters = 8;

    /// <summary>Every reaction, in the panel's order.</summary>
    public static readonly WGLetterReaction[] All =
    {
        WGLetterReaction.Hop, WGLetterReaction.DeadTube, WGLetterReaction.ColourSwap, WGLetterReaction.KnockedLoose,
        WGLetterReaction.Sparks, WGLetterReaction.EightKeys, WGLetterReaction.Relay, WGLetterReaction.SplitFlap,
        WGLetterReaction.GagEach, WGLetterReaction.PixelScatter,
    };

    /// <summary>The panel's name for a reaction.</summary>
    public static string Id(WGLetterReaction reaction) => reaction.ToString().ToLowerInvariant();

    /// <summary>The reaction a panel name stands for.</summary>
    public static bool TryParse(string id, out WGLetterReaction reaction)
    {
        foreach (var candidate in All)
        {
            if (Id(candidate) != id)
                continue;
            reaction = candidate;
            return true;
        }

        reaction = default;
        return false;
    }

    /// <summary>One of the pool, from a roll between 0 and 1; null when the pool is empty.</summary>
    public static WGLetterReaction? FromPool(WGLetterSettings settings, float roll)
    {
        if (settings.Pool.Count == 0)
            return null;

        // Counted in the fixed order, as a set has none of its own.
        var at = Math.Clamp((int) (roll * settings.Pool.Count), 0, settings.Pool.Count - 1);
        foreach (var reaction in All)
        {
            if (settings.Pool.Contains(reaction) && at-- == 0)
                return reaction;
        }

        return null;
    }

    /// <summary>What a click does on a visit: the panel's choice, else the visit's own pick while the pool still has it.</summary>
    public static WGLetterReaction? ForVisit(WGLetterSettings settings, WGLetterReaction? picked, float roll)
    {
        if (settings.Click is { } forced)
            return forced;
        return picked is { } kept && settings.Pool.Contains(kept) ? kept : FromPool(settings, roll);
    }
}
