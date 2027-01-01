using Content.Shared._WG.BodyRig;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.CharacterStudio.UI;

/// <summary>The side of garments a limb wears in a facing, for one garment or for all of them.</summary>
public sealed class StudioClothSides : BoxContainer
{
    private const int All = -1;
    private const int RightAngle = 90;

    public readonly OptionButton Garment = new();
    public readonly OptionButton From = new();
    public readonly OptionButton Turn = new();
    public readonly CheckBox Dark = new();

    /// <summary>Raised with an edit of the sides, once something is picked.</summary>
    public event Action<Action<BodyRigClothSides>>? Edited;

    /// <summary>Raised once another garment is picked to work on, which changes nothing by itself.</summary>
    public event Action? Picked;

    private readonly bool _frame;
    private int _facing;

    /// <param name="frame">Whether this is for a frame, where the limb may wear what it does standing.</param>
    /// <param name="field">Makes a row of a control with a name in front.</param>
    public StudioClothSides(bool frame, Func<string, Robust.Client.UserInterface.Control, Robust.Client.UserInterface.Control> field)
    {
        _frame = frame;
        Orientation = LayoutOrientation.Vertical;
        SeparationOverride = 4;

        // An id can't be negative.
        Garment.AddItem(Loc.GetString("wg-character-studio-cloth-all"), All + 1);
        for (var s = 0; s < BodyRigRules.WarpedSlots.Length; s++)
        {
            Garment.AddItem(Loc.GetString($"wg-character-studio-slot-{BodyRigRules.WarpedSlots[s].ToLowerInvariant()}"), s + 1);
        }

        Garment.ToolTip = Loc.GetString("wg-character-studio-cloth-garment-tooltip");
        From.AddItem(Loc.GetString(frame ? "wg-character-studio-cloth-standing" : "wg-character-studio-anchor-view-own"), 0);
        foreach (var view in new[] { "south", "north", "east", "west" })
        {
            From.AddItem(Loc.GetString($"wg-character-studio-anchor-view-{view}"), From.ItemCount);
        }

        From.ToolTip = Loc.GetString("wg-character-studio-cloth-from-tooltip");
        for (var quarters = 0; quarters < 4; quarters++)
        {
            Turn.AddItem(Loc.GetString("wg-character-studio-cloth-turn-value", ("degrees", quarters * RightAngle)), quarters);
        }

        Turn.ToolTip = Loc.GetString("wg-character-studio-cloth-turn-tooltip");
        AddChild(field("wg-character-studio-cloth-garment", Garment));
        AddChild(field("wg-character-studio-cloth-from", From));
        AddChild(field("wg-character-studio-cloth-turn", Turn));
        Dark.Text = Loc.GetString("wg-character-studio-cloth-dark");
        Dark.ToolTip = Loc.GetString("wg-character-studio-cloth-dark-tooltip");
        AddChild(Dark);

        Garment.OnItemSelected += args =>
        {
            Garment.SelectId(args.Id);
            Picked?.Invoke();
        };
        From.OnItemSelected += args => Edit((cloth, slot) => cloth.Set(slot, _facing, args.Id, _frame && args.Id == 0 ? 0 : cloth.Turn[At(slot)]));
        Dark.OnToggled += args => Edit((cloth, slot) => cloth.Dark[At(slot)] = args.Pressed);
        Turn.OnItemSelected += args => Edit((cloth, slot) => cloth.Set(slot, _facing, cloth.From[At(slot)], args.Id));
    }

    /// <summary>The garment worked on, or -1 for all of them.</summary>
    public int Slot
    {
        get => Garment.SelectedId - 1;
        set => Garment.SelectId(value + 1);
    }

    /// <summary>Shows what a limb wears.</summary>
    public void Fill(BodyRigClothSides? cloth, int facing)
    {
        _facing = facing;
        var at = At(Math.Max(Slot, 0));
        From.SelectId(cloth?.From[at] ?? 0);
        Turn.SelectId(cloth?.Turn[at] ?? 0);
        Dark.Pressed = cloth?.Dark[at] == true;
        // Turned cloth of no side says nothing in a frame.
        Turn.Disabled = Dark.Disabled = _frame && From.SelectedId == 0;
    }

    private int At(int slot)
    {
        return BodyRigClothSides.Index(slot, _facing);
    }

    private void Edit(Action<BodyRigClothSides, int> edit)
    {
        Edited?.Invoke(cloth =>
        {
            for (var s = 0; s < BodyRigRules.WarpedSlots.Length; s++)
            {
                if (Slot == All || Slot == s)
                    edit(cloth, s);
            }
        });
    }
}
