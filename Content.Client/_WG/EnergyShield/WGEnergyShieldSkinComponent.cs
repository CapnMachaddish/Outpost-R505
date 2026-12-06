using Content.Shared._Shitmed.Targeting;
using Robust.Client.Graphics;

namespace Content.Client._WG.EnergyShield;

/// <summary>Client-side: the hex skin drawn over a body whose personal shield field is forming, up or breaking away.</summary>
[RegisterComponent]
public sealed partial class WGEnergyShieldSkinComponent : Component
{
    /// <summary>The emitter whose field this skin shows.</summary>
    [ViewVariables]
    public EntityUid Emitter;

    [ViewVariables]
    public ShaderInstance? Shader;

    /// <summary>When the field stopped running and began to disperse; null while it runs.</summary>
    [ViewVariables]
    public TimeSpan? OffAt;

    /// <summary>Set once the field has been seen bursting, so the skin goes with the burst instead of dispersing after.</summary>
    [ViewVariables]
    public bool Burst;

    /// <summary>The field's colour, kept so a skin still dispersing after its emitter is gone keeps its look.</summary>
    [ViewVariables]
    public Color Color = Color.White;

    /// <summary>How much of the skin shows, from 0 (hidden, no pass on the sprite) to 1.</summary>
    [ViewVariables]
    public float Presence;

    /// <summary>Until when an idle field stays shown after its last hit, charge loss or spin-up.</summary>
    [ViewVariables]
    public TimeSpan ShowUntil;

    /// <summary>Recent hits on the field, oldest first.</summary>
    [ViewVariables]
    public readonly List<WGEnergyShieldSkinHit> Hits = new();
}

/// <summary>A hit that rippled the field on one limb: its zone, and on a custom body its part, else -1.</summary>
public readonly record struct WGEnergyShieldSkinHit(TargetBodyPart Part, int Limb, TimeSpan At, bool Through);
