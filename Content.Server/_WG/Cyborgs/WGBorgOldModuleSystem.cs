using System.Linq;
using Content.Server.Silicons.Borgs;
using Content.Shared._NF.Silicons.Borgs;
using Content.Shared.Silicons.Borgs.Components;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Cyborgs;

/// <summary>
/// Empties a module that has lost its gripper hands, such as a tool module saved on a ship before those moved to the
/// gripper module. A cyborg saved with it is given a gripper module, which takes over the ID card. One that has a gripper
/// module keeps a used card in place of its own unused one. What else the old hands held is put down.
/// </summary>
public sealed partial class WGBorgOldModuleSystem : EntitySystem
{
    [Dependency] private BorgSystem _borg = default!;
    [Dependency] private DroppableBorgModuleSystem _droppable = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private WGBorgIdCardServerSystem _cards = default!;

    private static readonly EntProtoId GripperModule = "WGBorgModuleGripper";
    private const string GripperModuleId = "WGGripper";

    // The containers a module with gripper hands keeps, by DroppableBorgModuleComponent's defaults.
    public const string ItemsContainer = "nf-droppable-items";
    public const string PlaceholdersContainer = "nf-item-placeholders";

    public override void Initialize()
    {
        base.Initialize();

        // After the borg system, so a cyborg with nothing selected opens on this module and not on the gripper.
        SubscribeLocalEvent<BorgModuleComponent, BorgModuleInstalledEvent>(OnInstalled, after: new[] { typeof(BorgSystem) });
    }

    private void OnInstalled(Entity<BorgModuleComponent> ent, ref BorgModuleInstalledEvent args)
    {
        if (HasComp<DroppableBorgModuleComponent>(ent) || !_container.TryGetContainer(ent, ItemsContainer, out var items))
            return;

        // The containers stay behind once emptied, and a module only gets its cyborg a gripper once.
        if (items.ContainedEntities.Count > 0 && TryComp<BorgChassisComponent>(args.ChassisEnt, out var chassis) && !HasGripper(chassis))
        {
            foreach (var item in items.ContainedEntities.ToArray())
            {
                if (_cards.TryKeep(args.ChassisEnt, item))
                    break;
            }

            FitGripper((args.ChassisEnt, chassis));
        }

        foreach (var item in items.ContainedEntities.ToArray())
        {
            if (_cards.TryTakeOver(args.ChassisEnt, item))
                break;
        }

        _droppable.WgRetireHands(ent, args.ChassisEnt, ItemsContainer, PlaceholdersContainer);
    }

    private bool HasGripper(BorgChassisComponent chassis)
    {
        foreach (var module in chassis.ModuleContainer.ContainedEntities)
        {
            if (TryComp<DroppableBorgModuleComponent>(module, out var droppable) && droppable.ModuleId == GripperModuleId)
                return true;
        }

        return false;
    }

    /// <summary>
    /// Gives a cyborg a gripper module, with a slot for it if none is free. The module takes the card kept in the chassis;
    /// if it can't be fitted, the card stays there.
    /// </summary>
    private void FitGripper(Entity<BorgChassisComponent> borg)
    {
        var slots = borg.Comp.MaxModules;
        if (borg.Comp.ModuleCount >= slots)
            _borg.SetMaxModules(borg, borg.Comp.ModuleCount + 1);

        var gripper = Spawn(GripperModule);
        if (_borg.CanInsertModule(borg, gripper, borg.Comp))
            _borg.InsertModule(borg, gripper);

        if (_container.IsEntityInContainer(gripper))
        {
            // Does nothing if inserting it into a running cyborg has installed it.
            _borg.InstallModule(borg, gripper, borg.Comp);
        }
        else
        {
            Del(gripper);
            _borg.SetMaxModules(borg, slots);
        }

        Dirty(borg);
    }
}
