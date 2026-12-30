using Content.Shared.Whitelist;

namespace Content.Shared._WG.Augments;

/// <summary>Decides which step triggers a body with <see cref="WGNaturalTrapAvoiderComponent"/> doesn't set off.</summary>
public sealed partial class WGNaturalTrapAvoiderSystem : EntitySystem
{
    [Dependency] private EntityWhitelistSystem _whitelist = default!;

    /// <summary>What counts as a trap. Water, lava, xenonid eggs, resin holes and scales are step triggers too.</summary>
    private readonly EntityWhitelist _traps = new()
    {
        Components = new[]
        {
            "LandMine",
            "WGArmableMine",
            "TriggerOnStepTrigger", // Mousetraps, shards and barbed wire.
            "WGSnare",
            "XenoDeployedTraps",
            "Slippery",
        },
    };

    /// <summary>Whether a step trigger is a trap that this body avoids by nature.</summary>
    public bool Avoids(EntityUid tripper, EntityUid trigger)
    {
        return HasComp<WGNaturalTrapAvoiderComponent>(tripper) && _whitelist.IsValid(_traps, trigger);
    }
}