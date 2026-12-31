using System.Threading.Tasks;
using Content.Server.Preferences.Managers;
using Content.Shared.Preferences;
using Robust.Shared.Player;

namespace Content.Server._Mono.Persistence;

public sealed partial class PersistentProfileSystem : EntitySystem
{
    [Dependency] private IServerPreferencesManager _preferences = default!;
    [Dependency] private ISharedPlayerManager _players = default!;

    private ISawmill _sawmill = default!;

    public override void Initialize()
    {
        base.Initialize();

        _sawmill = Logger.GetSawmill("persistence");
    }

    public bool TryGetFlags(EntityUid uid, out IReadOnlyList<string> flags)
    {
        flags = [];
        if (!TryGetProfile(uid, out _, out _, out var profile))
            return false;

        flags = profile.Flags;
        return true;
    }

    public bool AddFlag(EntityUid uid, string key)
    {
        if (!TryGetProfile(uid, out var session, out var slot, out var profile) || profile.Flags.Contains(key))
            return false;

        // WOLFGATE(ProfileSaves): each change is made to the lists as they are when it is saved
        SaveProfile(session, slot, latest => latest.Flags.Contains(key)
            ? null
            : latest.WithPersistentData(new List<string>(latest.Flags) { key }, latest.Components, latest.Items));
        return true;
    }

    public bool RemoveFlag(EntityUid uid, string key)
    {
        if (!TryGetProfile(uid, out var session, out var slot, out var profile))
            return false;

        // WOLFGATE(ProfileSaves) START: each change is made to the lists as they are when it is saved
        if (!profile.Flags.Contains(key))
            return false;

        SaveProfile(session, slot, latest =>
        {
            var flags = new List<string>(latest.Flags);
            return flags.Remove(key) ? latest.WithPersistentData(flags, latest.Components, latest.Items) : null;
        });
        // WOLFGATE END
        return true;
    }

    private bool TryGetProfile(
        EntityUid uid,
        out ICommonSession session,
        out int slot,
        out HumanoidCharacterProfile profile)
    {
        session = default!;
        slot = default;
        profile = default!;

        // WOLFGATE(RaceDiona): what is on a body lent to someone isn't saved to the character of who has it
        if (HasComp<Content.Shared._WG.RaceDiona.WGBorrowedBodyComponent>(uid))
            return false;

        if (!_players.TryGetSessionByEntity(uid, out var foundSession) ||
            !_preferences.TryGetCachedPreferences(foundSession.UserId, out var preferences) ||
            preferences.SelectedCharacter is not HumanoidCharacterProfile humanoid)
        {
            return false;
        }

        session = foundSession;
        slot = preferences.SelectedCharacterIndex;
        profile = humanoid;
        return true;
    }

    // WOLFGATE(ProfileSaves): takes the change, not a profile worked out before a payment was saved
    private void SaveProfile(ICommonSession session, int slot, Func<HumanoidCharacterProfile, HumanoidCharacterProfile?> edit)
    {
        // WOLFGATE(SideServer) START: flags, items and components are the main server's to save
        if (_wgSide.IsSide)
        {
            _sawmill.Warning($"Persistent data of {session.UserId} was not changed: this is a side server.");
            return;
        }
        // WOLFGATE END

        _ = SaveProfileAsync();

        async Task SaveProfileAsync()
        {
            try
            {
                await _preferences.EditProfile(session.UserId, slot, edit); // WOLFGATE(ProfileSaves)
            }
            catch (Exception e)
            {
                _sawmill.Error($"Failed to save persistent data for {session.UserId}: {e}");
            }
        }
    }
}
