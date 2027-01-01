using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.Electrocution;
using Content.Shared.Projectiles;
using Content.Shared.Stunnable;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Moyo;

/// <summary>Raised on the target of a stun-on-contact hit (a taser bolt) so it can scale the stun it takes.</summary>
[ByRefEvent]
public record struct WGContactStunModifyEvent()
{
    /// <summary>Multiplier on the stun and knockdown time.</summary>
    public float Multiplier = 1f;
}

/// <summary>
/// Electric stuns on a conductive body: more stamina damage from batons and energy stun bolts, a longer taser stun,
/// and an electrocution that drains stamina as well.
/// </summary>
public sealed partial class WGMoyoConductiveSystem : EntitySystem
{
    [Dependency] private StaminaSystem _stamina = default!;

    private static readonly ProtoId<DamageTypePrototype>[] Ballistic = { "Blunt", "Slash", "Piercing" };

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGMoyoConductiveComponent, BeforeStaminaDamageEvent>(OnBeforeStamina);
        SubscribeLocalEvent<WGMoyoConductiveComponent, WGContactStunModifyEvent>(OnContactStun);
        SubscribeLocalEvent<WGMoyoConductiveComponent, ElectrocutedEvent>(OnElectrocuted);
    }

    private void OnBeforeStamina(Entity<WGMoyoConductiveComponent> ent, ref BeforeStaminaDamageEvent args)
    {
        if (args.Cancelled || args.Value <= 0f || !IsElectric(args.Source, args.With))
            return;

        args.Value *= ent.Comp.StaminaMultiplier;
    }

    private void OnContactStun(Entity<WGMoyoConductiveComponent> ent, ref WGContactStunModifyEvent args)
    {
        args.Multiplier *= ent.Comp.StunMultiplier;
    }

    private void OnElectrocuted(Entity<WGMoyoConductiveComponent> ent, ref ElectrocutedEvent args)
    {
        var amount = ent.Comp.ElectrocutionStamina * MathF.Min(args.SiemensCoefficient, 1f);
        if (amount > 0f)
            _stamina.TakeStaminaDamage(ent, amount, visual: false);
    }

    /// <summary>A stun baton, or a stun bolt that carries no bullet: rubber rounds and thrown weapons are not current.</summary>
    private bool IsElectric(EntityUid? source, EntityUid? with)
    {
        if (with is { } weapon && HasComp<StunbatonComponent>(weapon))
            return true;

        if (source is not { } origin)
            return false;

        if (HasComp<StunbatonComponent>(origin))
            return true;

        if (!TryComp(origin, out ProjectileComponent? projectile))
            return false;

        foreach (var type in Ballistic)
        {
            if (projectile.Damage.DamageDict.TryGetValue(type, out var amount) && amount > 0)
                return false;
        }

        return true;
    }
}
