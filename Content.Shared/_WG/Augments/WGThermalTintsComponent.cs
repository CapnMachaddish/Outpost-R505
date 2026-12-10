using System.Numerics;
using Content.Shared.Actions;
using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.Augments;

/// <summary>
/// Eyes whose night vision, on the body's <see cref="Content.Shared.Overlays.NightVisionComponent"/>, cycles off, each
/// phosphor in turn, then off. Their thermal is the body's
/// <see cref="Content.Shared._White.Overlays.ThermalVisionComponent"/>, pulsed by its own action like a PDV helmet's;
/// this mirrors the parts of it the client isn't sent.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class WGThermalTintsComponent : Component
{
    /// <summary>The night-vision phosphors the cycle steps through.</summary>
    [DataField(required: true), AutoNetworkedField]
    public List<Color> Phosphors = new();

    /// <summary>The phosphor in use, or -1 while night vision is off.</summary>
    [DataField, AutoNetworkedField]
    public int Index = -1;

    /// <summary>The body's own night-vision phosphor while a cycled one replaces it, given back when the cycle turns off.</summary>
    [DataField, AutoNetworkedField]
    public Color? BodyPhosphor;

    [DataField]
    public EntProtoId Action = "WGActionCycleThermalTint";

    [ViewVariables]
    public EntityUid? ActionEntity;

    /// <summary>The thermal vision's pulse length, which its own state leaves out; the client copies it back.</summary>
    [ViewVariables, AutoNetworkedField]
    public float ThermalPulseTime;

    /// <summary>The thermal vision's wash, which its own state leaves out; the client copies it back.</summary>
    [ViewVariables, AutoNetworkedField]
    public Vector3 ThermalTint;

    /// <summary>Played on every switch to a phosphor.</summary>
    [DataField]
    public SoundSpecifier? SwapSound = new SoundPathSpecifier("/Audio/_White/Items/Goggles/activate.ogg");

    /// <summary>Played over <see cref="SwapSound"/>: the lens settling on the new phosphor.</summary>
    [DataField]
    public SoundSpecifier? ChirpSound = new SoundPathSpecifier("/Audio/Machines/scan_finish.ogg",
        AudioParams.Default.WithPitchScale(1.35f).WithVolume(-4f));

    [DataField]
    public SoundSpecifier? OffSound = new SoundPathSpecifier("/Audio/_White/Items/Goggles/deactivate.ogg");
}

/// <summary>Steps the night vision to its next phosphor, or off.</summary>
public sealed partial class WGCycleThermalTintEvent : InstantActionEvent;

/// <summary>Raised on the body on the client, once, when the night vision switches; drives the swap glitch.</summary>
[ByRefEvent]
public readonly record struct WGThermalTintSwappedEvent(Color Color);
