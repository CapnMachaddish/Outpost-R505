using System.Collections.Generic;
using Content.Shared._Lua.AmmoLoader;
using Robust.Client.UserInterface;
using Robust.Shared.Prototypes;
using Key = Robust.Client.Input.Keyboard.Key;

namespace Content.Client._Lua.AmmoLoader.UI;

/// <summary>
/// The order of the stored ammunition, the part-used tiles, and live updates that wait while the mouse is held on the
/// window.
/// </summary>
public sealed partial class AmmoLoaderWindow
{
    private enum StorageOrder : byte
    {
        Name,
        MostRounds,
        FewestRounds,
    }

    private static readonly Color PartUsedColor = Color.FromHex("#e3c27e");

    /// <summary>The last order picked in any window, which the next one opens in.</summary>
    private static StorageOrder _lastStorageOrder = StorageOrder.Name;

    /// <summary>The order this window shows, the same as its drop-down.</summary>
    private StorageOrder _storageOrder = _lastStorageOrder;

    private readonly bool[] _quickPartUsed = new bool[QuickUnloadSlotCount];
    private bool _selectedPartUsed;
    private bool _dragFromPartUsed;

    /// <summary>The state on show, and one that came while the mouse was held.</summary>
    private AmmoLoaderBoundUserInterfaceState? _shownState;
    private AmmoLoaderBoundUserInterfaceState? _heldState;

    private void InitSort()
    {
        StorageSort.AddItem(Loc.GetString("wg-ammo-loader-sort-name"), (int) StorageOrder.Name);
        StorageSort.AddItem(Loc.GetString("wg-ammo-loader-sort-most"), (int) StorageOrder.MostRounds);
        StorageSort.AddItem(Loc.GetString("wg-ammo-loader-sort-fewest"), (int) StorageOrder.FewestRounds);
        StorageSort.SelectId((int) _storageOrder);
        StorageSort.OnItemSelected += args =>
        {
            StorageSort.SelectId(args.Id);
            _storageOrder = (StorageOrder) args.Id;
            _lastStorageOrder = _storageOrder;
            if ((_heldState ?? _shownState) is not { } state)
                return;

            _shownState = null;
            UpdateState(state);
        };
    }

    /// <summary>
    /// Orders the tiles as picked: a type by its full and part-used rounds together, its part-used tile right after the
    /// full one, and empty containers last.
    /// </summary>
    private void SortGroups()
    {
        var rounds = new Dictionary<string, int>();
        foreach (var group in _groups)
        {
            if (!group.IsEmpty)
                rounds[group.PrototypeId.Id] = rounds.GetValueOrDefault(group.PrototypeId.Id) + group.Count;
        }

        _groups.Sort((a, b) =>
        {
            if (a.IsEmpty != b.IsEmpty)
                return a.IsEmpty ? 1 : -1;

            if (!a.IsEmpty && _storageOrder != StorageOrder.Name)
            {
                var byRounds = rounds[a.PrototypeId.Id].CompareTo(rounds[b.PrototypeId.Id]);
                if (byRounds != 0)
                    return _storageOrder == StorageOrder.MostRounds ? -byRounds : byRounds;
            }

            var byName = string.Compare(TileName(a.PrototypeId), TileName(b.PrototypeId), StringComparison.CurrentCultureIgnoreCase);
            if (byName != 0)
                return byName;

            var byId = string.CompareOrdinal(a.PrototypeId.Id, b.PrototypeId.Id);
            return byId != 0 ? byId : a.IsPartUsed.CompareTo(b.IsPartUsed);
        });
    }

    private string TileName(EntProtoId id)
    {
        return GetStorageSlotName(id, _prototypes.TryIndex(id, out var proto) ? proto.Name : id.Id);
    }

    /// <summary>
    /// Whether to leave the tiles as they are: the state is the one on show, or it has to wait because redrawing them
    /// would drop the drag or the button press under the mouse.
    /// </summary>
    private bool HoldState(AmmoLoaderBoundUserInterfaceState state)
    {
        if (MouseHeldHere())
        {
            _heldState = state;
            return true;
        }

        _heldState = null;
        if (state.Equals(_shownState))
            return true;

        _shownState = state;
        return false;
    }

    private void ApplyHeldState()
    {
        if (_heldState is { } state && !MouseHeldHere())
            UpdateState(state);
    }

    private bool MouseHeldHere()
    {
        if (_dragMouseHeld)
            return true;

        if (!_input.IsKeyDown(Key.MouseLeft))
            return false;

        for (var control = UserInterfaceManager.ControlFocused; control != null; control = control.Parent)
        {
            if (control == this)
                return true;
        }

        return false;
    }
}
