using Content.Shared._WG.Contracts;

namespace Content.Server._WG.Contracts;

/// <summary>What other modules may ask of contracts: standing with a contractor, and a world's native fauna.</summary>
public sealed partial class WGContractSystem
{
    /// <summary>Adds standing with a contractor; negative takes it away. The reason shows on the standing card.</summary>
    public void GrantStanding(WGContractHolder holder, string contractor, int points, string? reason = null)
    {
        // A holder read off the mind by name still follows a rename made this round.
        AddStanding(Current(holder), contractor, points, reason);
    }

    /// <summary>Adds standing with a contractor to the character a mob is; false if the mob is no player character.</summary>
    public bool GrantStanding(EntityUid mob, string contractor, int points, string? reason = null)
    {
        if (HolderOf(mob) is not { } holder)
            return false;

        AddStanding(holder, contractor, points, reason);
        return true;
    }

    /// <summary>A world's native fauna pool, as planetside contracts arm their sites with; null for a world without one.</summary>
    public WGContractWorldFaunaPrototype? WorldFauna(string world)
    {
        return FaunaFor(world);
    }
}
