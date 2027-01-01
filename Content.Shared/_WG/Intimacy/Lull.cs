using Content.Shared._WG.InnateOrgans;
using Content.Shared.Eye.Blinding.Systems;
using Content.Shared.Interaction.Events;
using Content.Shared.Item;
using Content.Shared.Movement.Events;
using Content.Shared.Movement.Systems;
using Content.Shared.Standing;
using Content.Shared.Throwing;
using Robust.Shared.GameStates;

namespace Content.Shared._WG.Intimacy;

/// <summary>What Lull does to a body at one depth.</summary>
/// <param name="After">How long it has to act to get this deep.</param>
/// <param name="Speed">What their speed is multiplied by.</param>
/// <param name="Blur">How badly they see.</param>
public readonly record struct WGLullDepth(TimeSpan After, float Speed, float Blur);

/// <summary>
/// Lull in the blood of someone who opted in: they slow down, their senses go dull and in the end they can't move at all.
/// Unlike a stun it leaves them awake and in their private interaction. Only their own client is told.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class WGGlandLulledComponent : Component
{
    public override bool SendOnlyToOwner => true;

    public static readonly WGLullDepth[] Depths =
    {
        new(TimeSpan.Zero, 0.8f, 0f),
        new(TimeSpan.FromSeconds(20), 0.5f, 2f),
        new(TimeSpan.FromSeconds(40), 0.25f, 3.5f),
        new(TimeSpan.FromSeconds(60), 0f, 5f),
    };

    /// <summary>How deep they are, as an index into the depths.</summary>
    [DataField, AutoNetworkedField]
    public int Depth;

    /// <summary>The body won't do anything any more.</summary>
    public bool Limp => LifeStage <= ComponentLifeStage.Running && Depth == Depths.Length - 1;

    [ViewVariables]
    public TimeSpan Started;

    [ViewVariables]
    public TimeSpan NextLine;

    [ViewVariables]
    public TimeSpan NextPulse;
}

/// <summary>Slows the lulled, dulls their sight and keeps the limp from doing anything, on their client as well.</summary>
public sealed partial class LulledBodySystem : EntitySystem
{
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGGlandLulledComponent, RefreshMovementSpeedModifiersEvent>(OnSpeed);
        SubscribeLocalEvent<WGGlandLulledComponent, GetBlurEvent>(OnBlur);
        SubscribeLocalEvent<WGGlandLulledComponent, InteractionAttemptEvent>(OnInteract);
        SubscribeLocalEvent<WGGlandLulledComponent, WGStruggleAttemptEvent>(OnStruggle);
        SubscribeLocalEvent<WGGlandLulledComponent, UpdateCanMoveEvent>(OnCancel);
        SubscribeLocalEvent<WGGlandLulledComponent, StandAttemptEvent>(OnCancel);
        SubscribeLocalEvent<WGGlandLulledComponent, UseAttemptEvent>(OnCancel);
        SubscribeLocalEvent<WGGlandLulledComponent, ThrowAttemptEvent>(OnCancel);
        SubscribeLocalEvent<WGGlandLulledComponent, PickupAttemptEvent>(OnCancel);
        SubscribeLocalEvent<WGGlandLulledComponent, AttackAttemptEvent>(OnCancel);
    }

    private void OnSpeed(Entity<WGGlandLulledComponent> ent, ref RefreshMovementSpeedModifiersEvent args)
    {
        if (ent.Comp.LifeStage > ComponentLifeStage.Running)
            return;

        var speed = WGGlandLulledComponent.Depths[ent.Comp.Depth].Speed;
        args.ModifySpeed(speed, speed);
    }

    private void OnBlur(Entity<WGGlandLulledComponent> ent, ref GetBlurEvent args)
    {
        if (ent.Comp.LifeStage <= ComponentLifeStage.Running)
            args.Blur += WGGlandLulledComponent.Depths[ent.Comp.Depth].Blur;
    }

    private void OnInteract(Entity<WGGlandLulledComponent> ent, ref InteractionAttemptEvent args)
    {
        args.Cancelled |= ent.Comp.Limp;
    }

    private void OnStruggle(Entity<WGGlandLulledComponent> ent, ref WGStruggleAttemptEvent args)
    {
        args.Cancelled |= ent.Comp.Limp;
    }

    private void OnCancel(Entity<WGGlandLulledComponent> ent, ref UpdateCanMoveEvent args)
    {
        if (ent.Comp.Limp)
            args.Cancel();
    }

    private void OnCancel(Entity<WGGlandLulledComponent> ent, ref StandAttemptEvent args)
    {
        if (ent.Comp.Limp)
            args.Cancel();
    }

    private void OnCancel(Entity<WGGlandLulledComponent> ent, ref UseAttemptEvent args)
    {
        if (ent.Comp.Limp)
            args.Cancel();
    }

    private void OnCancel(Entity<WGGlandLulledComponent> ent, ref ThrowAttemptEvent args)
    {
        if (ent.Comp.Limp)
            args.Cancel();
    }

    private void OnCancel(Entity<WGGlandLulledComponent> ent, ref PickupAttemptEvent args)
    {
        if (ent.Comp.Limp)
            args.Cancel();
    }

    private void OnCancel(Entity<WGGlandLulledComponent> ent, ref AttackAttemptEvent args)
    {
        if (ent.Comp.Limp)
            args.Cancel();
    }
}
