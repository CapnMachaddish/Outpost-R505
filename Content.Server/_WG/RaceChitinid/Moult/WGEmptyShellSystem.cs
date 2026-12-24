using System.Numerics;
using Content.Server.Destructible;
using Content.Shared._WG.RaceChitinid;
using Content.Shared._WG.ShipShields;
using Content.Shared.Destructible;
using Content.Shared.Humanoid;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Components;
using Content.Shared.Popups;
using Content.Shared.Projectiles;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map;
using Robust.Shared.Physics.Events;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.RaceChitinid.Moult;

/// <summary>
/// The shell left behind by a moult. It stands where it was left until anyone touches it or walks into it.
/// Beams and slow rounds break it too, and every shot flies on: its fixture is a sensor, so nothing can hide behind it.
/// </summary>
public sealed partial class WGEmptyShellSystem : EntitySystem
{
    [Dependency] private DestructibleSystem _destructible = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    /// <summary>How near the middle of the shell a beam has to pass. The radius of its fixture.</summary>
    private const float Width = 0.3f;

    /// <summary>How much darker than the body the shell is.</summary>
    private const float Shade = 0.55f;

    private static readonly SoundSpecifier Break = new SoundPathSpecifier("/Audio/Effects/snap.ogg");

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGEmptyShellComponent, InteractHandEvent>(OnTouched);
        SubscribeLocalEvent<WGEmptyShellComponent, InteractUsingEvent>(OnProdded);
        SubscribeLocalEvent<WGEmptyShellComponent, StartCollideEvent>(OnCrossed);
        SubscribeLocalEvent<WGEmptyShellComponent, DestructionEventArgs>(OnBroken);
        SubscribeLocalEvent<WGShipShieldHitscanTraceEvent>(OnBeam, after: new[] { typeof(WGShipShieldHitscanSystem) });
    }

    /// <summary>Leaves a body's shell where it stands, facing the way it faces.</summary>
    public EntityUid Leave(EntityUid maker, EntProtoId prototype)
    {
        var shell = SpawnAtPosition(prototype, Transform(maker).Coordinates);
        _transform.SetWorldRotation(shell, _transform.GetWorldRotation(maker));

        var empty = EnsureComp<WGEmptyShellComponent>(shell);
        empty.Maker = maker;
        if (TryComp<HumanoidAppearanceComponent>(maker, out var humanoid))
        {
            var skin = humanoid.SkinColor;
            empty.Color = new Color(skin.R * Shade, skin.G * Shade, skin.B * Shade);
            empty.Female = humanoid.Sex == Sex.Female;
        }

        Dirty(shell, empty);
        return shell;
    }

    private void OnTouched(Entity<WGEmptyShellComponent> ent, ref InteractHandEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        FallApart(ent);
    }

    private void OnProdded(Entity<WGEmptyShellComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        FallApart(ent);
    }

    /// <summary>Someone walks into it, or a shot slow enough for physics to see goes through it.</summary>
    private void OnCrossed(Entity<WGEmptyShellComponent> ent, ref StartCollideEvent args)
    {
        var shot = args.OtherFixtureId == SharedProjectileSystem.ProjectileFixture && HasComp<ProjectileComponent>(args.OtherEntity);
        if (shot || args.OtherEntity != ent.Comp.Maker && HasComp<MobStateComponent>(args.OtherEntity))
            FallApart(ent);
    }

    /// <summary>A beam, as far as it gets: this event is raised for every beam once ship shields have had their say.</summary>
    private void OnBeam(ref WGShipShieldHitscanTraceEvent args)
    {
        if (!args.ProbeOnly)
            BreakAlong(_transform.ToMapCoordinates(args.Trace.FromCoordinates), args.Trace.ShotDirection * args.Trace.DistanceTried);
    }

    /// <summary>Breaks every shell a beam crosses on its way.</summary>
    private void BreakAlong(MapCoordinates from, Vector2 travel)
    {
        var length = travel.LengthSquared();
        var shells = EntityQueryEnumerator<WGEmptyShellComponent>();
        while (shells.MoveNext(out var uid, out _))
        {
            var spot = _transform.GetMapCoordinates(uid);
            if (spot.MapId != from.MapId)
                continue;

            var offset = spot.Position - from.Position;
            var along = length > 0f ? Math.Clamp(Vector2.Dot(offset, travel) / length, 0f, 1f) : 0f;
            if ((offset - travel * along).LengthSquared() <= Width * Width)
                FallApart(uid);
        }
    }

    private void FallApart(EntityUid shell)
    {
        if (!TerminatingOrDeleted(shell) && !EntityManager.IsQueuedForDeletion(shell))
            _destructible.DestroyEntity(shell);
    }

    private void OnBroken(Entity<WGEmptyShellComponent> ent, ref DestructionEventArgs args)
    {
        var spot = Transform(ent).Coordinates;
        _audio.PlayPvs(Break, spot);
        _popup.PopupCoordinates(Loc.GetString("wg-chitinid-shell-breaks"), spot);
    }
}
