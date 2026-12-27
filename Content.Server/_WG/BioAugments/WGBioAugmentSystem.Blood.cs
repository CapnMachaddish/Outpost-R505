using Content.Server.Body.Components;
using Content.Shared._Goobstation.Flashbang;
using Content.Shared._WG.BioAugments;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Damage;
using Content.Shared.FixedPoint;

namespace Content.Server._WG.BioAugments;

/// <summary>Marks a medipen that can replenish a bioaugmented host.</summary>
[RegisterComponent]
public sealed partial class WGSerumMedipenComponent : Component
{
}

/// <summary>The actual dose and recipient of a successful hypospray transfer.</summary>
[ByRefEvent]
public readonly record struct WGHyposprayInjectedEvent(EntityUid Target, Solution Dose);

/// <summary>Blood removed by bleeding, before it accumulates into a puddle.</summary>
[ByRefEvent]
public readonly record struct WGBloodLostEvent(FixedPoint2 Volume);

/// <summary>Temporary light sensitivity while an unmodified body clears circulating goo.</summary>
[RegisterComponent]
public sealed partial class WGBioExposureComponent : Component
{
    public TimeSpan NextTick;
}

public sealed partial class WGBioAugmentSystem
{
    [Dependency] private DamageableSystem _damage = default!;

    private const int BleedLossPercent = 10;

    private const string Serum = "WGStemCellSerum";

    /// <summary>Only serum delivered by a dedicated pen can replenish the reserve.</summary>
    private void OnSerumInjected(Entity<WGSerumMedipenComponent> ent, ref WGHyposprayInjectedEvent args)
    {
        if (!TryComp<WGBioHostComponent>(args.Target, out var host))
            return;

        var volume = args.Dose.GetTotalPrototypeQuantity(Serum);
        if (volume <= 0)
            return;

        host.Reserve.Absorb(volume);
        Refresh(args.Target, host);
    }

    /// <summary>Clear circulating serum and goo separately from medipen refills.</summary>
    private void OnBloodChanged(Entity<BloodstreamComponent> ent, ref SolutionContainerChangedEvent args)
    {
        if (args.SolutionId != ent.Comp.ChemicalSolutionName || TerminatingOrDeleted(ent))
            return;

        var volume = args.Solution.GetTotalPrototypeQuantity(Goo);
        if (!HasComp<WGBioHostComponent>(ent))
        {
            if (volume > 0 && !HasComp<WGBioExposureComponent>(ent))
            {
                EnsureComp<WGBioExposureComponent>(ent).NextTick = _time.CurTime + TimeSpan.FromSeconds(10);
                Warn(ent, "wg-bio-exposure");
            }
            else if (volume == 0 && HasComp<WGBioExposureComponent>(ent))
                RemComp<WGBioExposureComponent>(ent);
            return;
        }

        var serum = args.Solution.GetTotalPrototypeQuantity(Serum);
        if (volume <= 0 && serum <= 0
            || !_solutions.ResolveSolution(ent.Owner, ent.Comp.ChemicalSolutionName, ref ent.Comp.ChemicalSolution))
            return;

        RemoveReagent(args.Solution, Goo, volume);
        RemoveReagent(args.Solution, Serum, serum);
        _solutions.UpdateChemicals(ent.Comp.ChemicalSolution.Value, needsReactionsProcessing: false);
    }

    /// <summary>Carry sub-unit costs across small bleeds independently of the upkeep timer.</summary>
    private void OnBloodLost(Entity<WGBioHostComponent> ent, ref WGBloodLostEvent args)
    {
        var host = ent.Comp;
        var state = host.Reserve;
        if (args.Volume <= 0 || host.Sleeping || state.Fuel == 0 || _mobs.IsDead(ent))
            return;

        var scaled = args.Volume.Value * WGBioReserve.Hundredth * BleedLossPercent + host.BleedRemainder;
        var before = state.Fuel;
        state.Fuel = Math.Max(0, before - scaled / 100);
        host.BleedRemainder = state.Fuel == 0 ? 0 : scaled % 100;
        if (before == state.Fuel)
            return;

        WarnDepletion(ent, before, state.Fuel);
        if (state.Fuel == 0)
        {
            Refresh(ent, host);
            return;
        }
        var status = Comp<WGBioStatusComponent>(ent);
        status.State = state.Pack();
        Dirty(ent, status);
    }

    private static void RemoveReagent(Solution solution, string reagent, FixedPoint2 amount)
    {
        // Removing a fraction across several reagent data variants can round every share to zero.
        for (var i = solution.Contents.Count - 1; i >= 0 && amount > 0; i--)
        {
            var (id, quantity) = solution.Contents[i];
            if (id.Prototype == reagent)
                amount -= solution.RemoveReagent(id, FixedPoint2.Min(amount, quantity));
        }
    }

    private void WarnDepletion(EntityUid uid, int before, int after)
    {
        if (before > 0 && after == 0)
            Warn(uid, "wg-bio-starved");
        else if (before >= WGBioReserve.Capacity / 5 && after < WGBioReserve.Capacity / 5)
            Warn(uid, "wg-bio-warning");
    }

    private void OnExposureFlash(Entity<WGBioExposureComponent> ent, ref FlashDurationMultiplierEvent args)
    {
        args.Multiplier *= 1.5f;
    }

    /// <summary>Unadapted bodies clear up to five units every ten seconds at a cost in poison damage.</summary>
    private void UpdateExposure(TimeSpan now)
    {
        var query = EntityQueryEnumerator<WGBioExposureComponent, BloodstreamComponent>();
        while (query.MoveNext(out var uid, out var exposure, out var blood))
        {
            if (exposure.NextTick > now || !_mobs.IsAlive(uid))
                continue;
            exposure.NextTick = now + TimeSpan.FromSeconds(10);
            if (!_solutions.ResolveSolution(uid, blood.ChemicalSolutionName, ref blood.ChemicalSolution, out var stream))
                continue;
            var cleared = FixedPoint2.Min(5, stream.GetTotalPrototypeQuantity(Goo));
            if (cleared <= 0)
                continue;
            RemoveReagent(stream, Goo, cleared);
            _solutions.UpdateChemicals(blood.ChemicalSolution.Value, needsReactionsProcessing: false);
            var injury = new DamageSpecifier();
            injury.DamageDict["Poison"] = cleared;
            _damage.TryChangeDamage(uid, injury, ignoreResistances: true);
        }
    }
}
