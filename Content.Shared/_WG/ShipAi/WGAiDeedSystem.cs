using Content.Shared.Silicons.StationAi;
using Robust.Shared.Containers;

namespace Content.Shared._WG.ShipAi;

/// <summary>Finds the deed card kept in an AI core.</summary>
public sealed partial class WGAiDeedSystem : EntitySystem
{
    /// <summary>The core's container for the card. The AI itself sits in another, which an intellicard empties.</summary>
    public const string ContainerId = "wg-ai-deed";

    [Dependency] private SharedContainerSystem _container = default!;

    /// <summary>The card of the core an AI sits in. False for an AI on an intellicard: the card stays in the core.</summary>
    public bool TryGetCard(EntityUid ai, out EntityUid card)
    {
        card = default;
        return TryGetCore(ai, out var core) && TryGetStored(core, out card);
    }

    /// <summary>The card kept in a core.</summary>
    public bool TryGetStored(EntityUid core, out EntityUid card)
    {
        card = default;
        if (!_container.TryGetContainer(core, ContainerId, out var container))
            return false;

        foreach (var item in container.ContainedEntities)
        {
            if (!HasComp<WGAiDeedCardComponent>(item))
                continue;

            card = item;
            return true;
        }

        return false;
    }

    /// <summary>The core an AI sits in.</summary>
    public bool TryGetCore(EntityUid ai, out EntityUid core)
    {
        core = default;
        if (!HasComp<StationAiHeldComponent>(ai) || !_container.TryGetContainingContainer(ai, out var seat) ||
            seat.ID != StationAiCoreComponent.Container || !HasComp<StationAiCoreComponent>(seat.Owner))
            return false;

        core = seat.Owner;
        return true;
    }
}
