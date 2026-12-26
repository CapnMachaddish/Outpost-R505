using System.Linq;
using Content.Server._WG.ShipCommand;
using Content.Server.Cargo.Systems;
using Content.Server.Hands.Systems;
using Content.Server.Silicons.Borgs;
using Content.Shared._WG.BorgSkins;
using Content.Shared.Interaction.Components;
using Content.Shared.Silicons.Borgs.Components;
using Robust.Shared.Containers;

namespace Content.Server._WG.Cyborgs;

/// <summary>
/// Gives an AI ship's cyborg its ID card before it has a type, and the ship's own modules once it does, and keeps the pick
/// from adding to what the ship sells for.
/// </summary>
public sealed partial class WGShipCyborgSystem : EntitySystem
{
    [Dependency] private BorgSystem _borg = default!;
    [Dependency] private HandsSystem _hands = default!;
    [Dependency] private PricingSystem _pricing = default!;
    [Dependency] private WGBorgIdCardServerSystem _cards = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<WGShipCyborgComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<WGShipCyborgComponent, WGBorgSubtypeSelectedEvent>(OnTypeSelected);
        // After the module has made its tools.
        SubscribeLocalEvent<WGUnpricedBorgModuleComponent, BorgModuleSelectedEvent>(OnModuleSelected, after: new[] { typeof(BorgSystem) });
    }

    private void OnMapInit(Entity<WGShipCyborgComponent> ent, ref MapInitEvent args)
    {
        _cards.TryIssue(ent, out _);
    }

    // Raised once the type's own modules are in.
    private void OnTypeSelected(Entity<WGShipCyborgComponent> ent, ref WGBorgSubtypeSelectedEvent args)
    {
        if (!TryComp<BorgChassisComponent>(ent, out var chassis))
            return;

        foreach (var id in ent.Comp.Modules)
        {
            if (chassis.ModuleContainer.ContainedEntities.Any(module => Prototype(module)?.ID == id.Id))
                continue;

            var added = Spawn(id);
            _borg.SetBorgModuleDefault((added, Comp<BorgModuleComponent>(added)), true);
            _borg.SetMaxModules((ent.Owner, chassis), chassis.MaxModules + 1);
            _borg.InsertModule((ent.Owner, chassis), added);
        }

        if (ent.Comp.Priced is not { } priced)
            return;

        foreach (var module in chassis.ModuleContainer.ContainedEntities)
        {
            if (Prototype(module)?.ID is not { } id || priced.Contains(id))
                continue;

            var unpriced = EnsureComp<WGUnpricedBorgModuleComponent>(module);
            TakeOffPrice(module);
            if (chassis.SelectedModule != module)
                continue;

            unpriced.ToolsDone = true;
            // Everything in hand came with the module just now.
            foreach (var held in _hands.EnumerateHeld(ent))
                TakeOffPrice(held);
        }
    }

    private void OnModuleSelected(Entity<WGUnpricedBorgModuleComponent> ent, ref BorgModuleSelectedEvent args)
    {
        // The tools are made the first time the module is picked.
        if (ent.Comp.ToolsDone)
            return;

        ent.Comp.ToolsDone = true;
        // Only the built-in tools: a gripper hand may hold something the cyborg picked up.
        foreach (var held in _hands.EnumerateHeld(args.Chassis))
        {
            if (HasComp<UnremoveableComponent>(held))
                TakeOffPrice(held);
        }
    }

    /// <summary>Takes what an item and everything in it is worth now off its resale value, once.</summary>
    private void TakeOffPrice(EntityUid uid)
    {
        if (!HasComp<WGBargainComponent>(uid) && _pricing.GetPrice(uid, false) is > 0 and var price)
            EnsureComp<WGBargainComponent>(uid).Discount = price;

        if (!TryComp<ContainerManagerComponent>(uid, out var containers))
            return;

        foreach (var container in containers.Containers.Values)
        {
            foreach (var item in container.ContainedEntities)
                TakeOffPrice(item);
        }
    }
}
