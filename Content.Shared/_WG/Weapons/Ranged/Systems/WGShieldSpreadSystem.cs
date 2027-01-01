using Content.Shared._WG.Augments;
using Content.Shared._WG.Weapons.Ranged.Components;
using Content.Shared._WG.Weapons.Ranged.Events;
using Content.Shared.Blocking.Components;
using Content.Shared.Examine;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Item.ItemToggle;
using Content.Shared.Weapons.Ranged.Events;

namespace Content.Shared._WG.Weapons.Ranged.Systems;

/// <summary>Widens the fire of guns with <see cref="WGShieldSpreadComponent"/> while their holder has a shield up.</summary>
public sealed partial class WGShieldSpreadSystem : EntitySystem
{
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private ItemToggleSystem _toggle = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGShieldSpreadComponent, GunGetAmmoSpreadEvent>(OnPellets);
        SubscribeLocalEvent<WGShieldSpreadComponent, WGGetAimSpreadEvent>(OnAim);
        SubscribeLocalEvent<WGShieldSpreadComponent, ExaminedEvent>(OnExamined);
    }

    /// <summary>
    /// Whether a body holds a shield that is switched on, or has a hand shield projector raised: the same shields that
    /// refuse a gun without <c>CanShootWithShield</c>.
    /// </summary>
    public bool HasShieldUp(EntityUid body)
    {
        if (TryComp(body, out WGHandShieldUserComponent? user)
            && TryComp(user.Part, out WGHandShieldComponent? projector)
            && !projector.Collapsed)
            return true;

        foreach (var held in _hands.EnumerateHeld(body))
        {
            if (HasComp<BlockingComponent>(held) && _toggle.IsActivated(held))
                return true;
        }

        return false;
    }

    private void OnPellets(Entity<WGShieldSpreadComponent> ent, ref GunGetAmmoSpreadEvent args)
    {
        if (HasShieldUp(Transform(ent).ParentUid))
            args.Spread *= ent.Comp.Multiplier;
    }

    private void OnAim(Entity<WGShieldSpreadComponent> ent, ref WGGetAimSpreadEvent args)
    {
        if (HasShieldUp(Transform(ent).ParentUid))
            args.Spread = new Angle(args.Spread.Theta * ent.Comp.Multiplier + ent.Comp.AddedAim.Theta);
    }

    private void OnExamined(Entity<WGShieldSpreadComponent> ent, ref ExaminedEvent args)
    {
        args.PushMarkup(Loc.GetString("wg-gun-shield-spread-examine", ("percentage", Math.Round((ent.Comp.Multiplier - 1f) * 100))));
    }
}
