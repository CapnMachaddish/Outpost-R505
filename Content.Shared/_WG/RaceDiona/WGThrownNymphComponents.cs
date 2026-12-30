using Content.Shared.Alert;
using Content.Shared.DoAfter;
using Content.Shared.Movement.Systems;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.RaceDiona;

/// <summary>What a plucked nymph does where it lands.</summary>
[Serializable, NetSerializable]
public enum WGNymphOrder : byte
{
    Fetch,
    Cling,
}

/// <summary>Someone with a nymph wrapped round a leg, who walks slower for it.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class WGClungToComponent : Component
{
    public const string Leg = "wg-nymph-leg";

    [ViewVariables, AutoNetworkedField]
    public float Slowdown;

    /// <summary>The rest is known to the server only.</summary>
    [ViewVariables]
    public EntityUid Nymph;

    [ViewVariables]
    public EntityUid Diona;

    [ViewVariables]
    public WGNymphOrder Order;

    [ViewVariables]
    public TimeSpan Until;

    [ViewVariables]
    public TimeSpan NextChirp;
}

/// <summary>A nymph with something small on its back, for everyone to see.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class WGNymphLoadComponent : Component
{
    [ViewVariables, AutoNetworkedField]
    public EntProtoId? Item;
}

/// <summary>Raised on a Diona that has pulled a nymph off itself.</summary>
[Serializable, NetSerializable]
public sealed partial class WGPluckNymphDoAfterEvent : DoAfterEvent
{
    /// <summary>The stomach or the lungs, or nothing for an extra nymph.</summary>
    [DataField]
    public WGNymphPart? Part;

    public WGPluckNymphDoAfterEvent(WGNymphPart? part)
    {
        Part = part;
    }

    public override DoAfterEvent Clone() => this;
}

/// <summary>Raised on whoever a nymph clung to when someone has pulled it off.</summary>
[Serializable, NetSerializable]
public sealed partial class WGPullOffNymphDoAfterEvent : SimpleDoAfterEvent;

/// <summary>Someone clicked the alert of the nymph on their leg to pull it off.</summary>
public sealed partial class WGPullOffNymphAlertEvent : BaseAlertEvent;

/// <summary>A nymph on the leg slows whoever drags it along.</summary>
public sealed partial class WGClungToSpeedSystem : EntitySystem
{
    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGClungToComponent, RefreshMovementSpeedModifiersEvent>(OnRefreshSpeed);
    }

    private void OnRefreshSpeed(Entity<WGClungToComponent> ent, ref RefreshMovementSpeedModifiersEvent args)
    {
        args.ModifySpeed(1f - ent.Comp.Slowdown);
    }
}