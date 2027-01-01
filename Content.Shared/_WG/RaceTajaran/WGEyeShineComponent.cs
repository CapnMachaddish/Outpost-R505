using Robust.Shared.GameStates;

namespace Content.Shared._WG.RaceTajaran;

/// <summary>
/// Eyes with a mirror behind them. While the body's own night vision is on they shine in someone else's light, and a
/// flash blinds them for longer. The picture itself is the NightVision component on the same body.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
[Access(typeof(SharedWGEyeShineSystem))]
public sealed partial class WGEyeShineComponent : Component
{
    [DataField, AutoNetworkedField]
    public Color Color = Color.FromHex("#E6EEF7");

    /// <summary>How far away the shine can be seen, in tiles.</summary>
    [DataField]
    public float Range = 8f;

    /// <summary>Multiplier on how long a flash blinds the eyes while night vision is on.</summary>
    [DataField]
    public float FlashMultiplier = 1.5f;
}

/// <summary>Recolors the night vision and the shine of a body with <see cref="WGEyeShineComponent"/>, as a trait does.</summary>
[RegisterComponent]
public sealed partial class WGEyeShineTintComponent : Component
{
    /// <summary>The color of the night vision picture.</summary>
    [DataField(required: true)]
    public Color Picture;

    /// <summary>The color of the eyes when they shine.</summary>
    [DataField(required: true)]
    public Color Shine;
}