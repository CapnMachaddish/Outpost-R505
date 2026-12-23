using Content.Shared._WG.Wolfmed.Consciousness;
using Content.Shared.Mobs.Systems;

namespace Content.Shared._WG.DownedFriend;

/// <summary>Says who counts as down, for the sense and for what else goes by it.</summary>
public abstract partial class SharedWGDownedFriendSystem : EntitySystem
{
    [Dependency] private MobStateSystem _mobState = default!;

    /// <summary>Whether a body is Downed, unconscious or dead.</summary>
    public bool IsDowned(EntityUid uid)
    {
        return !TerminatingOrDeleted(uid) && (HasComp<WolfmedDownedComponent>(uid) || _mobState.IsIncapacitated(uid));
    }
}
