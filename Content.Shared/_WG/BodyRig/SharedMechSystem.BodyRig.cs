using Content.Shared.Humanoid;

namespace Content.Shared.Mech.EntitySystems;

public abstract partial class SharedMechSystem
{
    /// <summary>Whether a mech takes every hand of its pilot, as a custom body can have any number.</summary>
    private bool WgBlocksAll(EntityUid uid)
    {
        return CompOrNull<HumanoidAppearanceComponent>(uid)?.BodyRig != null;
    }
}
