using Content.Server.NPC;
using Content.Server.NPC.HTN.Preconditions;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Whitelist;

namespace Content.Server._WG.Numob.HTN.Preconditions;

/// <summary>Checks held items against a key or filter.</summary>
[NumobRequires]
public sealed partial class MobHoldingPrecondition : HTNPrecondition
{
    [Dependency] private IEntityManager _entManager = default!;

    /// <summary>Blackboard key of the one thing that counts.</summary>
    [DataField]
    public string? Key;

    [DataField]
    public EntityWhitelist? Whitelist;

    /// <summary>Met when the mob holds no such thing instead.</summary>
    [DataField]
    public bool Invert;

    public override bool IsMet(NPCBlackboard blackboard)
    {
        return Holds(blackboard) != Invert;
    }

    private bool Holds(NPCBlackboard blackboard)
    {
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        var hands = _entManager.System<SharedHandsSystem>();
        if (Key != null)
        {
            return blackboard.TryGetValue<EntityUid>(Key, out var item, _entManager) && !_entManager.Deleted(item)
                && hands.IsHolding(owner, item, out _);
        }

        var whitelist = _entManager.System<EntityWhitelistSystem>();
        foreach (var held in hands.EnumerateHeld(owner))
        {
            if (Whitelist == null || whitelist.IsValid(Whitelist, held))
                return true;
        }

        return false;
    }
}
