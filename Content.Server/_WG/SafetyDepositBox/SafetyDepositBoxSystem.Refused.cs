using System.Linq;
using Content.Server.Stack;
using Content.Shared._WG.SafetyDepositBox;
using Content.Shared._WG.SafetyDepositBox.Components;
using Content.Shared.Database;
using Content.Shared.Storage;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;

namespace Content.Server._WG.SafetyDepositBox;

// Wolfgate's handling of stored items a box no longer takes, kept out of the upstream file.
public sealed partial class SafetyDepositBoxSystem
{
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SafetyDepositAllowListSystem _allowList = default!;
    [Dependency] private StackSystem _stack = default!;

    /// <summary>
    /// Takes out anything the box refuses or has no room left for under its limits, however deep, such as an ID in a
    /// bag or a cell in a device's slot, splits off what of a stack goes over a limit, and hands it back. Names what came
    /// out in <paramref name="handedBack"/>. Returns something that is still in the box after that, or null.
    /// </summary>
    private EntityUid? EjectNestedRefused(EntityUid player, EntityUid boxEntity, StorageComponent storage, List<string> handedBack)
    {
        TryComp<SafetyDepositAllowListComponent>(boxEntity, out var allowList);
        var refused = new List<EntityUid>();
        var over = new Dictionary<EntityUid, int>();
        _allowList.FindRefused((boxEntity, storage, allowList), refused, over);

        var coordinates = _transform.GetMoverCoordinates(player);
        foreach (var item in refused)
        {
            TakeOut(item, coordinates);
            handedBack.Add(Name(item));
            HandBack(player, boxEntity, item);
        }

        foreach (var (stack, amount) in over)
        {
            if (_stack.Split(stack, amount, Transform(player).Coordinates) is not { } split)
                continue;

            handedBack.Add(Name(split));
            HandBack(player, boxEntity, split);
        }

        if (refused.Count + over.Count == 0)
            return null;

        refused.Clear();
        over.Clear();
        _allowList.FindRefused((boxEntity, storage, allowList), refused, over);
        return refused.Concat(over.Keys).Select(uid => (EntityUid?) uid).FirstOrDefault();
    }

    /// <summary>
    /// Takes an item out of whatever holds it and puts it straight at the coordinates. A plain removal moves it to the next
    /// container out that takes it, which may be in the box as well.
    /// </summary>
    private void TakeOut(EntityUid item, EntityCoordinates coordinates)
    {
        if (_container.TryGetContainingContainer(item, out var holder))
            _container.Remove(item, holder, force: true, destination: coordinates);
    }

    /// <summary>
    /// Takes what the box refuses out of an item loaded for a withdrawal, however deep, and keeps it out of reach with the
    /// other loaded items until the withdrawal is through.
    /// </summary>
    private void TakeOutRefusedInside(Entity<StorageComponent> box, EntityUid item, List<EntityUid> refused)
    {
        var inside = new List<EntityUid>();
        _allowList.FindRefusedInside((box.Owner, box.Comp, CompOrNull<SafetyDepositAllowListComponent>(box)), item, inside);
        foreach (var nested in inside)
        {
            TakeOut(nested, Transform(box).Coordinates);
            _transform.DetachEntity(nested, Transform(nested));
            EnsureComp<SafetyDepositStoredComponent>(nested);
            refused.Add(nested);
        }
    }

    private void HandBack(EntityUid player, EntityUid boxEntity, EntityUid item)
    {
        if (!_placeholders.WgTryPickup(player, item))
            _hands.PickupOrDrop(player, item);

        _adminLogger.Add(LogType.Action, LogImpact.Low,
            $"{ToPrettyString(player):actor} got {ToPrettyString(item):entity} back from safety deposit box {ToPrettyString(boxEntity)}");
    }

    /// <summary>
    /// Puts a withdrawn item its box refuses down at the box, so it isn't lost.
    /// </summary>
    private void DropRefusedItem(EntityUid player, Guid boxId, EntityUid boxEntity, EntityUid itemEntity)
    {
        _transform.DropNextTo(itemEntity, boxEntity);

        // Saved inside the box, it loads with collision off; wake it as leaving a container does.
        if (TryComp<PhysicsComponent>(itemEntity, out var body))
            _physics.WakeBody(itemEntity, body: body);

        _adminLogger.Add(LogType.Action, LogImpact.Medium,
            $"{ToPrettyString(player):actor} got {ToPrettyString(itemEntity):entity} back beside safety deposit box {boxId}, which no longer accepts it");
    }

    /// <summary>
    /// The popup for a finished deposit, which names what was handed back. One popup, as two at once are drawn over each
    /// other and neither can be read.
    /// </summary>
    private string DepositPopup(List<string> handedBack)
    {
        return handedBack.Count == 0
            ? Loc.GetString("safety-deposit-console-deposit-success")
            : Loc.GetString("safety-deposit-console-deposit-nested-refused", ("count", handedBack.Count), ("items", Listed(handedBack)));
    }

    /// <summary>A few names for a popup, each once, with dots for the rest.</summary>
    private static string Listed(IEnumerable<string> names)
    {
        const int most = 4;
        var distinct = names.Distinct().ToList();
        var listed = string.Join(", ", distinct.Take(most));
        return distinct.Count > most ? $"{listed}, ..." : listed;
    }

    /// <summary>
    /// The popup for a finished withdrawal, which names the items left at the box and says how many stayed stored.
    /// </summary>
    private string WithdrawPopup(List<EntityUid> refused, int failed)
    {
        var text = refused.Count == 0
            ? Loc.GetString("safety-deposit-console-withdraw-success")
            : Loc.GetString("safety-deposit-console-withdraw-refused", ("count", refused.Count), ("items", Listed(refused.Select(uid => Name(uid)))));

        return failed == 0
            ? text
            : $"{text} {Loc.GetString("safety-deposit-console-withdraw-failed", ("count", failed))}";
    }
}
