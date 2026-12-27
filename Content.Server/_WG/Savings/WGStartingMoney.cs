using System.Globalization;
using System.Linq;
using Content.Shared.Preferences;

namespace Content.Server._WG.Savings;

/// <summary>
/// The mark a new character carries in its server-owned flags until it has been played for a while, and what it can move
/// to savings meanwhile.
/// </summary>
public static class WGStartingMoney
{
    private const string Prefix = "WGStartingMoney:";

    /// <summary>How many minutes a new character is played before all of its bank can go to savings.</summary>
    public const int Minutes = 60;

    /// <summary>The mark of a character that has been played this many minutes.</summary>
    public static string Mark(int played = 0)
    {
        return Prefix + played.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>How many minutes are left before the mark comes off, or 0 for a character without one.</summary>
    public static int Left(HumanoidCharacterProfile profile)
    {
        if (profile.Flags.FirstOrDefault(IsMark) is not { } mark)
            return 0;

        // A mark that can't be read counts from the start.
        var played = int.TryParse(mark.AsSpan(Prefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var read) ? read : 0;
        return Math.Max(0, Minutes - played);
    }

    /// <summary>How much of the bank can go to savings now.</summary>
    public static int Movable(HumanoidCharacterProfile profile, int balance)
    {
        return Left(profile) > 0 ? Math.Max(0, balance - HumanoidCharacterProfile.DefaultBalance) : balance;
    }

    /// <summary>The character after this many more minutes of play, without its mark once they are all played.</summary>
    public static HumanoidCharacterProfile Play(HumanoidCharacterProfile profile, int minutes)
    {
        var left = Left(profile) - minutes;
        var flags = profile.Flags.Where(flag => !IsMark(flag)).ToList();
        if (left > 0)
            flags.Add(Mark(Minutes - left));

        return profile.WithPersistentData(flags, profile.Components, profile.Items);
    }

    /// <summary>Whether the character still carries a mark.</summary>
    public static bool IsMarked(HumanoidCharacterProfile profile)
    {
        return profile.Flags.Any(IsMark);
    }

    private static bool IsMark(string flag)
    {
        return flag.StartsWith(Prefix, StringComparison.Ordinal);
    }
}
