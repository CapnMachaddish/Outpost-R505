using Content.Shared.Actions;
using Content.Shared.Whitelist;
using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.RaceResomi.FlutterHop;

/// <summary>A body with wings too small to fly on, but good for a hop.</summary>
[RegisterComponent]
public sealed partial class WGFlutterHopComponent : Component
{
    /// <summary>The action that hops. Its use delay is the cooldown.</summary>
    [DataField]
    public EntProtoId Action = "WGActionFlutterHop";

    /// <summary>How far a hop goes, in tiles.</summary>
    [DataField]
    public float Distance = 2f;

    /// <summary>The shortest hop worth making, in tiles. With no room to land that far off, there is none.</summary>
    [DataField]
    public float MinDistance = 1f;

    /// <summary>Speed in the air, in tiles a second.</summary>
    [DataField]
    public float Speed = 7f;

    [DataField]
    public float Stamina = 20f;

    /// <summary>How long it lies on the floor after flying into something.</summary>
    [DataField]
    public TimeSpan TumbleTime = TimeSpan.FromSeconds(2);

    /// <summary>Outer clothing there is no fluttering in.</summary>
    [DataField]
    public EntityWhitelist? Bulky;

    [DataField]
    public SoundSpecifier? Sound;

    [ViewVariables]
    public EntityUid? ActionEntity;
}

/// <summary>On a body in the middle of a hop.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class WGHoppingComponent : Component
{
    /// <summary>Where it took off, and where it is put back if it ends up in a place it can't be.</summary>
    [DataField, AutoNetworkedField]
    public EntityCoordinates Start;

    /// <summary>Where it means to land, on the grid it took off from.</summary>
    [DataField, AutoNetworkedField]
    public EntityCoordinates End;

    /// <summary>How far it should get, in tiles.</summary>
    [DataField, AutoNetworkedField]
    public float Distance;

    /// <summary>It is about to fly into something.</summary>
    [DataField, AutoNetworkedField]
    public bool Clips;

    /// <summary>What the hop cost, given back if there turns out to be nowhere to land. Server only.</summary>
    [ViewVariables]
    public float Paid;
}

/// <summary>Raised on a body that hops.</summary>
public sealed partial class WGFlutterHopActionEvent : InstantActionEvent;
