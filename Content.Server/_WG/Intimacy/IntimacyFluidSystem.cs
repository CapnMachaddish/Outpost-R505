using Content.Server.Fluids.EntitySystems;
using Content.Shared._Common.Consent;
using Content.Shared._WG.CCVar;
using Content.Shared._WG.Genitals;
using Content.Shared._WG.Genitals.Components;
using Content.Shared._WG.Genitals.Systems;
using Content.Shared._WG.Intimacy;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Maps;
using Robust.Shared.Configuration;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.Intimacy;

/// <summary>Private deposits stay on the recipient. Only explicitly spilled or collected chemistry enters the world.</summary>
public sealed partial class IntimacyFluidSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _time = default!;
    [Dependency] private GenitalConsentSystem _consent = default!;
    [Dependency] private SharedGenitalsSystem _genitals = default!;
    [Dependency] private TurfSystem _turf = default!;
    [Dependency] private PuddleSystem _puddles = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    private static readonly ProtoId<ConsentTogglePrototype> Toggle = "WGIntimacyFluids";
    private TimeSpan _nextCheck;

    public override void Initialize()
    {
        base.Initialize();
        Subs.CVar(_cfg, WolfgateCVars.IntimacyNsfwEnabled, OnFlag);
        Subs.CVar(_cfg, WolfgateCVars.AnatomyEnabled, OnFlag);
        Subs.CVar(_cfg, WolfgateCVars.IntimacyEnabled, OnFlag);
        Subs.CVar(_cfg, WolfgateCVars.IntimacyClimaxEnabled, OnFlag);
        Subs.CVar(_cfg, WolfgateCVars.IntimacyFluids, OnFlag);
        Subs.CVar(_cfg, WolfgateCVars.IntimacyPhysiology, enabled =>
        {
            if (!enabled)
                PurgeReserves(true);
        });
    }

    private void OnFlag(bool enabled)
    {
        if (enabled)
            return;

        Purge(true);
        PurgeReserves(true);
        ClearWorldFluid("WGCum", "WGClearFluid");
    }

    /// <summary>Remove only this reagent from existing puddles and containers on live shutdown.</summary>
    internal void ClearWorldFluid(params string[] ids)
    {
        var query = AllEntityQuery<SolutionComponent>();
        var affected = new List<Entity<SolutionComponent>>();
        while (query.MoveNext(out var uid, out var solution))
        {
            foreach (var id in ids)
            {
                if (solution.Solution.GetTotalPrototypeQuantity(id) <= 0)
                    continue;
                affected.Add((uid, solution));
                break;
            }
        }

        foreach (var entity in affected)
        {
            if (TerminatingOrDeleted(entity.Owner))
                continue;

            var solution = entity.Comp.Solution;
            foreach (var id in ids)
                solution.RemoveReagent(id, solution.Volume, ignoreReagentData: true);
            _solutions.UpdateChemicals(entity, needsReactionsProcessing: false);
        }
    }

    internal bool Allowed(EntityUid body)
    {
        return WolfgateCVars.AllowsClimax(_cfg) && _cfg.GetCVar(WolfgateCVars.IntimacyFluids)
            && _genitals.IsAdult(body) && _genitals.IsEligible(body) && _consent.TargetConsents(body)
            && _consent.HasStrictConsent(body, IntimacySystem.Toggle) && _consent.HasStrictConsent(body, Toggle)
            && HasComp<ActorComponent>(body);
    }

    private bool Owned(EntityUid body, PrivateFluidComponent fluid)
    {
        return Allowed(body) && Comp<ActorComponent>(body).PlayerSession.UserId == fluid.Player;
    }

    /// <summary>Refill lazily. Reading a private panel must never discard partial units.</summary>
    private PrivateReserveComponent? Reserve(EntityUid uid)
    {
        if (!_cfg.GetCVar(WolfgateCVars.IntimacyPhysiology))
            return null;

        var settings = Comp<GenitalsComponent>(uid).SourceProfile?.Physiology.Normalized() ?? new InteractionPhysiology();
        var owner = Comp<ActorComponent>(uid).PlayerSession.UserId;
        if (!TryComp<PrivateReserveComponent>(uid, out var reserve) || reserve.Player != owner)
        {
            reserve = EnsureComp<PrivateReserveComponent>(uid);
            reserve.Player = owner;
            reserve.Units = settings.Capacity;
        }

        reserve.Capacity = settings.Capacity;
        var elapsed = Math.Max(0, (_time.CurTime - reserve.LastUpdate).TotalMinutes);
        reserve.Units = Math.Min(reserve.Capacity, reserve.Units + settings.ProductionPerMinute * elapsed);
        reserve.LastUpdate = _time.CurTime;
        return reserve;
    }

    private void PurgeReserves(bool all)
    {
        var query = AllEntityQuery<PrivateReserveComponent>();
        while (query.MoveNext(out var uid, out var reserve))
        {
            if (all || !Allowed(uid) || Comp<ActorComponent>(uid).PlayerSession.UserId != reserve.Player)
                RemComp<PrivateReserveComponent>(uid);
        }
    }

    internal void DescribeReserve(EntityUid body, IntimacyView view)
    {
        if (!Allowed(body) || Reserve(body) is not { } reserve)
            return;

        view.Reserve = (int) reserve.Units;
        view.Capacity = reserve.Capacity;
    }

    /// <summary>One source of truth for chemistry, appearance and production limits.</summary>
    internal static (string Id, int Units) Production(GenitalsComponent anatomy)
    {
        if (anatomy.HasExternalOrgan(GenitalSlot.Penis) && anatomy.HasOrgan(GenitalSlot.Testicles)
            && (anatomy.Lost & GenitalSlotFlags.Testicles) == 0)
        {
            var units = Math.Clamp(4 + (anatomy.Testicles?.Step ?? 0), 5, 9);
            return (anatomy.SourceProfile?.Ejaculate == EjaculateType.Clear ? "WGClearFluid" : "WGCum", units);
        }

        return anatomy.HasExternalOrgan(GenitalSlot.Vagina) ? ("WGClearFluid", 3) : ("", 0);
    }

    private bool MayLeak(EntityUid body) => _cfg.GetCVar(WolfgateCVars.IntimacyLeaks)
        && _consent.HasStrictConsent(body, "WGIntimacyLeaks");

    internal bool CanDeposit(EntityUid source, EntityUid target)
    {
        return Allowed(source) && Allowed(target) && TryComp<GenitalsComponent>(source, out var anatomy)
            && Production(anatomy).Units > 0
            && Reserve(source) is not { Units: < 1 };
    }

    /// <summary>Exterior contact consumes production but leaves only a cosmetic stain.</summary>
    internal bool Deposit(EntityUid source, EntityUid body, bool inside, ConceptionRoute route = ConceptionRoute.None,
        bool face = false, bool discreet = false)
    {
        return DepositUnits(source, body, inside, route, face, discreet) > 0;
    }

    internal int DepositUnits(EntityUid source, EntityUid body, bool inside, ConceptionRoute route,
        bool face, bool discreet)
    {
        if (!CanDeposit(source, body) || !TryComp<GenitalsComponent>(source, out var anatomy))
            return 0;

        var reserve = Reserve(source);
        var (id, units) = Production(anatomy);
        var amount = Math.Min(units, (int) (reserve?.Units ?? units));
        // A maw swallows it, so there is nothing to hold, leak or release.
        if (inside && route == ConceptionRoute.Maw)
        {
            if (reserve != null)
                reserve.Units -= amount;
            return amount;
        }

        if (TryComp<PrivateFluidComponent>(body, out var previous) && !Owned(body, previous))
            RemComp<PrivateFluidComponent>(body);

        var fluid = EnsureComp<PrivateFluidComponent>(body);
        fluid.Player = Comp<ActorComponent>(body).PlayerSession.UserId;
        if (inside)
        {
            amount = Math.Min(amount, fluid.Internal.AvailableVolume.Int());
            if (amount <= 0)
                return 0;
            var empty = fluid.Internal.Volume == 0;
            fluid.Internal.AddReagent(id, amount);
            fluid.Routes |= route;
            fluid.LastRoute = route;
            fluid.LastClear = id == "WGClearFluid";
            // Keep a mixture private if any part was received discreetly or without leak consent.
            fluid.PrivateInside = !empty && fluid.PrivateInside || discreet || !MayLeak(body);
            fluid.NextLeak = _time.CurTime + TimeSpan.FromSeconds(12);
        }
        else
            Stain(body, fluid, face, id == "WGClearFluid", discreet);

        if (reserve != null)
            reserve.Units -= amount;
        return amount;
    }

    /// <summary>Preview or create a puddle on the actor's current tile. Retained water absorbs spills instead.</summary>
    internal int FloorUnits(EntityUid source, bool spill)
    {
        if (!Allowed(source) || !TryComp<GenitalsComponent>(source, out var anatomy)
            || !_turf.TryGetTileRef(Transform(source).Coordinates, out var tile)
            || tile.Value.Tile.IsEmpty || _turf.IsSpace(tile.Value)
            || _turf.GetContentTileDefinition(tile.Value) is { WGLiquidDepth: > 0 } or { WGBedDepth: > 0 } or { WGBasinDepth: > 0 })
            return 0;

        var (id, units) = Production(anatomy);
        var reserve = Reserve(source);
        var amount = Math.Min(units, (int) (reserve?.Units ?? units));
        if (!spill || amount <= 0)
            return amount;

        if (!_puddles.TrySpillAt(tile.Value, new Solution(id, amount), out _, sound: false))
            return 0;

        if (reserve != null)
            reserve.Units -= amount;
        return amount;
    }

    /// <summary>Limit transfers by available production, refill limits and free space.</summary>
    internal int TransferUnits(EntityUid source, EntityUid vessel, bool add)
    {
        if (!Allowed(source) || !TryComp<GenitalsComponent>(source, out var anatomy)
            || Production(anatomy).Units == 0
            || !TryComp<RefillableSolutionComponent>(vessel, out var refill)
            || !_solutions.TryGetRefillableSolution((vessel, refill, null), out var soln, out var solution))
            return 0;

        var reserve = Reserve(source);
        var (id, units) = Production(anatomy);
        var amount = Math.Min(Math.Min(units, (int) (reserve?.Units ?? units)),
            Math.Min(refill.MaxRefill?.Int() ?? units, solution.AvailableVolume.Int()));
        if (!add || amount <= 0)
            return amount;

        _solutions.TryAddReagent(soln.Value, id, amount, out var accepted);
        if (reserve != null)
            reserve.Units -= accepted.Int();
        return accepted.Int();
    }

    internal void Describe(EntityUid body, IntimacyView view)
    {
        view.CanWipe = CanWipe(body);
        view.CanReleaseFluid = TryComp<PrivateFluidComponent>(body, out var fluid)
            && Owned(body, fluid) && fluid.Internal.Volume > 0;
    }

    /// <summary>Releasing retained fluid consumes the solution. A stain cannot be collected or spilled.</summary>
    internal bool Handle(EntityUid body, IntimacyCommand command)
    {
        if (command == IntimacyCommand.Wipe && CanWipe(body))
        {
            Wash(body);
            return true;
        }

        if (command != IntimacyCommand.ReleaseFluid || !TryComp<PrivateFluidComponent>(body, out var fluid)
            || !Owned(body, fluid) || fluid.Internal.Volume == 0)
            return false;

        Stain(body, fluid, false, fluid.Internal.GetTotalPrototypeQuantity("WGCum") == 0, fluid.PrivateInside);
        fluid.Internal.RemoveAllSolution();
        fluid.Routes = ConceptionRoute.None;
        return true;
    }

    /// <summary>Clean showers and wiping only remove exposed fluid.</summary>
    public void Wash(EntityUid body)
    {
        EntityManager.System<BladderSystem>().Wash(body);
        RemComp<PrivateGarmentStainComponent>(body);
        if (!HasComp<GenitalsComponent>(body) && !HasComp<PrivateFluidComponent>(body))
            return;

        WashSurface(body, false);
        WashSurface(body, true);
        if (TryComp<PrivateFluidComponent>(body, out var fluid) && !fluid.Stained && fluid.Internal.Volume == 0)
            RemComp<PrivateFluidComponent>(body);
    }

    /// <summary>Commit exactly one unit only when the world accepts the spill.</summary>
    internal bool Leak(EntityUid body, PrivateFluidComponent fluid)
    {
        if (fluid.Internal.Volume < 1 || !Owned(body, fluid))
            return false;
        if (!MayLeak(body))
            fluid.PrivateInside = true;
        if (fluid.PrivateInside || _time.CurTime < fluid.NextLeak)
            return false;

        fluid.NextLeak = _time.CurTime + TimeSpan.FromSeconds(12);
        var spill = fluid.Internal.Clone().SplitSolution(1);
        if (!_puddles.TrySpillAt(body, spill, out _, sound: false))
            return false;
        fluid.Internal.SplitSolution(1);
        if (fluid.Internal.Volume == 0)
            fluid.Routes = ConceptionRoute.None;
        return true;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_time.CurTime < _nextCheck || !_cfg.GetCVar(WolfgateCVars.IntimacyFluids))
            return;

        _nextCheck = _time.CurTime + TimeSpan.FromSeconds(1);
        Purge(false);
        PurgeReserves(false);
        var interactions = EntityManager.System<IntimacySystem>();
        _stained.Clear();
        RefreshGarments(interactions, _stained);
        var query = AllEntityQuery<PrivateFluidComponent>();
        while (query.MoveNext(out var uid, out var fluid))
        {
            if (!Owned(uid, fluid))
                continue;
            var leak = Leak(uid, fluid);
            if (_stained.Remove(uid) || leak || fluid.Stained)
                interactions.Residue(uid, leak);
            if (!fluid.Stained && fluid.Internal.Volume == 0)
                RemComp<PrivateFluidComponent>(uid);
        }
        foreach (var wearer in _stained)
            interactions.Residue(wearer, false);
    }

    private readonly HashSet<EntityUid> _stained = new();

    private void Purge(bool all)
    {
        var garments = AllEntityQuery<PrivateGarmentStainComponent>();
        while (garments.MoveNext(out var item, out var mark))
        {
            if (all || !Authorized(mark))
                RemComp<PrivateGarmentStainComponent>(item);
        }

        var query = AllEntityQuery<PrivateFluidComponent>();
        while (query.MoveNext(out var uid, out var fluid))
        {
            if (all || !Owned(uid, fluid))
                RemComp<PrivateFluidComponent>(uid);
        }
    }
}

/// <summary>A color and drying deadline for one region. No recoverable chemistry.</summary>
internal readonly record struct CosmeticStain(bool Clear, bool Discreet, TimeSpan DryAt)
{
    internal InteractionStain? Appearance(TimeSpan now, bool owner) =>
        Discreet && !owner ? null : new InteractionStain(Clear, MathF.Round(Math.Max(0f, (float) (DryAt - now).TotalSeconds), 2));
}

/// <summary>Server-only chemistry, outside the public solution scanner and replay state.</summary>
[RegisterComponent]
public sealed partial class PrivateFluidComponent : Component
{
    internal const int Capacity = 50;
    internal ConceptionRoute Routes;
    internal ConceptionRoute LastRoute;
    internal bool LastClear;
    internal CosmeticStain? FaceStain;
    internal CosmeticStain? BodyStain;
    internal bool Stained => BodyStain != null || FaceStain != null;
    internal bool PrivateInside;
    internal TimeSpan NextLeak;
    internal readonly Solution Internal = new() { MaxVolume = Capacity };
    internal NetUserId Player;
}

/// <summary>Private production state follows the current player on this body only.</summary>
[RegisterComponent]
public sealed partial class PrivateReserveComponent : Component
{
    internal NetUserId Player;
    internal double Units;
    internal int Capacity;
    internal TimeSpan LastUpdate;
}
