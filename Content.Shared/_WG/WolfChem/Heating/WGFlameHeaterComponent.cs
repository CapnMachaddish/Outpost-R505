using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.WolfChem.Heating;

/// <summary>A welder or lighter that warms an open chemical container it is used on while lit.</summary>
[RegisterComponent]
public sealed partial class WGFlameHeaterComponent : Component
{
    /// <summary>Kelvin each use adds to the container's contents.</summary>
    [DataField]
    public float Heat = 10f;

    /// <summary>How long each use takes.</summary>
    [DataField]
    public TimeSpan Delay = TimeSpan.FromSeconds(2);
}

[Serializable, NetSerializable]
public sealed partial class WGFlameHeatDoAfterEvent : SimpleDoAfterEvent;
