using System.Numerics;
using Content.Client._WG.DisplayOptions;
using Content.Shared._WG.CCVar;
using Content.Shared._WG.Intimacy;
using Content.Shared.GameTicking;
using Robust.Client.Player;
using Robust.Client.UserInterface;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Configuration;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Client._WG.Intimacy;

/// <summary>Private chat lines and screen colour for the affected player.</summary>
public sealed partial class AphrodisiacSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private WGWorldEffectsSystem _worldEffects = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IUserInterfaceManager _ui = default!;

    private EntityUid? _owner;
    private int _roseTier = -1;
    private int _sunTier = -1;
    private float _rose;
    private float _sun;

    public override void Initialize()
    {
        base.Initialize();
        _worldEffects.Collect += Collect;
        SubscribeNetworkEvent<AphrodisiacView>(OnView);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => Clear());
        Subs.CVar(_cfg, WolfgateCVars.IntimacyAphrodisiacsEnabled, OnFlag);
        Subs.CVar(_cfg, WolfgateCVars.IntimacyEnabled, OnFlag);
        Subs.CVar(_cfg, WolfgateCVars.IntimacyNsfwEnabled, OnFlag);
        Subs.CVar(_cfg, WolfgateCVars.AnatomyEnabled, OnFlag);
    }

    public override void Shutdown()
    {
        _worldEffects.Collect -= Collect;
        base.Shutdown();
    }

    private void OnFlag(bool enabled)
    {
        if (!enabled)
            Clear();
    }

    private void Clear()
    {
        _owner = null;
        _roseTier = _sunTier = -1;
        _rose = _sun = 0f;
    }

    private void OnView(AphrodisiacView view)
    {
        if (!WolfgateCVars.AllowsAphrodisiacs(_cfg))
        {
            Clear();
            return;
        }

        if (_owner != _player.LocalEntity)
            Clear();
        _owner = _player.LocalEntity;
        var tier = Math.Max(view.RoseTier, view.SunTier);
        if (_roseTier < 0 && _sunTier < 0 && tier >= 0)
            _audio.PlayGlobal(new SoundPathSpecifier("/Audio/Effects/Fluids/glug.ogg"), Filter.Local(), false,
                AudioParams.Default.WithVolume(-15f).WithPitchScale(1.05f - 0.1f * tier));
        _roseTier = view.RoseTier;
        _sunTier = view.SunTier;
        if (view.Line != null)
            IntimacyWindow.PrivateLine(_ui, Loc.GetString(view.Line));
    }

    /// <summary>Fade each colour over about a second as its strength changes.</summary>
    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        if (_owner == null)
            return;
        if (_owner != _player.LocalEntity)
        {
            Clear();
            return;
        }

        float Step(float value, int tier)
        {
            var target = tier < 0 ? 0f : _proto.Index(AphrodisiacView.Profile).Tiers[tier].Overlay;
            return value + Math.Clamp(target - value, -0.4f * frameTime, 0.4f * frameTime);
        }
        _rose = Step(_rose, _roseTier);
        _sun = Step(_sun, _sunTier);
    }

    /// <summary>Rose lifts the midtones and edges. Sunbright catches lit surfaces in gold.</summary>
    private void Collect(EntityUid owner, ref WGWorldEffects effects)
    {
        if (_owner != owner || !WolfgateCVars.AllowsAphrodisiacs(_cfg)
            || !_cfg.GetCVar(InteractionPreferences.ScreenEffects))
            return;

        if (_rose > 0f)
        {
            effects.Grade(0f, new Vector3(0.27f, 0.025f, 0.12f) * _rose, Vector3.Zero);
            effects.TintEdges(_rose, new Vector3(0.39f, 0.03f, 0.13f) * _rose);
        }
        if (_sun > 0f)
            effects.Grade(0.44f * _sun, new Vector3(0.07f, 0.042f, 0f) * _sun, new Vector3(0.66f, 0.34f, 0.045f) * _sun);
    }
}
