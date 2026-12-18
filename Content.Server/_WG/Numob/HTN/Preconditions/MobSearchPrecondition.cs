using Content.Server.NPC;
using Content.Server.NPC.HTN.Preconditions;

namespace Content.Server._WG.Numob.HTN.Preconditions;

/// <summary>Checks for a search role or pending alert.</summary>
[NumobRequires(typeof(MobSearchComponent))]
public sealed partial class MobSearchPrecondition : HTNPrecondition
{
    [Dependency] private IEntityManager _entManager = default!;
    private MobSearchSystem _search = default!;
    private MobSensesSystem _senses = default!;

    /// <summary>The search role the mob must hold. Unset, any search or pending alert counts.</summary>
    [DataField]
    public MobSearchRole? Role;

    /// <summary>Asks for an alert that has not become a search yet.</summary>
    [DataField]
    public bool Pending;

    public override void Initialize(IEntitySystemManager sysManager)
    {
        base.Initialize(sysManager);
        _search = sysManager.GetEntitySystem<MobSearchSystem>();
        _senses = sysManager.GetEntitySystem<MobSensesSystem>();
    }

    public override bool IsMet(NPCBlackboard blackboard)
    {
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        if (!_entManager.TryGetComponent<MobSearchComponent>(owner, out var search))
            return false;

        var pending = _senses.TryGetAlert(owner, out _, out var kind) && kind != MobAlertKind.Contact;
        if (Pending || Role == null && pending)
            return pending;

        return _search.TryGetSearch((owner, search), out _) && (Role == null || search.Role == Role);
    }
}
