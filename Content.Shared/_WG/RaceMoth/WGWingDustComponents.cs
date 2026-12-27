using Content.Shared.Actions;
using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.RaceMoth;

/// <summary>Shakes the dust off the wings.</summary>
public sealed partial class WGWingDustActionEvent : InstantActionEvent;

/// <summary>
/// Wings that shed dust when shaken. The dust only glitters: it hides nothing, blocks no one's view and doesn't burn. For
/// a while afterwards the wings don't fly.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class WGWingDustComponent : Component
{
    [DataField]
    public EntProtoId Action = "WGActionWingDust";

    [ViewVariables]
    public EntityUid? ActionEntity;

    /// <summary>How far the dust settles, in tiles.</summary>
    [DataField]
    public float Reach = 1.5f;

    /// <summary>The wait between two shakes.</summary>
    [DataField]
    public TimeSpan Wait = TimeSpan.FromMinutes(5);

    /// <summary>How long the dust glitters.</summary>
    [DataField]
    public TimeSpan Glitter = TimeSpan.FromMinutes(10);

    /// <summary>How long the wings stay too bare to fly.</summary>
    [DataField]
    public TimeSpan Bare = TimeSpan.FromMinutes(1);

    /// <summary>The most people and items one shake dusts, nearest first.</summary>
    [DataField]
    public int MaxDusted = 30;

    [DataField]
    public EntProtoId Puff = "WGEffectWingDustPuff";

    [DataField]
    public EntProtoId Floor = "WGWingDustOnFloor";

    [DataField]
    public SoundSpecifier Sound = new SoundPathSpecifier("/Audio/_Goobstation/Effects/moth_wings.ogg", AudioParams.Default.WithVolume(-3f));

    /// <summary>When the wings can fly again. Networked, so the owner's client refuses to take off as well.</summary>
    [ViewVariables, AutoNetworkedField]
    public TimeSpan BareUntil;

    [ViewVariables]
    public TimeSpan NextShake;
}

/// <summary>Wing dust on a person, an item or a floor. Everyone sees it glitter where light falls on it. Never saved.</summary>
[RegisterComponent, UnsavedComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class WGWingDustedComponent : Component
{
    [ViewVariables, AutoNetworkedField]
    public Color Color = Color.White;

    /// <summary>How far from the middle of it the specks lie, in tiles.</summary>
    [DataField, AutoNetworkedField]
    public float Spread = 0.2f;

    /// <summary>Server: when it wears off.</summary>
    [ViewVariables]
    public TimeSpan Until;
}
