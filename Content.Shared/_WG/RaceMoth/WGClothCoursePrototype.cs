using Robust.Shared.Prototypes;

namespace Content.Shared._WG.RaceMoth;

/// <summary>
/// A dish a hearth makes of a plain garment, by what the garment was for. The first that fits is cooked, highest
/// <see cref="Order"/> first. One with no <see cref="Garments"/> and no <see cref="Insulation"/> fits any garment.
/// </summary>
[Prototype("wgClothCourse")]
public sealed partial class WGClothCoursePrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public EntProtoId Dish;

    /// <summary>Seconds of heat it takes.</summary>
    [DataField]
    public float Seconds = 40f;

    [DataField]
    public int Order;

    /// <summary>Garments that make this dish, by prototype.</summary>
    [DataField]
    public List<EntProtoId> Garments = new();

    /// <summary>Also any garment that keeps the cold out this well: its cooling coefficient is this or lower.</summary>
    [DataField]
    public float? Insulation;
}
