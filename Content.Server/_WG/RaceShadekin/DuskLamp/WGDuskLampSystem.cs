using Content.Server.Body.Components;
using Content.Server.Body.Systems;
using Content.Server.Light.EntitySystems;
using Content.Shared._WG.RaceShadekin.DuskLamp;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.DoAfter;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction.Events;
using Content.Shared.Light.Components;
using Content.Shared.Popups;

namespace Content.Server._WG.RaceShadekin.DuskLamp;

/// <summary>Fills empty dusk bulbs with a Shadekin's blood, and tells which lamps burn one.</summary>
public sealed partial class WGDuskLampSystem : EntitySystem
{
    [Dependency] private BloodstreamSystem _bloodstream = default!;
    [Dependency] private PoweredLightSystem _lamps = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGDuskBlankComponent, UseInHandEvent>(OnUse);
        SubscribeLocalEvent<WGDuskBlankComponent, WGDuskBlankDoAfterEvent>(OnFilled);
    }

    /// <summary>The light exposure a lamp with a dusk bulb counts as, or null for any other light.</summary>
    public float? Exposure(EntityUid lamp)
    {
        return TryComp<PoweredLightComponent>(lamp, out var fixture) && TryComp<WGDuskBulbComponent>(_lamps.GetBulb(lamp, fixture), out var dusk)
            ? dusk.Exposure
            : null;
    }

    private void OnUse(Entity<WGDuskBlankComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        TryFill(ent, args.User);
    }

    /// <summary>Starts to let blood into the glass.</summary>
    public bool TryFill(Entity<WGDuskBlankComponent> ent, EntityUid user)
    {
        if (Refusal(ent, user) is { } reason)
        {
            _popup.PopupEntity(Loc.GetString(reason), user, user);
            return false;
        }

        return _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, user, ent.Comp.Time, new WGDuskBlankDoAfterEvent(), ent, used: ent)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = true,
        });
    }

    private void OnFilled(Entity<WGDuskBlankComponent> ent, ref WGDuskBlankDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled)
            return;

        args.Handled = true;
        var user = args.User;
        if (Refusal(ent, user) is { } reason)
        {
            _popup.PopupEntity(Loc.GetString(reason), user, user);
            return;
        }

        if (!TryComp<BloodstreamComponent>(user, out var bloodstream)
            || !_solutions.TryGetSolution(user, bloodstream.BloodSolutionName, out var blood, out _))
            return;

        // Straight from the vein into the glass: the usual way to lose blood would leave it on the floor.
        _solutions.SplitSolution(blood.Value, ent.Comp.Amount);
        var bulb = SpawnNextToOrDrop(ent.Comp.Result, user);
        Del(ent);
        _hands.PickupOrDrop(user, bulb);
        _popup.PopupEntity(Loc.GetString("wg-dusk-lamp-filled"), user, user);
    }

    /// <summary>Why this body can't fill it now, as a text ID, or null if it can.</summary>
    private string? Refusal(Entity<WGDuskBlankComponent> ent, EntityUid user)
    {
        if (!TryComp<BloodstreamComponent>(user, out var bloodstream) || bloodstream.BloodReagent != ent.Comp.Blood)
            return "wg-dusk-lamp-wrong-blood";

        if (_bloodstream.GetBloodLevelPercentage(user, bloodstream) < ent.Comp.MinBlood)
            return "wg-dusk-lamp-low-blood";

        return _hands.IsHolding(user, ent.Owner, out _) ? null : "wg-dusk-lamp-not-held";
    }
}
