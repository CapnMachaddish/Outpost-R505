using Robust.Shared.Prototypes;

namespace Content.Shared._WG.BodyRig;

/// <summary>What the parts of a custom body cost beyond a human's, against <see cref="BodyRigCVars.Budget"/>.</summary>
[Prototype("wgBodyRigCost")]
public sealed partial class BodyRigCostPrototype : IPrototype
{
    /// <summary>The one that is used.</summary>
    public const string Used = "WGBodyRigCost";

    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>For each part that holds items beyond two.</summary>
    [DataField]
    public int ExtraHolder;

    /// <summary>For each part that carries the body beyond two.</summary>
    [DataField]
    public int ExtraMover;

    /// <summary>What each one fewer than two that holds items gives back.</summary>
    [DataField]
    public int MissingHolder;

    /// <summary>What each one fewer than two that carries the body gives back.</summary>
    [DataField]
    public int MissingMover;

    /// <summary>For a 64x64 canvas.</summary>
    [DataField]
    public int LargeCanvas;

    public static BodyRigCosts Read(IPrototypeManager prototypes)
    {
        return prototypes.TryIndex<BodyRigCostPrototype>(Used, out var costs)
            ? new BodyRigCosts(costs.ExtraHolder, costs.ExtraMover, costs.MissingHolder, costs.MissingMover, costs.LargeCanvas)
            : default;
    }
}

/// <summary>The prices of a <see cref="BodyRigCostPrototype"/>.</summary>
public readonly record struct BodyRigCosts(int ExtraHolder, int ExtraMover, int MissingHolder, int MissingMover, int LargeCanvas);
