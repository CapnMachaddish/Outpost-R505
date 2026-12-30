using System.Linq;
using Content.Server._WG.Wolfmed.Life;
using Content.Server._WG.Wolfmed.Medical;
using Content.Shared._Mono.Traits.Physical;
using Content.Shared._WG.Wolfmed.Compat;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.FixedPoint;
using Content.Shared.Mobs.Systems;
using Content.Shared.Nutrition.Components;
using Content.Shared.Nutrition.EntitySystems;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.Moyo;

/// <summary>
/// The membrane knits itself. Once a second a live Moyo that is not bleeding heals a little Brute and Burn, spread
/// over the damage of each group it has, and closes the wounds behind it, for water. The wounds outlast the damage,
/// so it goes on closing them once the damage is gone. Nothing knits while the body
/// bleeds or once it is Parched, and deep-blue never comes back this way: the Bloodloss of a deep-blue gap stays
/// until a pack or the body's own making fills it. Less than the Platelet Factories trait, which a Moyo cannot take
/// on top: the editor refuses it to the species, and the body sheds it.
/// </summary>
public sealed partial class WGMoyoRegenerationSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private ThirstSystem _thirst = default!;
    [Dependency] private WolfmedDamageableSystem _damageable = default!;
    [Dependency] private WolfmedLifeSystem _life = default!;
    [Dependency] private WolfmedReagentWoundMendSystem _mend = default!;

    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(1);

    private TimeSpan _next;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<PlateletFactoriesComponent, ComponentStartup>(OnPlateletsStartup);
    }

    /// <summary>The trait would stack a second regeneration on a Moyo's own; a profile that slipped past the editor loses it here.</summary>
    private void OnPlateletsStartup(Entity<PlateletFactoriesComponent> ent, ref ComponentStartup args)
    {
        if (HasComp<WGMoyoRegenerationComponent>(ent))
            RemCompDeferred<PlateletFactoriesComponent>(ent);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_timing.CurTime < _next)
            return;

        _next = _timing.CurTime + Interval;
        var seconds = (float) Interval.TotalSeconds;

        var query = EntityQueryEnumerator<WGMoyoRegenerationComponent, DamageableComponent>();
        while (query.MoveNext(out var uid, out var regeneration, out var damage))
        {
            if (!_mobState.IsDead(uid))
                Heal((uid, regeneration), damage, seconds);
        }
    }

    /// <summary>
    /// Puts this many seconds of knitting into the body, if it is not bleeding and has the water. There is no check
    /// for damage: the mend takes damage off faster than it closes wounds, so a body at zero damage can still have
    /// wounds to close, as under the Platelet Factories.
    /// </summary>
    public void Heal(Entity<WGMoyoRegenerationComponent> ent, DamageableComponent damage, float seconds)
    {
        ent.Comp.Spent = 0f;
        if (_life.GetBleedRate(ent) > 0f ||
            !TryComp(ent, out ThirstComponent? thirst) ||
            thirst.CurrentThirst <= thirst.ThirstThresholds[ThirstThreshold.Parched])
            return;

        var before = damage.TotalDamage;
        var types = new List<string>();
        var healed = FixedPoint2.Zero;
        foreach (var (group, perSecond) in ent.Comp.Groups)
        {
            if (!_prototypes.TryIndex(group, out var prototype))
                continue;

            var amount = FixedPoint2.New(perSecond * seconds);
            if (before > FixedPoint2.Zero)
                _damageable.HealEvenly((ent.Owner, damage), -amount, group);
            types.AddRange(prototype.DamageTypes);
            healed += amount;
        }

        // The wounds behind the damage close with it, as they do under a healing chemical, and after it.
        var closed = _mend.Mend(ent, types, healed, ent.Comp.MendCapabilities);

        // Paid for in water: by the damage that came off, or once none does, by the wound that closed.
        var points = (before - damage.TotalDamage).Float();
        if (points <= 0f)
            points = closed.Float();
        if (points <= 0f)
            return;

        ent.Comp.Spent = points * ent.Comp.ThirstPerPoint;
        _thirst.ModifyThirst(ent, thirst, -ent.Comp.Spent);
    }
}
