using Content.Server.Physics.Controllers;
using Content.Shared._WG.AiCockpit;
using Content.Shared._WG.Shuttles;
using Content.Shared.Movement.Components;
using Content.Shared.Popups;
using Content.Shared.Shuttles.Components;
using Content.Shared.Silicons.StationAi;
using Robust.Shared.Configuration;
using Robust.Shared.Player;

namespace Content.Server._WG.AiCockpit;

/// <summary>
/// Gives an AI at the helm its view back while it holds a key. Piloting takes the movement relay off the AI, so this puts it
/// back for as long as the key is down, marked by <see cref="WGAiFreeEyeComponent"/>. Nothing the AI holds steers the ship
/// meanwhile, so it keeps its heading. Whatever takes the AI off the helm or out of its body ends it, key or no key.
/// </summary>
public sealed partial class WGAiFreeEyeSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private MoverController _mover = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedStationAiSystem _stationAi = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<WGAiFreeEyeEvent>(OnFreeEye);
        SubscribeLocalEvent<WGAiFreeEyeComponent, PlayerDetachedEvent>(OnDetached);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var query = EntityQueryEnumerator<WGAiFreeEyeComponent>();
        while (query.MoveNext(out var ai, out _))
        {
            if (!MayFree(ai))
                Pin(ai);
        }
    }

    /// <summary>A player who is gone never lets go of the key.</summary>
    private void OnDetached(Entity<WGAiFreeEyeComponent> ent, ref PlayerDetachedEvent args)
    {
        Pin(ent);
    }

    private void OnFreeEye(WGAiFreeEyeEvent args, EntitySessionEventArgs session)
    {
        if (session.SenderSession.AttachedEntity is not { } ai)
            return;

        if (!args.Held)
            Pin(ai);
        else if (!Free(ai) && HasComp<StationAiHeldComponent>(ai) && CompOrNull<ShuttleCameraComponent>(ai) is { View: not ShuttleCameraView.Helm })
            _popup.PopupCursor(Loc.GetString("wg-ai-free-eye-camera"), ai, PopupType.MediumCaution);
    }

    /// <summary>Whether an AI is at a helm, with an eye, and doesn't look through a camera on the hull.</summary>
    private bool MayFree(EntityUid ai)
    {
        return _cfg.GetCVar(AiCockpitCVars.FreeEye)
            && HasComp<StationAiHeldComponent>(ai)
            && !_stationAi.WGLooksFromCore(ai)
            && CompOrNull<PilotComponent>(ai)?.Console != null
            && CompOrNull<ShuttleCameraComponent>(ai) is not { View: not ShuttleCameraView.Helm };
    }

    /// <summary>Lets an AI's movement keys steer its view again. False if it may not.</summary>
    public bool Free(EntityUid ai)
    {
        if (!MayFree(ai)
            || !TryComp<PausedPilotingRelayComponent>(ai, out var paused)
            || TerminatingOrDeleted(paused.RelayTarget)
            || !TryComp<InputMoverComponent>(ai, out var mover))
            return false;

        // Where the view goes back to if it is let go of off the ship.
        var eye = paused.RelayTarget;
        var before = EnsureComp<WGAiFreeEyeComponent>(ai);
        before.Eye = eye;
        if (IsAboard(ai, eye))
            before.Place = Transform(eye).Coordinates;

        _mover.WgReleaseHeldInput(ai);
        _mover.SetRelay(ai, paused.RelayTarget);

        // The relay asks whether the AI can move, which a pilot can't.
        mover.CanMove = true;
        Dirty(ai, mover);
        return true;
    }

    /// <summary>
    /// Ends it, and brings the view back aboard. At the helm the view is pinned again; leaving the helm has given it back for good.
    /// </summary>
    public void Pin(EntityUid ai)
    {
        if (!BringBack(ai) || !HasComp<StationAiHeldComponent>(ai) || CompOrNull<PilotComponent>(ai)?.Console == null)
            return;

        // Neither the view nor the ship goes on with a key that was down until now.
        _mover.WgReleaseHeldInput(ai);
        RemComp<RelayInputMoverComponent>(ai);
        if (!TryComp<InputMoverComponent>(ai, out var mover))
            return;

        mover.CanMove = false;
        Dirty(ai, mover);
    }

    /// <summary>
    /// A view let go of off the ship would stay behind as the ship flies on. It goes back to where it was before the key, or to
    /// the core if that was off the ship too. False if the view wasn't free.
    /// </summary>
    private bool BringBack(EntityUid ai)
    {
        if (!TryComp<WGAiFreeEyeComponent>(ai, out var before))
            return false;

        var (eye, place) = (before.Eye, before.Place);
        RemComp(ai, before);
        if (TerminatingOrDeleted(ai) || TerminatingOrDeleted(eye) || IsAboard(ai, eye) || Transform(ai).GridUid is not { } ship)
            return true;

        if (place.EntityId != ship)
            place = _transform.WithEntityId(Transform(ai).Coordinates, ship);
        _transform.SetCoordinates(eye, place);
        return true;
    }

    /// <summary>Whether an AI's view is over its own ship.</summary>
    private bool IsAboard(EntityUid ai, EntityUid eye) => Transform(ai).GridUid is { } ship && Transform(eye).GridUid == ship;
}
