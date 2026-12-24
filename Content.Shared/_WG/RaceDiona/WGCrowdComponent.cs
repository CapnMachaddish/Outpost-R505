using Content.Shared._NF.Cloning;
using Content.Shared.DoAfter;
using Content.Shared.Movement.Systems;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.RaceDiona;

/// <summary>What an extra nymph does while it is part of the body.</summary>
[Serializable, NetSerializable]
public enum WGNymphPost : byte
{
    None,
    Branch,
    Bark,
    Nurse,
}

/// <summary>An extra nymph, in the body or out of it. What its bark has taken goes with it, and heals once it is left alone for long enough.</summary>
public sealed class WGCrowdNymph
{
    public WGNymphPost Post;
    public float Soaked;
    public TimeSpan HealsAt;
}

/// <summary>
/// A Diona that takes more nymphs into itself. A clone starts with none, and with the size the body had before the first
/// one, which is why that is all of this that is copied.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class WGCrowdComponent : Component, ITransferredByCloning
{
    /// <summary>How many extra nymphs are in the body, for its pace.</summary>
    [ViewVariables, AutoNetworkedField]
    public int Count;

    [ViewVariables]
    public List<WGCrowdNymph> Extras = new();

    /// <summary>The size the body was made with, while it is larger than that.</summary>
    [DataField]
    public float? OwnHeight;

    [DataField]
    public float? OwnWidth;

    [DataField]
    public EntProtoId Nymph = "WGSpareNymph";

    /// <summary>How many extra nymphs belong to it, in the body and out of it.</summary>
    [DataField]
    public int MaxExtras = 3;

    /// <summary>How long one takes to bud in bright light, fed and watered, and how long while rooted there.</summary>
    [DataField]
    public TimeSpan BudTime = TimeSpan.FromMinutes(25);

    [DataField]
    public TimeSpan RootedBudTime = TimeSpan.FromMinutes(15);

    [DataField]
    public TimeSpan Interval = TimeSpan.FromSeconds(10);

    [DataField]
    public float HungerFloor = 100f;

    [DataField]
    public float ThirstFloor = 300f;

    /// <summary>What each one costs: pace, size and food.</summary>
    [DataField]
    public float Slowdown = 0.05f;

    [DataField]
    public float Growth = 0.08f;

    [DataField]
    public float Appetite = 0.5f;

    /// <summary>What a nymph takes as bark before it drops off.</summary>
    [DataField]
    public float BarkSoak = 35f;

    /// <summary>How long after the last hit it took a nymph is whole again. One that broke is no bark until then.</summary>
    [DataField]
    public TimeSpan BarkHealTime = TimeSpan.FromMinutes(10);

    [DataField]
    public TimeSpan BarkStun = TimeSpan.FromSeconds(10);

    [DataField]
    public TimeSpan PostTime = TimeSpan.FromSeconds(5);

    [DataField]
    public TimeSpan NurseDelay = TimeSpan.FromSeconds(3);

    [DataField]
    public TimeSpan NurseTime = TimeSpan.FromMinutes(10);

    /// <summary>How much of the next one has grown, from 0 to 1.</summary>
    [ViewVariables]
    public float Bud;

    [ViewVariables]
    public TimeSpan NextLook;
}

/// <summary>A third hand grown by a Diona. One pair of cuffs binds it with the others.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class WGBranchHandComponent : Component;

/// <summary>Raised on a Diona that has moved one of its extra nymphs to another post.</summary>
[Serializable, NetSerializable]
public sealed partial class WGPostNymphDoAfterEvent : DoAfterEvent
{
    [DataField]
    public int Index;

    [DataField]
    public WGNymphPost Post;

    public WGPostNymphDoAfterEvent(int index, WGNymphPost post)
    {
        Index = index;
        Post = post;
    }

    public override DoAfterEvent Clone() => this;
}

/// <summary>Raised on a Diona that has set a nurse on someone.</summary>
[Serializable, NetSerializable]
public sealed partial class WGNurseNymphDoAfterEvent : SimpleDoAfterEvent;

/// <summary>A crowd is slower for every nymph it holds.</summary>
public sealed partial class WGCrowdSpeedSystem : EntitySystem
{
    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGCrowdComponent, RefreshMovementSpeedModifiersEvent>(OnRefreshSpeed);
    }

    private void OnRefreshSpeed(Entity<WGCrowdComponent> ent, ref RefreshMovementSpeedModifiersEvent args)
    {
        var speed = Math.Max(0.1f, 1f - ent.Comp.Slowdown * ent.Comp.Count);
        args.ModifySpeed(speed, speed);
    }
}
