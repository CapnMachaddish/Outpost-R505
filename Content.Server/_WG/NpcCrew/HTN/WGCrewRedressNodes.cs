using System.Threading;
using System.Threading.Tasks;
using Content.Server._WG.NpcCrew.Components;
using Content.Server._WG.NpcCrew.Systems;
using Content.Server._WG.Numob.HTN;
using Content.Server.NPC;
using Content.Server.NPC.HTN;
using Content.Server.NPC.HTN.PrimitiveTasks;

namespace Content.Server._WG.NpcCrew.HTN;

/// <summary>Find a missing piece of personal gear aboard the ship.</summary>
[NumobRequires(typeof(WGCrewComponent))]
public sealed partial class WGCrewFindKitOperator : HTNOperator
{
    [Dependency] private IEntityManager _entManager = default!;
    private WGCrewOutfitSystem _outfits = default!;

    /// <summary>Key for the missing item.</summary>
    [DataField, NumobKey(true)]
    public string Key = "WGCrewKit";

    /// <summary>Key for the equipment slot.</summary>
    [DataField, NumobKey(true)]
    public string SlotKey = "WGCrewKitSlot";

    /// <summary>Key for the item location.</summary>
    [DataField, NumobKey(true)]
    public string CoordinatesKey = "WGCrewKitCoordinates";

    public override void Initialize(IEntitySystemManager sysManager)
    {
        base.Initialize(sysManager);
        _outfits = sysManager.GetEntitySystem<WGCrewOutfitSystem>();
    }

    public override Task<(bool Valid, Dictionary<string, object>? Effects)> Plan(NPCBlackboard blackboard, CancellationToken cancelToken)
    {
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        if (!_outfits.TryFindPiece(owner, out var piece, out var slot, out var coordinates))
            return Task.FromResult<(bool, Dictionary<string, object>?)>((false, null));

        return Task.FromResult<(bool, Dictionary<string, object>?)>((true, new Dictionary<string, object>
        {
            { Key, piece },
            { SlotKey, slot },
            { CoordinatesKey, coordinates },
        }));
    }

    public override void PlanShutdown(NPCBlackboard blackboard)
    {
        base.PlanShutdown(blackboard);
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        if (blackboard.ContainsKey(NumobBlackboard.PlanFailed)
            && blackboard.TryGetValue<EntityUid>(Key, out var piece, _entManager)
            && blackboard.TryGetValue<string>(SlotKey, out var slot, _entManager)
            && !_entManager.Deleted(piece) && !_outfits.Wears(owner, piece, slot))
            _outfits.GiveUp(owner, piece);

        blackboard.Remove<EntityUid>(Key);
        blackboard.Remove<string>(SlotKey);
    }
}

/// <summary>Recover the selected gear and equip it in its original slot.</summary>
[NumobRequires(typeof(WGCrewComponent))]
public sealed partial class WGCrewWearOperator : HTNOperator
{
    [Dependency] private IEntityManager _entManager = default!;
    private WGCrewOutfitSystem _outfits = default!;

    /// <summary>Key for the recovered item.</summary>
    [DataField]
    public string Key = "WGCrewKit";

    /// <summary>Key for the equipment slot.</summary>
    [DataField]
    public string SlotKey = "WGCrewKitSlot";

    public override void Initialize(IEntitySystemManager sysManager)
    {
        base.Initialize(sysManager);
        _outfits = sysManager.GetEntitySystem<WGCrewOutfitSystem>();
    }

    public override HTNOperatorStatus Update(NPCBlackboard blackboard, float frameTime)
    {
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        if (!blackboard.TryGetValue<EntityUid>(Key, out var piece, _entManager)
            || !blackboard.TryGetValue<string>(SlotKey, out var slot, _entManager))
            return HTNOperatorStatus.Failed;

        return _outfits.Wear(owner, piece, slot) ? HTNOperatorStatus.Finished : HTNOperatorStatus.Failed;
    }
}
