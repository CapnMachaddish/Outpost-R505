namespace Content.Server._WG.Bonfires;

/// <summary>Something that burns on a bonfire for a time of its own, whatever it is made of.</summary>
[RegisterComponent]
public sealed partial class WGBonfireKindlingComponent : Component
{
    [DataField(required: true)]
    public float Seconds;
}
