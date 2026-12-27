using System.Numerics;
using Content.Client.Clickable;
using Content.Client.ContextMenu.UI;
using Content.Shared._WG.RaceOni.TornDoor;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Input;
using Robust.Shared.Input.Binding;
using Robust.Shared.Prototypes;
using DrawDepth = Content.Shared.DrawDepth.DrawDepth;

namespace Content.Client._WG.RaceOni;

/// <summary>
/// Draws a torn door as the airlock it came from: upright on the side its bearer holds it, or on its side along the edge
/// of the tile it covers. Also turns the right mouse button into a shove for whoever carries one.
/// </summary>
public sealed partial class WGOniTornDoorVisualsSystem : EntitySystem
{
    [Dependency] private IComponentFactory _factory = default!;
    [Dependency] private IEyeManager _eye = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SpriteSystem _sprite = default!;

    /// <summary>How far from the middle of its bearer, or of its tile, the door is drawn, in tiles.</summary>
    private const float Held = 0.4f;
    private const float Laid = 0.38f;

    /// <summary>Seen from the side, and lying down, it is thinner than it is tall.</summary>
    private static readonly Vector2 Upright = new(0.85f, 0.95f);
    private static readonly Vector2 OnItsSide = new(0.55f, 1f);

    private const string ClosedState = "closed";

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGOniTornDoorComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<WGOniTornDoorComponent, AfterAutoHandleStateEvent>(OnState);
        CommandBinds.Builder
            .BindBefore(EngineKeyFunctions.UseSecondary, new PointerInputCmdHandler(OnSecondary, outsidePrediction: true), typeof(EntityMenuUIController))
            .Register<WGOniTornDoorVisualsSystem>();
    }

    /// <inheritdoc/>
    public override void Shutdown()
    {
        base.Shutdown();
        CommandBinds.Unregister<WGOniTornDoorVisualsSystem>();
    }

    private bool OnSecondary(in PointerInputCmdHandler.PointerInputCmdArgs args)
    {
        if (!TryComp<WGOniDoorBearerComponent>(_player.LocalEntity, out _))
            return false;

        // Over the frame the menu opens, for putting the door back.
        if (HasComp<WGOniDoorlessComponent>(args.EntityUid))
            return false;

        RaiseNetworkEvent(new WGOniDoorShoveRequestEvent());
        return true;
    }

    private void OnStartup(Entity<WGOniTornDoorComponent> ent, ref ComponentStartup args)
    {
        Dress(ent);
    }

    private void OnState(Entity<WGOniTornDoorComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        Dress(ent);
    }

    /// <summary>Gives it the shut look of its airlock, and has clicks go through it while someone carries it.</summary>
    private void Dress(Entity<WGOniTornDoorComponent> ent)
    {
        if (ent.Comp.Bearer != null)
            RemComp<ClickableComponent>(ent);
        else
            EnsureComp<ClickableComponent>(ent);

        if (ent.Comp.Look is not { } look || !_proto.TryIndex(look, out var airlock) || !airlock.TryComp<SpriteComponent>(out var from, _factory)
            || from.BaseRSI is not { } rsi || !rsi.TryGetState(ClosedState, out _) || !TryComp<SpriteComponent>(ent, out var sprite))
            return;

        _sprite.LayerSetRsi((ent.Owner, sprite), 0, rsi, ClosedState);
    }

    /// <inheritdoc/>
    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        var eye = _eye.CurrentEye.Rotation;
        var query = EntityQueryEnumerator<WGOniTornDoorComponent, SpriteComponent>();
        while (query.MoveNext(out var uid, out var door, out var sprite))
        {
            var held = TryComp<WGOniDoorBearerComponent>(door.Bearer, out var bearer);
            var facing = held ? bearer!.Facing : _transform.GetWorldRotation(uid);
            // The sprite keeps upright on the screen, so its place beside them is worked out as the screen shows it.
            var side = (facing + eye).ToWorldVec();
            _sprite.SetOffset((uid, sprite), side * (held ? Held : Laid));
            _sprite.SetScale((uid, sprite), held ? Upright : OnItsSide);
            _sprite.SetRotation((uid, sprite), held ? Angle.Zero : Angle.FromDegrees(90));
            _sprite.SetDrawDepth((uid, sprite), (int) (side.Y > 0.3f ? DrawDepth.BelowMobs : DrawDepth.OverMobs));
        }
    }
}
