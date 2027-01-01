using Content.Server.Forensics;
using Content.Server.Popups;
using Content.Shared._WG.Liquids;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Fluids.Components;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.FixedPoint;
using Content.Shared.Fluids;
using Content.Shared.Interaction;
using Content.Shared.Item;
using Content.Shared.Mobs.Components;
using Content.Shared.Timing;
using Robust.Server.Audio;
using Robust.Shared.Audio;

namespace Content.Server._WG.Liquids;

public sealed partial class WGCoatingSystem
{
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private PopupSystem _popups = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private UseDelaySystem _delay = default!;

    private static readonly string[] WipeSlots = { "gloves", "shoes" };
    private static readonly ReagentId[] WashLiquids = { new("SpaceCleaner", null), new("Water", null), new("Holywater", null) };
    private static readonly ReagentId[] SoapLiquids = { new("SoapReagent", null) };

    private void InitializeCleaning()
    {
        SubscribeLocalEvent<AbsorbentComponent, BeforeRangedInteractEvent>(OnWipe);
        SubscribeLocalEvent<WGCoatingComponent, BeforeRangedInteractEvent>(OnRinseItem);
        SubscribeLocalEvent<WGSoleWetnessComponent, BeforeRangedInteractEvent>(OnRinseSoles);
        SubscribeLocalEvent<CleansForensicsComponent, BeforeRangedInteractEvent>(OnSoap);
    }

    private void OnRinseSoles(Entity<WGSoleWetnessComponent> item, ref BeforeRangedInteractEvent args)
    {
        if (item.Comp.DryAt > _time.CurTime && !HasComp<WGCoatingComponent>(item))
            RinseHeldItem(item, args);
    }

    private void OnRinseItem(Entity<WGCoatingComponent> item, ref BeforeRangedInteractEvent args)
    {
        if (item.Comp.Visible.Coverage > 0 && item.Comp.Visible.Finish != WGFinish.Water)
            RinseHeldItem(item, args);
    }

    /// <summary>Wash a held, stained item with five units of clean water. Leave ordinary refills alone.</summary>
    private void RinseHeldItem(EntityUid item, BeforeRangedInteractEvent args)
    {
        if (args.Handled || !args.CanReach || !HasComp<ItemComponent>(item) || XenoAcid(item) ||
            HasComp<RefillableSolutionComponent>(item))
            return;

        const int cost = 5;
        static bool Clean(Solution mix) => mix.Volume >= cost && mix.GetTotalPrototypeQuantity("Water") == mix.Volume;
        if (args.Target is { } sink)
        {
            if (!HasComp<DrainComponent>(sink) || !_solutions.TryGetDrainableSolution(sink, out var tank, out var water) ||
                !Clean(water))
                return;
            _solutions.SplitSolution(tank.Value, cost);
        }
        else
        {
            if (!_turf.TryGetTileRef(args.ClickLocation, out var tile) ||
                _pools.Contents(tile.Value.GridUid, tile.Value.GridIndices) is not { } pool || !Clean(pool) ||
                _pools.Draw(tile.Value.GridUid, tile.Value.GridIndices, cost) == null)
                return;
        }

        args.Handled = true;
        Wash(item);
        _audio.PlayPvs(RinseSound, item);
    }

    private static readonly SoundSpecifier RinseSound = new SoundCollectionSpecifier("FootstepWater");

    private void OnWipe(Entity<AbsorbentComponent> tool, ref BeforeRangedInteractEvent args)
    {
        if (HasComp<ItemComponent>(tool))
            Wipe(args, tool.Comp);
    }

    private void OnSoap(Entity<CleansForensicsComponent> tool, ref BeforeRangedInteractEvent args)
    {
        // A rag also cleans forensics. Its absorbed solution belongs to OnWipe.
        if (!HasComp<AbsorbentComponent>(tool))
            Wipe(args, null);
    }

    /// <summary>Blot fresh blood or spend up to two units to scrub a stain. Forensic evidence stays separate.</summary>
    private void Wipe(BeforeRangedInteractEvent args, AbsorbentComponent? cloth)
    {
        if (args.Handled || !args.CanReach || args.Target is not { } target || target == args.Used ||
            !CanCoat(target) ||
            BloodySurface(target) is not { } surface || surface == args.Used)
            return;

        var tool = args.Used;
        if (!_solutions.TryGetSolution(tool, cloth == null ? "soap" : AbsorbentComponent.SolutionName,
                out var container, out var mix))
            return;

        args.Handled = true;
        if (TryComp<UseDelayComponent>(tool, out var delay) && _delay.IsDelayed((tool, delay)))
            return;

        var mark = SurfaceMark(surface);
        var needed = FixedPoint2.New(MathF.Ceiling(mark.Coverage * 2f));
        var spent = FixedPoint2.Zero;
        foreach (var reagent in cloth == null ? SoapLiquids : WashLiquids)
        {
            var amount = FixedPoint2.Min(needed - spent, mix.GetReagentQuantity(reagent));
            if (amount > 0 && _solutions.RemoveReagent(container.Value, reagent, amount))
                spent += amount;
            if (spent >= needed)
                break;
        }

        var strength = spent.Float() * 0.5f;
        if (spent == 0)
        {
            if (cloth == null)
                return;
            if (mark.WetUntil <= _time.CurTime)
            {
                _popups.PopupEntity(Loc.GetString("wg-coating-dried-blood", ("tool", tool)), args.User, args.User);
                return;
            }

            strength = Math.Min(0.35f * mark.Freshness(_time.CurTime), mark.Coverage);
            Deposit(tool, mark.Tint, WGFinish.Blood, strength, null, mark.WetUntil);
        }

        WashStain(target, surface, strength);
        if (!HasComp<MobStateComponent>(surface) && SurfaceMark(surface).Coverage <= 0)
        {
            WashTracks(surface, 1f);
            RemComp<WGSoleWetnessComponent>(surface);
        }
        var parent = Transform(target).ParentUid;
        if (HasComp<MobStateComponent>(parent) && Surface(parent) == target)
            Refresh(parent);
        if (delay != null)
            _delay.TryResetDelay((tool, delay));
        if (cloth != null)
            _audio.PlayPvs(cloth.PickupSound, target);
    }

    /// <summary>Clean the exposed layer first, then blood picked up on gloves and footwear.</summary>
    private EntityUid? BloodySurface(EntityUid target)
    {
        if (XenoAcid(target))
            return null;
        var surface = Surface(target);
        if (SurfaceMark(surface) is { Finish: WGFinish.Blood, Coverage: > 0 })
            return surface;

        if (HasComp<MobStateComponent>(target))
        {
            foreach (var slot in WipeSlots)
            {
                if (_inventory.TryGetSlotEntity(target, slot, out var gear) &&
                    SurfaceMark(gear.Value) is { Finish: WGFinish.Blood, Coverage: > 0 })
                    return gear;
            }
        }
        return null;
    }
}
