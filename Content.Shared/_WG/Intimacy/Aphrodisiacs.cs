using Content.Shared._WG.CCVar;
using Content.Shared._WG.WolfChem.Narcotics;
using Robust.Shared.Prototypes;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.Reaction;
using Content.Shared.EntityEffects;
using Robust.Shared.Configuration;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Intimacy;

/// <summary>Drug families. Both can act at once.</summary>
[Flags, Serializable, NetSerializable]
public enum Aphrodisiac : byte
{
    None = 0,
    Roseglow = 1,
    Sunbright = 2,
}

/// <summary>Current strength of each drug for the affected player, or -1. A line goes to their private chat.</summary>
[Serializable, NetSerializable]
public sealed class AphrodisiacView(int roseTier, int sunTier, string? line = null) : EntityEventArgs
{
    public static readonly ProtoId<WGDrugProfilePrototype> Profile = "WGPrivateDose";
    public readonly int RoseTier = roseTier;
    public readonly int SunTier = sunTier;
    public readonly string? Line = line;

    /// <summary>Arousal per pulse.</summary>
    public static int Gain(int tier) => 4 + 2 * tier;

    /// <summary>Additional sensitivity in percent.</summary>
    public static int Bonus(int tier) => 50 + 25 * tier;
}

/// <summary>Raised on a body for each metabolism tick, with everything in the same solution.</summary>
[ByRefEvent]
public readonly record struct WGAphrodisiacMetabolizedEvent(Solution Blood);

/// <summary>Reports the dose in the blood. The server decides whether it does anything.</summary>
public sealed partial class WGAphrodisiacDose : EntityEffect
{
    protected override string? ReagentEffectGuidebookText(IPrototypeManager prototype, IEntitySystemManager entSys) => null;

    public override void Effect(EntityEffectBaseArgs args)
    {
        if (args is not EntityEffectReagentArgs { Source: { } blood })
            return;

        var ev = new WGAphrodisiacMetabolizedEvent(blood);
        args.EntityManager.EventBus.RaiseLocalEvent(args.TargetEntity, ref ev);
    }
}

/// <summary>Keep disabled recipes from consuming ingredients, including in predicted mixes.</summary>
public sealed partial class AphrodisiacMixingSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<SolutionComponent, ReactionAttemptEvent>(OnMix);
    }

    private void OnMix(Entity<SolutionComponent> ent, ref ReactionAttemptEvent args)
    {
        if (args.Reaction.ID is "WGRoseglow" or "WGSunbright" or "WGRoseglowExtract" or "WGSunbrightExtract"
            && !WolfgateCVars.AllowsAphrodisiacs(_cfg))
            args.Cancelled = true;
    }
}
