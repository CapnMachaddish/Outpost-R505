using System.Numerics;
using Content.Client._WG.DisplayOptions;
using Content.Shared._WG.Intimacy;
using Content.Shared.CCVar;
using Robust.Client.Player;
using Robust.Shared.Configuration;

namespace Content.Client._WG.Intimacy;

/// <summary>Private world effect driven by the owner's panel, independent of nearby cues.</summary>
internal sealed class PleasureVision(IPlayerManager player, IConfigurationManager config)
{
    private EntityUid? _owner;
    private float _target;
    private float _level;
    private const float Duration = 2.4f;
    private float _elapsed = Duration;

    private bool Enabled => !config.GetCVar(CCVars.ReducedMotion)
        && config.GetCVar(InteractionPreferences.ScreenEffects);

    /// <summary>Strength and reach of the corner tint.</summary>
    public float Warmth => Smooth((_level - 0.15f) / 0.85f);

    /// <summary>Soft focus in the last quarter of the meter.</summary>
    public float Blur => Smooth((_level - 0.75f) / 0.25f) * (1f - Surge);

    /// <summary>Release colour envelope, peaking at 280 milliseconds.</summary>
    public float Surge => Smooth(_elapsed / 0.28f) * Smooth((Duration - _elapsed) / (Duration - 0.28f));

    private static float Smooth(float value)
    {
        var t = Math.Clamp(value, 0f, 1f);
        return t * t * (3f - 2f * t);
    }

    internal void Clear()
    {
        _target = _level = 0;
        _elapsed = Duration;
        _owner = null;
    }

    internal void Apply(IntimacyView view)
    {
        if (_owner != player.LocalEntity)
            Clear();
        _owner = player.LocalEntity;
        _target = view.Phase == IntimacyPhase.Active && !view.Paused ? view.Pleasure / 100f : 0f;
        if (view.Released)
        {
            _elapsed = 0f;
            _level = 1f;
        }
    }

    /// <summary>Interpolate between action ticks and let focus return as colour peaks.</summary>
    internal void Advance(float dt)
    {
        if (_owner == null)
            return;
        if (_owner != player.LocalEntity || !Enabled)
        {
            Clear();
            return;
        }

        _elapsed = Math.Min(Duration, _elapsed + dt);
        var rate = _elapsed < Duration ? 1.35f : 6f;
        _level += (_target - _level) * (1f - MathF.Exp(-rate * dt));
    }

    internal void Collect(EntityUid owner, ref WGWorldEffects effects)
    {
        if (_owner != owner || !Enabled)
            return;

        var rose = Vector3.Lerp(new Vector3(0.92f, 0.07f, 0.28f), new Vector3(1f, 0.34f, 0.51f), Surge);
        effects.Soften(Blur);
        effects.Grade(0.58f * Surge, Vector3.Zero, Vector3.Zero);
        effects.TintEdges(Warmth, rose * Warmth * (0.24f + 0.12f * Surge));
    }
}
