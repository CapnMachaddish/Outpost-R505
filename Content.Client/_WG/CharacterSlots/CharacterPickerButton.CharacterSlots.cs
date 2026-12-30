using Content.Client._WG.CharacterSlots;
using Content.Client._WG.FontAwesome;
using Robust.Client.UserInterface.Controls;

namespace Content.Client.Lobby.UI;

// The grip and the copy button of a row in the character list; see Content.Client/_WG/CharacterSlots.
public sealed partial class CharacterPickerButton
{
    /// <summary>The slot of the row's character.</summary>
    public int WgSlot { get; private set; }

    /// <summary>The copy button was pressed.</summary>
    public event Action? WgDuplicatePressed;

    /// <summary>The row is dragged by its grip; carries the mouse's height on the screen, in UI units.</summary>
    public event Action<float>? WgDragged;

    /// <summary>The grip was let go.</summary>
    public event Action? WgDropped;

    /// <summary>Adds the grip and the copy button, which is off when there is <paramref name="full"/> no free slot.</summary>
    public void WgAddSlotControls(int slot, bool full)
    {
        WgSlot = slot;

        var grip = new WGCharacterGrip();
        grip.Dragged += y => WgDragged?.Invoke(y);
        grip.Dropped += () => WgDropped?.Invoke();
        InternalHBox.AddChild(grip);
        grip.SetPositionFirst();

        var copy = new Button
        {
            StyleClasses = { "LinkButton" },
            VerticalAlignment = VAlignment.Center,
            Disabled = full,
            ToolTip = Loc.GetString(full ? "wg-character-slots-duplicate-full" : "wg-character-slots-duplicate-tooltip"),
            Children = { WGFontAwesome.Label("copy", 12) },
        };
        copy.OnPressed += _ => WgDuplicatePressed?.Invoke();
        InternalHBox.AddChild(copy);
        copy.SetPositionInParent(DeleteButton.GetPositionInParent());
    }
}
