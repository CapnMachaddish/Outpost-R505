using Content.Shared._WG.Stealth;
using Content.Shared.Mobs.Systems;

namespace Content.Shared._WG.Moyo;

/// <summary>Whether a Moyo's mood shows in its lights right now, for the server's words and the client's pulse alike.</summary>
public sealed partial class WGMoyoMoodSystem : EntitySystem
{
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedPointLightSystem _light = default!;
    [Dependency] private WGCloakSystem _cloak = default!;

    /// <summary>Its lights have to be on, and the Moyo living and in plain sight.</summary>
    public bool IsShowing(Entity<WGMoyoMoodGlowComponent> ent)
    {
        return GetMood(ent) != WGMoyoMood.Steady && IsLit(ent) && !_cloak.IsCloaked(ent);
    }

    /// <summary>The mood its lights are in: the dead have none.</summary>
    public WGMoyoMood GetMood(Entity<WGMoyoMoodGlowComponent> ent)
    {
        return _mobState.IsDead(ent) ? WGMoyoMood.Steady : ent.Comp.Mood;
    }

    /// <summary>Whether the antenna torch is on.</summary>
    public bool IsLit(EntityUid uid)
    {
        return _light.TryGetLight(uid, out var light) && light.Enabled;
    }
}