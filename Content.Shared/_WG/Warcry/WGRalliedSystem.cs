using Content.Shared.Damage.Systems;
using Robust.Shared.Timing;

namespace Content.Shared._WG.Warcry;

/// <summary>Takes the edge off stamina damage while a body endures after answering a warcry.</summary>
public sealed partial class WGRalliedSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGRalliedComponent, BeforeStaminaDamageEvent>(OnStaminaDamage);
    }

    /// <summary>Whether the body is enduring now, not merely resting after it.</summary>
    public bool Enduring(Entity<WGRalliedComponent?> ent)
    {
        return Resolve(ent, ref ent.Comp, false) && _timing.CurTime < ent.Comp.Until;
    }

    private void OnStaminaDamage(Entity<WGRalliedComponent> ent, ref BeforeStaminaDamageEvent args)
    {
        if (args.Value > 0f && _timing.CurTime < ent.Comp.Until)
            args.Value *= ent.Comp.StaminaCoefficient;
    }
}
