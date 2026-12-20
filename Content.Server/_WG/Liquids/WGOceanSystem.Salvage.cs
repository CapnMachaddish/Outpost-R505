using System.Numerics;
using Content.Server.Storage.Components;
using Content.Shared._WG.Liquids;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Item;
using Content.Shared.Mobs.Components;
using Content.Shared.Movement.Components;
using Content.Shared.Verbs;
using Robust.Shared.Audio;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics.Components;

namespace Content.Server._WG.Liquids;

/// <summary>Single-use flotation for submerged cargo.</summary>
[RegisterComponent]
public sealed partial class WGLiftBagComponent : Component;

public sealed partial class WGOceanSystem
{
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    private readonly Queue<(TimeSpan Due, EntityUid Bed, EntityUid Sea, Vector2i At)> _regrowth = new();

    private void InitializeSalvage()
    {
        SubscribeLocalEvent<InputMoverComponent, WGGatherEvent>(OnGather);
        SubscribeLocalEvent<WGLiftBagComponent, AfterInteractEvent>(OnAttach);
        SubscribeLocalEvent<WGLiftBagComponent, WGLiftEvent>(OnLift);
        SubscribeLocalEvent<WGBuoyantComponent, GetVerbsEvent<Verb>>(OnDeflate);
        SubscribeLocalEvent<WGBuoyantComponent, ExaminedEvent>(OnExamineBag);
    }

    private void AddGatherVerb(EntityUid uid, GetVerbsEvent<Verb> args)
    {
        var xf = Transform(uid);
        var grid = xf.ParentUid;
        var cell = xf.LocalPosition.Floored();
        if (Specimen(uid, grid, cell) == null)
            return;
        args.Verbs.Add(new Verb
        {
            Text = Loc.GetString("wg-liquids-gather"),
            Act = () => _strokes.TryStartDoAfter(new DoAfterArgs(EntityManager, uid, 1.5f,
                new WGGatherEvent { Grid = GetNetEntity(grid), Cell = cell }, uid)
                { BreakOnMove = true, NeedHand = true }),
        });
    }

    private string? Specimen(EntityUid user, EntityUid bed, Vector2i cell)
    {
        if (!TryComp<MapGridComponent>(bed, out var grid) || !_map.TryGetTile(grid, cell, out var tile) ||
            TryComp<WGHarvestedBedComponent>(bed, out var state) &&
            (state.Picked.Count >= 128 || state.Picked.Contains(cell)))
            return null;
        var def = _turf.GetContentTileDefinition(tile);
        // Once the bottom is within standing reach, the swimmer is on the surface grid.
        if (!HasComp<WGSwimBelowComponent>(bed) &&
            (def.WGSeabedTile == null || _water.Contact(user) is not { Infinite: true, Depth: > 0f and < WGSwimming.MinimumDepth }))
            return null;
        return WGSeabed.Yield(WGSeabed.Select(def.WGSeabedTile?.Id ?? def.ID, cell, out var seed), seed);
    }

    private void OnGather(Entity<InputMoverComponent> ent, ref WGGatherEvent args)
    {
        if (args.Handled || args.Cancelled || args.User != ent.Owner || !_blocker.CanInteract(ent, ent))
            return;
        args.Handled = true;
        TryGather(ent.Owner, GetEntity(args.Grid), args.Cell);
    }

    /// <summary>Recheck the original bed and claim both views before creating a specimen.</summary>
    public bool TryGather(EntityUid user, EntityUid bed, Vector2i cell)
    {
        var xf = Transform(user);
        if (xf.ParentUid != bed || xf.LocalPosition.Floored() != cell ||
            !TryComp<WGOceanLayerComponent>(bed, out var layer) ||
            TerminatingOrDeleted(layer.Other) || Specimen(user, bed, cell) is not { } item)
            return false;

        MarkBed(bed, cell, true);
        MarkBed(layer.Other, cell, true);
        _regrowth.Enqueue((_diveTime.CurTime + TimeSpan.FromMinutes(5), bed, layer.Other, cell));
        var sample = SpawnAttachedTo(item, xf.Coordinates);
        _hands.TryPickupAnyHand(user, sample);
        return true;
    }

    private void MarkBed(EntityUid grid, Vector2i cell, bool picked)
    {
        if (TerminatingOrDeleted(grid))
            return;
        var state = EnsureComp<WGHarvestedBedComponent>(grid);
        if (picked)
            state.Picked.Add(cell);
        else
            state.Picked.Remove(cell);
        Dirty(grid, state);
    }

    private void RegrowBeds()
    {
        while (_regrowth.TryPeek(out var next) && next.Due <= _diveTime.CurTime)
        {
            _regrowth.Dequeue();
            MarkBed(next.Bed, next.At, false);
            MarkBed(next.Sea, next.At, false);
        }
    }

    private void OnAttach(EntityUid bag, WGLiftBagComponent component, AfterInteractEvent args)
    {
        if (args.Handled || !args.CanReach || args.Target is not { } cargo)
            return;
        args.Handled = true;
        if (!CanLift(cargo))
        {
            _popup.PopupEntity(Loc.GetString("wg-liquids-lift-blocked"), cargo, args.User);
            return;
        }
        // The load and diver can drift relative to one another while the straps are fastened.
        _strokes.TryStartDoAfter(new DoAfterArgs(EntityManager, args.User, 2f, new WGLiftEvent(), bag,
            target: cargo, used: bag) { BreakOnMove = false, NeedHand = true, DistanceThreshold = 2f });
    }

    private void OnLift(Entity<WGLiftBagComponent> ent, ref WGLiftEvent args)
    {
        if (args.Cancelled || args.Handled || args.Target is not { } cargo ||
            !_hands.IsHolding(args.User, ent.Owner, out _) || !_interaction.InRangeUnobstructed(args.User, cargo, 2f))
            return;
        args.Handled = true;
        if (!TryLift(cargo))
        {
            _popup.PopupEntity(Loc.GetString("wg-liquids-lift-blocked"), cargo, args.User);
            return;
        }
        _audio.PlayPvs(Descent, args.User, AudioParams.Default.WithVolume(-5f));
        QueueDel(ent);
    }

    private bool CanLift(EntityUid cargo)
    {
        if (TerminatingOrDeleted(cargo) || HasComp<WGBuoyantComponent>(cargo) || HasComp<MobStateComponent>(cargo) ||
            Transform(cargo) is not { Anchored: false } xf || !_water.OpenSea(xf))
            return false;
        if (!TryComp<EntityStorageComponent>(cargo, out var crate))
            return HasComp<ItemComponent>(cargo);
        if (crate.Open)
            return false;
        foreach (var item in crate.Contents.ContainedEntities)
        {
            if (HasComp<MobStateComponent>(item))
                return false;
        }
        return true;
    }

    /// <summary>Use the same landing checks as a diver and keep the load floating until cut loose.</summary>
    public bool TryLift(EntityUid cargo)
    {
        if (!CanLift(cargo) || !TryComp<PhysicsComponent>(cargo, out var body))
            return false;
        var xf = Transform(cargo);
        if (!TryComp<WGOceanLayerComponent>(xf.ParentUid, out var layer) || !layer.Submerged ||
            !CanLand(xf, layer.Other, true, singleTile: true) || !CrossLayer(cargo, layer))
            return false;
        EnsureComp<WGBuoyantComponent>(cargo).LiftBag = true;
        _physics.SetLinearVelocity(cargo, Vector2.Zero, body: body);
        return true;
    }

    private void OnExamineBag(Entity<WGBuoyantComponent> ent, ref ExaminedEvent args)
    {
        if (ent.Comp.LiftBag)
            args.PushMarkup(Loc.GetString("wg-liquids-bag-attached"));
    }

    private void OnDeflate(Entity<WGBuoyantComponent> ent, ref GetVerbsEvent<Verb> args)
    {
        if (!args.CanAccess || !args.CanInteract || !ent.Comp.LiftBag)
            return;
        args.Verbs.Add(new Verb
        {
            Text = Loc.GetString("wg-liquids-deflate"),
            Act = () => RemComp<WGBuoyantComponent>(ent.Owner),
        });
    }
}
