using Content.Shared.Preferences;
using Robust.Shared.Network;

namespace Content.Server._Mono.Persistence;

public sealed partial class PersistentProfileSystem
{
    /// <summary>
    /// Adds a flag to one saved character, by slot. The name has to match, so a character the player has replaced since
    /// doesn't get it. False if the player is gone or has the flag already.
    /// </summary>
    public bool WgAddFlag(NetUserId user, int slot, string name, string key)
    {
        if (!_players.TryGetSessionById(user, out var session)
            || !_preferences.TryGetCachedPreferences(user, out var preferences)
            || !preferences.Characters.TryGetValue(slot, out var character)
            || character is not HumanoidCharacterProfile profile
            || profile.Name != name || profile.Flags.Contains(key))
            return false;

        SaveProfile(session, slot, latest => latest.Name != name || latest.Flags.Contains(key)
            ? null
            : latest.WithPersistentData(new List<string>(latest.Flags) { key }, latest.Components, latest.Items));
        return true;
    }
}
