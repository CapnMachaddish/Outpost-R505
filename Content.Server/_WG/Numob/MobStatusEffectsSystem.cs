using Content.Shared.StatusEffect;

namespace Content.Server._WG.Numob;

/// <summary>Adds the effects of <see cref="MobStatusEffectsComponent"/> to the ones a mob allows.</summary>
public sealed partial class MobStatusEffectsSystem : EntitySystem
{
    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<MobStatusEffectsComponent, ComponentStartup>(OnStartup);
    }

    private void OnStartup(Entity<MobStatusEffectsComponent> ent, ref ComponentStartup args)
    {
        var effects = EnsureComp<StatusEffectsComponent>(ent);
        // A mob with no list of its own takes no effects at all, and the list is not this system's to make.
        if (effects.AllowedEffects == null)
            return;

        var changed = false;
        foreach (var effect in ent.Comp.Allow)
        {
            if (effects.AllowedEffects.Contains(effect))
                continue;

            effects.AllowedEffects.Add(effect);
            changed = true;
        }

        if (changed)
            Dirty(ent.Owner, effects);
    }
}
