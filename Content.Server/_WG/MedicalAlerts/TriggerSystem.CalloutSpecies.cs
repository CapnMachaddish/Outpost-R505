using Content.Shared.Humanoid;

namespace Content.Server.Explosion.EntitySystems;

public sealed partial class TriggerSystem
{
    [Dependency] private SharedHumanoidAppearanceSystem _wgHumanoid = default!;

    /// <summary>
    /// The bracketed species in a tracking implant's call, or nothing for a body without one. A custom species name
    /// shows only while the wearer's face does, as when examining them.
    /// </summary>
    public string WGCalloutSpecies(EntityUid wearer)
    {
        return TryComp<HumanoidAppearanceComponent>(wearer, out var humanoid)
            ? $" ({_wgHumanoid.GetVisibleSpecies(wearer, humanoid)})"
            : string.Empty;
    }
}
