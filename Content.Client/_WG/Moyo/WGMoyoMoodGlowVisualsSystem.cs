using Content.Shared._WG.DarkFlash;
using Content.Shared._WG.Moyo;
using Content.Shared._WG.Stealth;
using Robust.Client.GameObjects;
using Robust.Shared.Configuration;
using Robust.Shared.Timing;

namespace Content.Client._WG.Moyo;

/// <summary>
/// Pulses a Moyo's antenna torch in the mood it was given, with nothing sent for it but the mood, and puts the torch out on a cloaked one.
/// Darken Bright Flashes (<see cref="DarkFlashCVars.Enabled"/>) leaves a faint swell of each pulse.
/// </summary>
public sealed partial class WGMoyoMoodGlowVisualsSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _config = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedPointLightSystem _lights = default!;
    [Dependency] private WGCloakSystem _cloak = default!;
    [Dependency] private WGMoyoMoodSystem _mood = default!;

    private bool _soft;

    public override void Initialize()
    {
        base.Initialize();
        Subs.CVar(_config, DarkFlashCVars.Enabled, soft => _soft = soft, true);
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        var seconds = _timing.CurTime.TotalSeconds;
        var query = EntityQueryEnumerator<WGMoyoMoodGlowComponent, PointLightComponent>();
        while (query.MoveNext(out var uid, out var mood, out var light))
        {
            Draw((uid, mood), light, seconds);
        }
    }

    /// <summary>Sets one torch for this moment. Its mood goes on under a cloak, unseen.</summary>
    public void Draw(Entity<WGMoyoMoodGlowComponent> ent, PointLightComponent light, double seconds)
    {
        if (!light.Enabled)
        {
            ent.Comp.Light.Reset();
            return;
        }

        var share = ent.Comp.Light.Step(_mood.GetMood(ent), seconds, _soft);
        if (_cloak.IsCloaked(ent))
            share = 0f;

        _lights.SetEnergy(ent, ent.Comp.Energy * share, light);
    }
}