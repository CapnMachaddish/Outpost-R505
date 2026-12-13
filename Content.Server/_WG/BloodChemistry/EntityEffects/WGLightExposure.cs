using Content.Server._Starlight.Shadekin;
using Content.Shared.EntityEffects;
using JetBrains.Annotations;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.BloodChemistry.EntityEffects;

/// <summary>
/// Passes while the target's point-light exposure, on the shadekin scale, is at least <see cref="Min"/> and below
/// <see cref="Max"/>. Below 0.8 is the shadekin's Dark band; 5 and up is light that annoys one. Open daylight counts
/// as bright light whatever the point lights say.
/// </summary>
[UsedImplicitly]
public sealed partial class WGLightExposure : EntityEffectCondition
{
    [DataField]
    public float Min;

    [DataField]
    public float Max = float.PositiveInfinity;

    public override bool Condition(EntityEffectBaseArgs args)
    {
        // Daylight lights the whole map and is no point light: under an open daytime sky it is bright and never dark.
        if (args.EntityManager.System<WGBloodChemistrySystem>().Daylit(args.TargetEntity))
            return float.IsPositiveInfinity(Max);

        var exposure = args.EntityManager.System<ShadekinSystem>().GetLightExposure(args.TargetEntity);
        return exposure >= Min && exposure < Max;
    }

    public override string GuidebookExplanation(IPrototypeManager prototype)
    {
        return Loc.GetString("wg-blood-meal-condition-light", ("bright", float.IsPositiveInfinity(Max)));
    }
}
