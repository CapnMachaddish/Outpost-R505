using Robust.Shared.Input;

namespace Content.Shared._WG.VerbHotkeys;

/// <summary>Keys that each run a verb of the player's choosing on what is under the cursor. Unbound by default.</summary>
[KeyFunctions]
public static class WGVerbHotkeyKeys
{
    public static readonly BoundKeyFunction WGVerbHotkeyFirst = "WGVerbHotkeyFirst";
    public static readonly BoundKeyFunction WGVerbHotkeySecond = "WGVerbHotkeySecond";
    public static readonly BoundKeyFunction WGVerbHotkeyThird = "WGVerbHotkeyThird";
    public static readonly BoundKeyFunction WGVerbHotkeyFourth = "WGVerbHotkeyFourth";

    /// <summary>The keys in slot order.</summary>
    public static readonly BoundKeyFunction[] Slots =
    {
        WGVerbHotkeyFirst, WGVerbHotkeySecond, WGVerbHotkeyThird, WGVerbHotkeyFourth,
    };
}
