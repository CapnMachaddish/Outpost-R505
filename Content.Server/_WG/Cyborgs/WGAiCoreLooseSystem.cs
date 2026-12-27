using Content.Server.Power.Components;
using Content.Server.Shuttles.Systems;
using Content.Server.Telephone;
using Content.Shared._Rat.Overwatch;
using Content.Shared.Silicons.StationAi;
using Content.Shared.Telephone;
using Robust.Server.GameObjects;

namespace Content.Server._WG.Cyborgs;

/// <summary>
/// Brings an AI's view home when its core is unwrenched, as the eye used to stay behind on the old ship while the client drew
/// the cameras of whatever ship the core was on, or a black screen in space. Wrenched down again, the core gets a new eye.
/// </summary>
public sealed partial class WGAiCoreLooseSystem : EntitySystem
{
    [Dependency] private SharedStationAiSystem _stationAi = default!;
    [Dependency] private ShuttleConsoleSystem _helms = default!;
    [Dependency] private TelephoneSystem _telephone = default!;
    [Dependency] private UserInterfaceSystem _ui = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<StationAiHolderComponent, AnchorStateChangedEvent>(OnAnchorChanged);
    }

    private void OnAnchorChanged(Entity<StationAiHolderComponent> ent, ref AnchorStateChangedEvent args)
    {
        // A split hull puts its machines on the new one, and a core on a map still loading gets its eye at map init.
        if (args.Detaching || args.Reanchoring || LifeStage(ent) != EntityLifeStage.MapInitialized
            || !TryComp<StationAiCoreComponent>(ent, out var core))
            return;

        if (!args.Anchored)
            Loosen((ent.Owner, core));
        else if (!TryComp<ApcPowerReceiverComponent>(ent, out var power) || !power.PowerDisabled && (!power.NeedsPower || power.Powered))
            _stationAi.WGRestoreEye((ent.Owner, core));
    }

    /// <summary>Ends whatever the AI was doing through its ship, then brings its view home.</summary>
    private void Loosen(Entity<StationAiCoreComponent> core)
    {
        // The first two give the view back to the eye, so it goes after them.
        if (_stationAi.TryGetHeld(new Entity<StationAiCoreComponent?>(core.Owner, core.Comp), out var ai))
        {
            RemComp<RatOverwatchWatchingComponent>(ai);
            _helms.RemovePilot(ai);
            _ui.CloseUserUis(ai);
        }

        _stationAi.WGLookFromCore(core);

        // A holopad that is hung up on sends the AI back to its eye, and there is none by now.
        if (TryComp<TelephoneComponent>(core, out var telephone) && _telephone.IsTelephoneEngaged((core.Owner, telephone)))
            _telephone.EndTelephoneCalls((core.Owner, telephone));
    }
}
