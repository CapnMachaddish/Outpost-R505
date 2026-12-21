using Content.Shared._WG.CombatMusic;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.Carcinoma;

/// <summary>Identifies the heart's Avatar and the track heard by nearby players.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class WGHeartAvatarComponent : Component
{
    /// <summary>Combat track for this fight.</summary>
    [DataField(required: true)]
    public ProtoId<WGCombatTrackPrototype> Track;

    /// <summary>Distance in metres at which the bar and music become active.</summary>
    [DataField]
    public float Range = 12f;
}
