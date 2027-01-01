using System.Linq;
using Content.Shared._CE.ZLevels.Flight;
using Content.Shared.Humanoid;
using Content.Shared.Inventory;
using Content.Shared.Inventory.Events;
using Content.Shared.Popups;
using Content.Shared.Tag;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.InnateOrgans;

/// <summary>
/// Keeps winged flyers, native or picked, on the ground in a hardsuit or without wings, and lands them when they lose
/// what they fly with. Jetpacks don't go through here.
/// </summary>
public sealed partial class WingedFlightSystem : EntitySystem
{
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private TagSystem _tags = default!;

    private const string SuitSlot = "outerClothing";
    private static readonly ProtoId<TagPrototype> HardsuitTag = "Hardsuit";

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGWingedFlyerComponent, CEStartFlightAttemptEvent>(OnStartAttempt);
        SubscribeLocalEvent<WGWingedFlyerComponent, DidEquipEvent>(OnEquip);
        SubscribeLocalEvent<WGWingedFlyerComponent, ComponentShutdown>(OnShutdown);
    }

    private void OnStartAttempt(Entity<WGWingedFlyerComponent> ent, ref CEStartFlightAttemptEvent args)
    {
        string? reason = null;
        if (InHardsuit(ent))
            reason = "wg-winged-flight-hardsuit";
        else if (!HasWings(ent))
            reason = "wg-winged-flight-wingless";

        if (reason == null)
            return;

        args.Cancel();
        // Only the server starts flights, so the client can't predict this.
        _popup.PopupEntity(Loc.GetString(reason), ent, ent);
    }

    private void OnEquip(Entity<WGWingedFlyerComponent> ent, ref DidEquipEvent args)
    {
        if (args.Slot == SuitSlot && _tags.HasTag(args.Equipment, HardsuitTag))
            Land(ent);
    }

    /// <summary>Removing the flight components alone would leave the body weightless.</summary>
    private void OnShutdown(Entity<WGWingedFlyerComponent> ent, ref ComponentShutdown args)
    {
        if (!TerminatingOrDeleted(ent))
            Land(ent);
    }

    /// <summary>Ends the flight, and drops the flyer.</summary>
    private void Land(EntityUid uid)
    {
        // The client has no flight system; the server tells it that they landed.
        if (_net.IsClient)
            return;

        // The flight system is abstract here, so it can't be a dependency.
        EntityManager.System<CESharedZFlightSystem>().DeactivateFlight(uid);
    }

    /// <summary>Whether something in the suit slot holds the wings down.</summary>
    public bool InHardsuit(EntityUid uid)
    {
        return _inventory.TryGetSlotEntity(uid, SuitSlot, out var suit) && _tags.HasTag(suit.Value, HardsuitTag);
    }

    /// <summary>Notes whether a custom body has a wing left, and lands it when it hasn't.</summary>
    public void SetWingless(Entity<WGWingedFlyerComponent> ent, bool wingless)
    {
        if (ent.Comp.Wingless != wingless)
        {
            ent.Comp.Wingless = wingless;
            Dirty(ent);
        }

        if (!HasWings(ent))
            Land(ent);
    }

    private bool HasWings(Entity<WGWingedFlyerComponent> ent)
    {
        if (!ent.Comp.NeedsWings)
            return true;

        if (!TryComp<HumanoidAppearanceComponent>(ent, out var humanoid))
            return false;

        return humanoid.BodyRig != null
            ? !ent.Comp.Wingless
            : InnateOrganRules.HasWings(humanoid.MarkingSet.Markings.Values.SelectMany(list => list).Select(marking => marking.MarkingId), _proto);
    }
}
