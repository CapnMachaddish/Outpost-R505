using System.Numerics;
using Content.Shared.Doors;
using Content.Shared.Movement.Systems;
using Content.Shared.Projectiles;
using Content.Shared.Prying.Components;
using Content.Shared.Throwing;
using Robust.Shared.Physics.Events;

namespace Content.Shared._WG.RaceOni.TornDoor;

/// <summary>What a torn door and the frame it left do on both sides, so the client guesses right.</summary>
public sealed partial class WGOniTornDoorRulesSystem : EntitySystem
{
    [Dependency] private SharedTransformSystem _transform = default!;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGOniDoorBearerComponent, RefreshMovementSpeedModifiersEvent>(OnSpeed);
        SubscribeLocalEvent<WGOniDoorlessComponent, BeforeDoorClosedEvent>(OnClose);
        SubscribeLocalEvent<WGOniDoorlessComponent, BeforePryEvent>(OnPry);
        SubscribeLocalEvent<WGOniTornDoorComponent, PreventCollideEvent>(OnCollide);
    }

    private void OnSpeed(Entity<WGOniDoorBearerComponent> ent, ref RefreshMovementSpeedModifiersEvent args)
    {
        args.ModifySpeed(ent.Comp.Speed, ent.Comp.Speed);
    }

    /// <summary>There is nothing left to shut.</summary>
    private void OnClose(Entity<WGOniDoorlessComponent> ent, ref BeforeDoorClosedEvent args)
    {
        args.Cancel();
    }

    private void OnPry(Entity<WGOniDoorlessComponent> ent, ref BeforePryEvent args)
    {
        args.Cancelled = true;
    }

    /// <summary>
    /// On the floor it is low: thrown things pass over it, and so do the shots of whoever is right behind it. Every other
    /// shot is stopped.
    /// </summary>
    private void OnCollide(Entity<WGOniTornDoorComponent> ent, ref PreventCollideEvent args)
    {
        if (args.Cancelled)
            return;

        if (HasComp<ThrownItemComponent>(args.OtherEntity) && !HasComp<ProjectileComponent>(args.OtherEntity))
        {
            args.Cancelled = true;
            return;
        }

        if (!TryComp<ProjectileComponent>(args.OtherEntity, out var shot) || shot.Shooter is not { } shooter || TerminatingOrDeleted(shooter))
            return;

        var from = _transform.GetMapCoordinates(shooter);
        var here = _transform.GetMapCoordinates(ent);
        var way = from.Position - here.Position;
        // The door stands on the edge of its tile it faces, so behind it is the other way.
        if (from.MapId == here.MapId && way.Length() <= ent.Comp.OverReach
            && Vector2.Dot(way, _transform.GetWorldRotation(ent).ToWorldVec()) < 0.45f)
            args.Cancelled = true;
    }
}
