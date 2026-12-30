using Content.Client._WG.PixelShift;
using Content.Client._WG.DisplayOptions;
using Robust.Client.Player;
using Content.Shared._WG.CCVar;
using Content.Shared._WG.Intimacy;
using Content.Shared.GameTicking;
using Content.Shared.Popups;
using Robust.Client.GameObjects;
using Robust.Client.UserInterface;
using Robust.Shared.Configuration;
using Robust.Shared.Prototypes;

namespace Content.Client._WG.Intimacy;

/// <summary>Show one private panel. Closing it also withdraws consent for the active session.</summary>
public sealed partial class IntimacySystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IUserInterfaceManager _ui = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private IPrototypeManager _proto = default!;

    private IntimacyWindow? _window;
    [Dependency] private WGWorldEffectsSystem _worldEffects = default!;
    [Dependency] private IPlayerManager _player = default!;
    private PleasureVision _vision = default!;

    /// <summary>The current server revision, or zero when no panel is open.</summary>
    public int Revision => _window?.Revision ?? 0;

    /// <summary>Whether the local player has an open session.</summary>
    public bool IsOpen => _window?.IsOpen == true;

    public override void Initialize()
    {
        base.Initialize();
        UpdatesAfter.Add(typeof(AnimationPlayerSystem));
        UpdatesAfter.Add(typeof(AppearanceSystem));
        UpdatesBefore.Add(typeof(WGPixelShiftVisualsSystem));
        SubscribeNetworkEvent<IntimacyView>(OnView);
        SubscribeNetworkEvent<NearbyInteractionLine>(line =>
        {
            if (WolfgateCVars.AllowsAnatomy(_cfg) && _cfg.GetCVar(WolfgateCVars.IntimacyEnabled))
                IntimacyWindow.NearbyLine(_ui, line);
        });
        _vision = new PleasureVision(_player, _cfg);
        _worldEffects.Collect += _vision.Collect;
        _overlays.AddOverlay(_effects = new InteractionOverlay(() => _window?.SelectedVessel));
        SubscribeNetworkEvent<InteractionCue>(OnCue);
        SubscribeNetworkEvent<InteractionResidue>(OnResidue);
        SubscribeNetworkEvent<BladderPuddle>(OnPuddle);
        Subs.CVar(_cfg, WolfgateCVars.IntimacyUrinationEnabled, enabled =>
        {
            if (!enabled)
                _effects.Clear();
        });
        Subs.CVar(_cfg, WolfgateCVars.IntimacyFluids, enabled =>
        {
            if (!enabled)
            {
                _effects.Clear();
                ExpireStains(true);
            }
        });
        Subs.CVar(_cfg, WolfgateCVars.IntimacyClimaxEnabled, OnFlag);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => OnFlag(false));
        Subs.CVar(_cfg, WolfgateCVars.IntimacyNsfwEnabled, OnFlag);
        Subs.CVar(_cfg, WolfgateCVars.AnatomyEnabled, OnFlag);
        Subs.CVar(_cfg, WolfgateCVars.IntimacyEnabled, OnFlag);
        Subs.CVar(_cfg, WolfgateCVars.IntimacyPositions, OnFlag);
        Subs.CVar(_cfg, WolfgateCVars.IntimacyPhysiology, OnFlag);
        Subs.CVar(_cfg, WolfgateCVars.IntimacyReactions, OnFlag);
        Subs.CVar(_cfg, WolfgateCVars.IntimacySpecies, OnFlag);
        Subs.CVar(_cfg, WolfgateCVars.IntimacyPairing, OnFlag);
        Subs.CVar(_cfg, WolfgateCVars.IntimacyContinuity, OnFlag);
    }

    private void OnFlag(bool enabled)
    {
        if (!enabled)
        {
            _effects.Clear();
            ExpireStains(true);
            _recentBeats.Clear();
            Close();
        }
    }

    public override void Shutdown()
    {
        Close();
        RestoreMotion();
        ExpireStains(true);
        _worldEffects.Collect -= _vision.Collect;
        _overlays.RemoveOverlay<InteractionOverlay>();
        base.Shutdown();
    }

    private void Close()
    {
        _vision.Clear();
        ClearLayer();
        _motion = null;
        _releasedAt = null;
        var window = _window;
        _window = null;
        window?.Close();
    }

    private void OnView(IntimacyView view)
    {
        if (view.Phase == IntimacyPhase.Closed || !WolfgateCVars.AllowsAnatomy(_cfg)
            || !_cfg.GetCVar(WolfgateCVars.IntimacyEnabled))
        {
            Close();
            return;
        }

        _vision.Apply(view);
        _layerView = view.Layer is InteractionLayer.Self or InteractionLayer.Partner ? view : null;
        if (_layerView == null)
            ClearLayer();
        if (view.Discreet || view.Hold != PartnerHold.None || view.Phase == IntimacyPhase.Attached)
            _releasedAt = null;
        else if (_motion is { } old && (old.Hold != PartnerHold.None || old.Posed && !view.Posed)
            && view.Posture != null)
        {
            BeginRelease(old);
            Play("Effects/rustle2", -20f, 0.9f);
        }

        if ((view.Posed || view.Hold != PartnerHold.None || view.Phase == IntimacyPhase.Active
             || view.Phase == IntimacyPhase.Attached && view.MutualTouch)
            && view.Posture != null && !view.Discreet && _cfg.GetCVar(WolfgateCVars.IntimacyPositions))
        {
            if (view.Hold != PartnerHold.None && view.Notice == $"wg-intimacy-pose-{view.Hold}")
                Play(view.Hold == PartnerHold.WallSlam ? "Effects/thudswoosh" : "Effects/rustle2", -15f, 1f);
            _motion = view;
        }
        else
            _motion = null;

        if (view.Phase == IntimacyPhase.Attached && _window?.IsAttached != true)
            _popup.PopupCursor(Loc.GetString("wg-intimacy-attached", ("seconds", view.KnotSeconds)));

        if (_window == null)
        {
            var window = new IntimacyWindow(_proto, _cfg, EntityManager, _player, _timing, request => RaiseNetworkEvent(request));
            _window = window;
            window.OnClose += () =>
            {
                if (_window != window)
                    return;

                ClearLayer();
                _motion = null;
                _releasedAt = null;
                _window = null;
                _vision.Clear();
                RaiseNetworkEvent(new IntimacyRequest(window.Revision, IntimacyCommand.End));
            };
            window.UpdateView(view);
            window.OpenToRight();
            return;
        }

        _window.UpdateView(view);
    }
}
