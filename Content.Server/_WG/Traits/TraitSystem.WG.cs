using Content.Server._WG.Augments;
using Content.Shared._WG.Genitals.Systems;
using Content.Shared._WG.Traits;
using Content.Shared._WG.Traits.Conditions;
using Content.Shared._WG.Traits.Effects;
using Content.Shared.GameTicking;
using Content.Shared.Humanoid;
using Content.Shared.Preferences;
using Content.Shared.Traits;
using Robust.Shared.Player;

namespace Content.Server.Traits;

public sealed partial class TraitSystem
{
    [Dependency] private WGAugmentSystem _wgAugments = default!;
    [Dependency] private WGDamageBuffSystem _wgDamageBuffs = default!;
    [Dependency] private GenitalConsentSystem _wgConsent = default!;

    /// <summary>
    /// Checks the trait's conditions against the job and body it is about to be applied to.
    /// </summary>
    internal bool WgTraitConditionsMet(EntityUid mob, string? jobId, TraitPrototype trait)
    {
        if (trait.WgAdult && !_wgConsent.CanAffect(mob))
            return false;

        if (trait.Conditions.Count == 0)
            return true;

        var speciesId = TryComp<HumanoidAppearanceComponent>(mob, out var humanoid)
            ? humanoid.Species.Id
            : null;

        var ctx = new TraitConditionContext
        {
            Player = mob,
            JobId = jobId,
            SpeciesId = speciesId,
            EntMan = EntityManager,
            Proto = _prototypeManager,
            CompFactory = EntityManager.ComponentFactory,
        };

        if (TraitConditionEvaluator.AllMet(trait.Conditions, ctx))
            return true;

        Log.Debug($"Trait {trait.ID} skipped for {ToPrettyString(mob)}: conditions not met.");
        return false;
    }

    /// <summary>
    /// Applies a character's traits to a body spawned from it without a job, as an admin's spawn verbs do, and puts back
    /// the augments they replaced. A job spawn puts them back itself, after its <see cref="PlayerSpawnCompleteEvent"/>.
    /// </summary>
    public void WgApplyProfileTraits(EntityUid mob, ICommonSession player, HumanoidCharacterProfile profile)
    {
        WgApplyProfileTraits(new PlayerSpawnCompleteEvent(mob, player, null, false, true, 0, EntityUid.Invalid, profile));
        _wgAugments.ReapplyOverTraits(mob, profile);
    }

    /// <summary>
    /// Applies the trait's data-driven effects in order.
    /// </summary>
    internal void WgApplyTraitEffects(EntityUid mob, TraitPrototype trait)
    {
        if (trait.Effects.Count == 0)
            return;

        var ctx = new TraitEffectContext
        {
            Player = mob,
            EntMan = EntityManager,
            CompFactory = EntityManager.ComponentFactory,
            Transform = Transform(mob),
        };

        foreach (var effect in trait.Effects)
        {
            try
            {
                effect.Apply(ctx);
            }
            catch (Exception e)
            {
                Log.Error($"Error applying {effect.GetType().Name} for trait {trait.ID}: {e}");
            }
        }
    }
}
