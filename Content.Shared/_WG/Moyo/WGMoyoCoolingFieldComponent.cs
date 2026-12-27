using Robust.Shared.GameStates;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._WG.Moyo;

/// <summary>
/// A worn emitter that wraps its wearer in a cold field while it is switched on (ItemToggle) and powered: it holds off
/// most of the heat the air brings in and takes some of the body's own heat out, both up to a cap in watts, so hot air
/// is covered and burning air overwhelms it. It does not form inside a suit that holds pressure, nor beside a running
/// energy shield. Driven by WGMoyoCoolingFieldSystem; WGMoyoCoolingFieldVisualsSystem draws its glow and shimmer.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class WGMoyoCoolingFieldComponent : Component
{
    /// <summary>Share of the heat coming in from outside that gets through the field, while the cap lasts.</summary>
    [DataField]
    public float PassShare = 0.05f;

    /// <summary>The most incoming heat the field holds off, in joules a second.</summary>
    [DataField]
    public float BlockWatts = 3000f;

    /// <summary>Kelvin over the wearer's normal temperature the field cools the body down to.</summary>
    [DataField]
    public float CoolAbove = 1f;

    /// <summary>The most heat the field takes out of the body, in joules a second.</summary>
    [DataField]
    public float CoolingWatts = 2000f;

    /// <summary>Seconds for the field to close about two thirds of an overheated core's gap to the skin.</summary>
    [DataField]
    public float CoreCoolSeconds = 20f;

    /// <summary>The item's colour (0-based, WGGags) that tints the field and its light.</summary>
    [DataField]
    public int ColorSlot = 2;

    /// <summary>The item's colour (0-based) whose layers glow, unshaded, while the field runs.</summary>
    [DataField]
    public int GlowSlot = 1;

    /// <summary>Time between the field's steps.</summary>
    [DataField]
    public TimeSpan Interval = TimeSpan.FromSeconds(1);

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer))]
    public TimeSpan NextUpdate;

    /// <summary>Joules of incoming heat the field can still hold off before its next step.</summary>
    [ViewVariables]
    public float Budget;
}

/// <summary>On a body while a cooling field runs around it.</summary>
[RegisterComponent]
public sealed partial class WGMoyoCoolingFieldWearerComponent : Component
{
    /// <summary>The emitter whose field this is.</summary>
    [ViewVariables]
    public EntityUid Field;
}
