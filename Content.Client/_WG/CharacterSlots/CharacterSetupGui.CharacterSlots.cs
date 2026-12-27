using System.Linq;
using Content.Shared._WG.CharacterSlots;
using Content.Shared.Preferences;

namespace Content.Client.Lobby.UI;

// The player's own order of the character list, and copying a character; see Content.Client/_WG/CharacterSlots.
public sealed partial class CharacterSetupGui
{
    /// <summary>Raised with the slot of a character to copy to a new slot.</summary>
    public event Action<int>? WgDuplicateCharacter;

    private void WgInitializeSlots()
    {
        WgSortButton.OnPressed += _ =>
        {
            if (!_preferencesManager.ServerDataLoaded)
                return;

            WgSaveOrder(_preferencesManager.Preferences!.Characters
                .OrderBy(entry => entry.Value.Name, StringComparer.CurrentCultureIgnoreCase)
                .ThenBy(entry => entry.Key)
                .Select(entry => entry.Key)
                .ToList());
            ReloadCharacterPickers();
        };
    }

    /// <summary>The characters in the player's own order.</summary>
    private IEnumerable<KeyValuePair<int, ICharacterProfile>> WgOrdered(IReadOnlyDictionary<int, ICharacterProfile> characters)
    {
        var saved = WGCharacterOrder.Parse(_cfg.GetCVar(WGCharacterSlotsCVars.Order));
        var order = WGCharacterOrder.Complete(characters.Keys, saved);

        // Every slot on show is saved, so a character made later in a freed slot is the one the order doesn't know.
        if (order.Count != saved.Count)
            WgStoreOrder(order);

        return WGCharacterOrder.Sort(characters.Keys, order)
            .Select(slot => new KeyValuePair<int, ICharacterProfile>(slot, characters[slot]));
    }

    /// <summary>Adds the grip and the copy button to a character's row.</summary>
    private void WgAddSlotControls(CharacterPickerButton row, int slot)
    {
        var full = _preferencesManager.Preferences!.Characters.Count >= _preferencesManager.Settings!.MaxCharacterSlots;
        row.WgAddSlotControls(slot, full);
        row.WgDuplicatePressed += () => WgDuplicateCharacter?.Invoke(slot);
        row.WgDragged += y => WgMoveRow(row, y);
        row.WgDropped += () => WgSaveOrder(WgRows().Select(shown => shown.WgSlot).ToList());

        // A character made in this slot later starts at the end of the list, not in the deleted one's place.
        row.OnDeletePressed += () =>
        {
            var order = WGCharacterOrder.Parse(_cfg.GetCVar(WGCharacterSlotsCVars.Order));
            if (order.Remove(slot))
                WgStoreOrder(order);
        };
    }

    private List<CharacterPickerButton> WgRows()
    {
        return Characters.Children.OfType<CharacterPickerButton>().ToList();
    }

    /// <summary>Puts a dragged row after every row whose middle is above the mouse.</summary>
    private void WgMoveRow(CharacterPickerButton row, float mouseY)
    {
        var rows = WgRows();
        var place = rows.Count(other => other != row && other.GlobalPosition.Y + other.Size.Y / 2f < mouseY);
        if (place != rows.IndexOf(row))
        {
            row.SetPositionInParent(place);
            // The engine doesn't lay the list out again when only the order of its rows changes.
            Characters.InvalidateArrange();
        }
    }

    private void WgSaveOrder(List<int> shown)
    {
        WgStoreOrder(WGCharacterOrder.Replace(WGCharacterOrder.Parse(_cfg.GetCVar(WGCharacterSlotsCVars.Order)), shown));
    }

    private void WgStoreOrder(List<int> order)
    {
        _cfg.SetCVar(WGCharacterSlotsCVars.Order, WGCharacterOrder.Format(order));
        _cfg.SaveToFile();
    }
}
