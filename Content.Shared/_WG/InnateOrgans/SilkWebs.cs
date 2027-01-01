using Content.Shared.Actions;
using Content.Shared.Buckle.Components;
using Content.Shared.DoAfter;
using Content.Shared.Interaction.Events;
using Content.Shared.Inventory.Events;
using Content.Shared.Item;
using Content.Shared.Throwing;
using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.InnateOrgans;

/// <summary>Someone who spins enough silk to tie a person to a wall or a bed.</summary>
[RegisterComponent]
public sealed partial class WGWebSpinnerComponent : Component
{
    [DataField]
    public EntProtoId Action = "WGActionWebUp";

    [DataField]
    public EntityUid? ActionEntity;

    [DataField]
    public EntProtoId WallWeb = "WGSilkWebWall";

    [DataField]
    public EntProtoId BedWeb = "WGSilkWebBed";

    /// <summary>How long it takes to tie someone up.</summary>
    [DataField]
    public TimeSpan Time = TimeSpan.FromSeconds(6);

    [DataField]
    public float HungerCost = 12f;

    /// <summary>What a synthetic pays from its cell instead.</summary>
    [DataField]
    public float Charge = 60f;

    [DataField]
    public SoundSpecifier Sound = new SoundPathSpecifier("/Audio/Items/Handcuffs/rope_start.ogg");
}

/// <summary>The silk that holds someone. They are free once it is gone.</summary>
[RegisterComponent]
public sealed partial class WGSpunWebComponent : Component
{
    /// <summary>How long it takes someone else to tear it off by hand.</summary>
    [DataField]
    public TimeSpan TearTime = TimeSpan.FromSeconds(4);

    /// <summary>How long it takes whoever is in it to work loose.</summary>
    [DataField]
    public TimeSpan StruggleTime = TimeSpan.FromSeconds(60);

    [ViewVariables]
    public EntityUid? Victim;

    /// <summary>The wall it sticks to; null on a bed.</summary>
    [ViewVariables]
    public EntityUid? Wall;

    /// <summary>The middle of the tile in front of the wall, where the victim ends up.</summary>
    [ViewVariables]
    public EntityCoordinates Floor;
}

/// <summary>Stuck in silk, buckled to the web on a wall or to a bed under one.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class WGWebbedComponent : Component
{
    [ViewVariables]
    public EntityUid Web;
}

public sealed partial class WGWebUpActionEvent : EntityTargetActionEvent;

[Serializable, NetSerializable]
public sealed partial class WGWebUpDoAfterEvent : SimpleDoAfterEvent;

[Serializable, NetSerializable]
public sealed partial class WGStruggleWebDoAfterEvent : SimpleDoAfterEvent;

[Serializable, NetSerializable]
public sealed partial class WGTearWebDoAfterEvent : SimpleDoAfterEvent;

/// <summary>Raised on someone in silk when they or someone else try to get them out of it.</summary>
[ByRefEvent]
public readonly record struct WGWebUnbuckleEvent(EntityUid User);

/// <summary>Raised on someone in silk to see whether they have the strength to struggle.</summary>
[ByRefEvent]
public record struct WGStruggleAttemptEvent(bool Cancelled = false);

/// <summary>Keeps the webbed from doing anything with their hands or getting off, on their client as well.</summary>
public sealed partial class WebbedSystem : EntitySystem
{
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGWebbedComponent, UnbuckleAttemptEvent>(OnUnbuckle);
        SubscribeLocalEvent<WGWebbedComponent, InteractionAttemptEvent>(OnInteract);
        SubscribeLocalEvent<WGWebbedComponent, UseAttemptEvent>(OnCancel);
        SubscribeLocalEvent<WGWebbedComponent, ThrowAttemptEvent>(OnCancel);
        SubscribeLocalEvent<WGWebbedComponent, PickupAttemptEvent>(OnCancel);
        SubscribeLocalEvent<WGWebbedComponent, AttackAttemptEvent>(OnCancel);
        SubscribeLocalEvent<WGWebbedComponent, ChangeDirectionAttemptEvent>(OnCancel);
        SubscribeLocalEvent<WGWebbedComponent, IsEquippingAttemptEvent>(OnCancel);
        SubscribeLocalEvent<WGWebbedComponent, IsUnequippingAttemptEvent>(OnCancel);
    }

    private void OnUnbuckle(Entity<WGWebbedComponent> ent, ref UnbuckleAttemptEvent args)
    {
        args.Cancelled = true;

        // Without a popup something only asks whether it could, such as a pull.
        if (!args.Popup || args.User is not { } user)
            return;

        var ev = new WGWebUnbuckleEvent(user);
        RaiseLocalEvent(ent, ref ev);
    }

    private void OnInteract(Entity<WGWebbedComponent> ent, ref InteractionAttemptEvent args)
    {
        args.Cancelled = true;
    }

    private void OnCancel(Entity<WGWebbedComponent> ent, ref UseAttemptEvent args) => args.Cancel();

    private void OnCancel(Entity<WGWebbedComponent> ent, ref ThrowAttemptEvent args) => args.Cancel();

    private void OnCancel(Entity<WGWebbedComponent> ent, ref PickupAttemptEvent args) => args.Cancel();

    private void OnCancel(Entity<WGWebbedComponent> ent, ref AttackAttemptEvent args) => args.Cancel();

    private void OnCancel(Entity<WGWebbedComponent> ent, ref ChangeDirectionAttemptEvent args) => args.Cancel();

    private void OnCancel(Entity<WGWebbedComponent> ent, ref IsEquippingAttemptEvent args) => args.Cancel();

    private void OnCancel(Entity<WGWebbedComponent> ent, ref IsUnequippingAttemptEvent args) => args.Cancel();
}
