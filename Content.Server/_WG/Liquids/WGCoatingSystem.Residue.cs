using Content.Server.Atmos.EntitySystems;
using Content.Server._WG.BloodTrail;
using Content.Shared.Atmos.Components;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.Reaction;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Chemistry;
using Content.Shared.Damage;
using Content.Shared.Eye.Blinding.Components;
using Content.Shared.Eye.Blinding.Systems;
using Content.Shared.FixedPoint;
using Content.Shared.Examine;
using Content.Shared.Hands;
using Content.Shared.Inventory;
using Content.Shared.Mobs.Components;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Content.Shared.Slippery;
using Content.Shared._WG.Liquids;

namespace Content.Server._WG.Liquids;

/// <summary>Short-lived irritant blur, independent of permanent eye damage.</summary>
[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class WGStingingEyesComponent : Component
{
    [AutoPausedField] public TimeSpan Until;
}

/// <summary>Absorption stays with the shoes or bare feet. Check drying only on the next contact.</summary>
[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class WGSoleWetnessComponent : Component
{
    public WGTracks Stored;
    public FixedPoint2 Absorbed;
    [AutoPausedField] public TimeSpan DryAt;
}

public sealed partial class WGCoatingSystem
{
    [Dependency] private FootPrintsSystem _prints = default!;
    [Dependency] private MovementSpeedModifierSystem _movement = default!;
    [Dependency] private FlammableSystem _fire = default!;
    [Dependency] private BlurryVisionSystem _vision = default!;

    private void InitializeResidue()
    {
        SubscribeLocalEvent<WGSoleWetnessComponent, ExaminedEvent>(OnExamineSoles);
        SubscribeLocalEvent<WGCoatingComponent, GotEquippedHandEvent>(OnPickup);
        SubscribeLocalEvent<WGCoatingComponent, BeforeDamageChangedEvent>(OnHeated);
        SubscribeLocalEvent<WGStingingEyesComponent, GetBlurEvent>((uid, comp, args) => args.Blur += 3f);
    }

    private void ApplyResidue(EntityUid uid, Solution mix, string id, float dose, WGSurfaceProfile? profile)
    {
        if (profile == null || _specializations.BlocksTouch(uid, _proto.Index<ReagentPrototype>(id)))
            return;

        if (profile.Incendiary > 0 && Susceptible(uid, out _) && !HasComp<FlammableComponent>(uid) &&
            TryComp<WGCoatingComponent>(uid, out var coat))
            coat.IgnitionHeat = Math.Min(40f, coat.IgnitionHeat + profile.Incendiary * dose);

        if (profile.Fuel > 0 && TryComp<FlammableComponent>(uid, out var fire))
        {
            // The normal touch reaction runs after this event. Never add its fuel twice.
            var native = TryComp<ReactiveComponent>(uid, out var reactive) &&
                reactive.ReactiveGroups?.GetValueOrDefault("Flammable")?.Contains(ReactionMethod.Touch) == true &&
                _proto.Index<ReagentPrototype>(id).ReactiveEffects?
                    .GetValueOrDefault("Flammable")?.Methods.Contains(ReactionMethod.Touch) == true;
            if (!native)
                _fire.AdjustFireStacks(uid, dose * profile.Fuel, fire, id == "ChlorineTrifluoride");
        }

        if (id == "CapsaicinOil" && dose >= 1 && HasComp<BlindableComponent>(uid))
        {
            var protection = new GetEyeProtectionEvent();
            RaiseLocalEvent(uid, protection);
            var duration = TimeSpan.FromSeconds(Math.Min(8, dose * 1.5f)) - protection.Protection;
            if (duration > TimeSpan.Zero)
            {
                EnsureComp<WGStingingEyesComponent>(uid).Until = _time.CurTime + duration;
                _vision.UpdateBlurMagnitude(uid);
            }
        }

        if (dose < 1 || !HasComp<MobStateComponent>(uid) ||
            profile.Finish != WGFinish.Blood && profile.Friction == 1 && profile.Speed == 1)
            return;

        TrackSoles(uid, mix, id, dose, dose);
        _prints.Stain(uid, mix.GetColor(_proto).WithAlpha(Math.Min(1f, dose / 8f)), profile.Finish == WGFinish.Blood);
    }

    /// <summary>Only blood contacts leave aging blood prints.</summary>
    public bool IsBlood(Solution mix) => mix.GetPrimaryReagentId() is { } main &&
        Chemistry.Reagents.GetValueOrDefault(main.Prototype)?.Finish == WGFinish.Blood;

    private void OnExamineSoles(Entity<WGSoleWetnessComponent> ent, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange || HasComp<MobStateComponent>(ent))
            return;
        var id = _time.CurTime >= ent.Comp.DryAt ? "wg-soles-dry" :
            ent.Comp.Absorbed >= PuddleFootPrintsSystem.StainDrain ? "wg-soles-full" : "wg-soles-damp";
        args.PushMarkup(Loc.GetString(id));
    }

    /// <summary>Keep the movement subscription on the wearer and park unused tracks on the previous soles.</summary>
    private void SwapTracks(EntityUid mob, EntityUid old, EntityUid next)
    {
        var prints = CompOrNull<FootPrintsComponent>(mob);
        if (prints != null && prints.PrintsColor.A > 0 && prints.Tracks.DryAt > _time.CurTime && !TerminatingOrDeleted(old))
        {
            var stored = EnsureComp<WGSoleWetnessComponent>(old);
            stored.Stored = prints.Tracks;
            stored.DryAt = prints.Tracks.DryAt;
        }

        if (prints != null)
            prints.Tracks = default;
        if (!TryComp<WGSoleWetnessComponent>(next, out var wet) || wet.Stored.Tint.A <= 0)
            return;

        if (wet.Stored.DryAt > _time.CurTime)
        {
            prints ??= EnsureComp<FootPrintsComponent>(mob);
            prints.Tracks = wet.Stored;
            prints.StepPos = Transform(mob).LocalPosition;
        }
        wet.Stored = default;
    }

    /// <summary>Return only the volume the soles can still take from a puddle.</summary>
    public FixedPoint2 WetSoles(EntityUid mob, Solution mix, FixedPoint2 contact)
    {
        if (contact <= 0 || mix.Volume <= 0 || mix.GetPrimaryReagentId() is not { } main)
            return FixedPoint2.Zero;

        var sole = Sole(mob);
        var wet = EnsureComp<WGSoleWetnessComponent>(sole);
        if (_time.CurTime >= wet.DryAt)
            wet.Absorbed = FixedPoint2.Zero;
        var taken = FixedPoint2.Min(contact, PuddleFootPrintsSystem.StainDrain - wet.Absorbed);
        wet.Absorbed += taken;
        wet.DryAt = _time.CurTime + FootPrintsSystem.WGStainLifetime;

        // Saturated soles can still slip on oil or stick to glue.
        var fraction = mix.GetReagentQuantity(main).Float() / mix.Volume.Float();
        if (main.Prototype == "SpaceCleaner")
            WashResidue(mob, contact.Float() * fraction, fromPuddle: true);
        else
            TrackSoles(mob, mix, main.Prototype, contact.Float() * fraction, taken.Float() * fraction);
        return taken;
    }

    private void TrackSoles(EntityUid mob, Solution dose, string id, float amount, float absorbed)
    {
        var profile = Chemistry.Reagents.GetValueOrDefault(id);
        if (profile == null || amount < 0.5f ||
            profile.Finish != WGFinish.Blood && profile.Friction == 1 && profile.Speed == 1)
            return;

        var sole = Sole(mob);
        if (sole != mob && profile.Finish == WGFinish.Blood)
        {
            // A full sole still picks up a surface smear, without draining the puddle again.
            var old = CompOrNull<WGCoatingComponent>(sole)?.Own ?? default;
            var coverage = Math.Min(0.8f, amount * 0.16f);
            if (old.Finish != WGFinish.Blood || old.Coverage < coverage || old.WetUntil <= _time.CurTime)
            {
                var coat = EnsureComp<WGCoatingComponent>(sole);
                coat.Reagent = id;
                coat.IgnitionHeat = 0;
                coat.Own = new WGStain(dose.GetColor(_proto).WithAlpha(1f), WGFinish.Blood,
                    old.Finish == WGFinish.Blood ? Math.Max(coverage, old.Coverage) : coverage,
                    old.Coverage > 0 ? old.Seed : _random.NextFloat(1, 100), _time.CurTime + FootPrintsSystem.WGStainLifetime);
                Refresh(sole);
            }
        }
        else if (sole != mob && absorbed > 0)
            Stain(sole, dose.GetColor(_proto), profile.Finish, Math.Min(0.6f, absorbed / 12f), id);
        if (profile.Friction == 1 && profile.Speed == 1 || HasComp<NoSlipComponent>(sole) && profile.Friction < 1)
            return;

        var grip = EnsureComp<WGFootingComponent>(sole);
        grip.Friction = profile.Friction;
        grip.Speed = profile.Speed;
        grip.Until = _time.CurTime + TimeSpan.FromSeconds(Math.Min(16, 3 * amount));
        Dirty(sole, grip);
        RefreshGrip(mob);
    }

    private EntityUid Sole(EntityUid uid) => HasComp<InventoryComponent>(uid) &&
        _inventory.TryGetSlotEntity(uid, "shoes", out var shoes) ? shoes.Value : uid;

    private void RefreshGrip(EntityUid uid)
    {
        if (!TryComp<MovementSpeedModifierComponent>(uid, out var move))
            return;
        _movement.RefreshMovementSpeedModifiers(uid, move, alsoFriction: true);
    }

    /// <summary>Transfer a finite fraction of a wet smear to gloves or exposed clothing.</summary>
    private void OnPickup(EntityUid uid, WGCoatingComponent coat, GotEquippedHandEvent args)
    {
        var mark = coat.Own;
        if (mark.WetUntil <= _time.CurTime || mark.Coverage < 0.1f ||
            mark.Finish is not (WGFinish.Blood or WGFinish.Oil) || !HasComp<MobStateComponent>(args.User))
            return;

        TransferMark(uid, uid, Hands(args.User), coat, 0.25f);
    }

    /// <summary>Heat ignites a wet incendiary smear once. Never arm walls with a general Flammable component.</summary>
    private void OnHeated(EntityUid uid, WGCoatingComponent coat, ref BeforeDamageChangedEvent args)
    {
        if (args.Cancelled || args.Damage.DamageDict.GetValueOrDefault("Heat") <= 0 ||
            coat.IgnitionHeat <= 0 || coat.Own.WetUntil <= _time.CurTime || !Susceptible(uid, out var scale))
            return;
        var heat = coat.IgnitionHeat;
        coat.IgnitionHeat = 0;
        WashStain(uid, uid, 1f);
        _damage.TryChangeDamage(uid, new DamageSpecifier { DamageDict = { ["Heat"] = heat } },
            ignoreResistances: scale > 0f);
    }

    private void WashResidue(EntityUid uid, float strength, Immersion water = default, bool fromPuddle = false)
    {
        if (strength <= 0)
            return;

        WashSoles(uid, strength, water, fromPuddle);
        if (RemComp<WGStingingEyesComponent>(uid))
            _vision.UpdateBlurMagnitude(uid);
    }

    /// <summary>Rinse the current soles and their prints without washing the rest of the wearer.</summary>
    public void WashSoles(EntityUid uid, float strength, bool fromPuddle = false)
        => WashSoles(uid, strength, default, fromPuddle);

    private void WashSoles(EntityUid uid, float strength, Immersion water, bool fromPuddle = false)
    {
        var sole = Sole(uid);
        if (!fromPuddle && TryComp<WGSoleWetnessComponent>(sole, out var wet))
        {
            var rinsed = FixedPoint2.Min(wet.Absorbed, PuddleFootPrintsSystem.StainDrain * strength);
            // Bare feet and some reagents only leave tracks. Never count the same boot stain twice.
            if (water.Depth > 0f && wet.DryAt > _time.CurTime &&
                (sole == uid || !HasComp<WGCoatingComponent>(sole)) &&
                TryComp<FootPrintsComponent>(uid, out var prints) && prints.PrintsColor.A > 0f &&
                prints.Tracks.DryAt > _time.CurTime)
                _sea.Disperse(water.Grid, water.Origin, water.OpenSea ? water.Depth : 0f,
                    prints.PrintsColor, rinsed.Float() / 18f);
            wet.Absorbed -= rinsed;
            if (wet.Absorbed <= 0)
                RemComp<WGSoleWetnessComponent>(sole);
        }
        RemoveGrip(sole);
        if (sole != uid)
        {
            WashAcid(sole, strength, water);
            WashStain(sole, sole, strength, water);
        }
        WashTracks(sole, strength);
    }

    private void WashTracks(EntityUid sole, float strength)
    {
        if (TryComp<WGSoleWetnessComponent>(sole, out var wet))
            wet.Stored = wet.Stored with { Tint = wet.Stored.Tint.WithAlpha(Math.Max(0, wet.Stored.Tint.A - strength)) };

        var wearer = HasComp<MobStateComponent>(sole) ? sole : Transform(sole).ParentUid;
        if (TryComp<FootPrintsComponent>(wearer, out var prints) && Sole(wearer) == sole)
            prints.PrintsColor = prints.PrintsColor.WithAlpha(Math.Max(0, prints.PrintsColor.A - strength));
    }

    private void RemoveGrip(EntityUid uid)
    {
        if (!RemComp<WGFootingComponent>(uid))
            return;
        RefreshGrip(HasComp<MobStateComponent>(uid) ? uid : Transform(uid).ParentUid);
    }

    private void UpdateResidue()
    {
        var soles = EntityQueryEnumerator<WGFootingComponent>();
        while (soles.MoveNext(out var uid, out var grip))
        {
            if (_time.CurTime >= grip.Until)
                RemoveGrip(uid);
        }
        var eyes = EntityQueryEnumerator<WGStingingEyesComponent>();
        while (eyes.MoveNext(out var uid, out var sting))
        {
            if (_time.CurTime < sting.Until)
                continue;
            RemComp<WGStingingEyesComponent>(uid);
            _vision.UpdateBlurMagnitude(uid);
        }
    }
}
