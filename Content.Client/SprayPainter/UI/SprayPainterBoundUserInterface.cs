using Content.Client._WG.SprayPainting; // WOLFGATE(SprayPainting)
using Content.Shared._WG.SprayPainting; // WOLFGATE(SprayPainting)
using Content.Shared._WG.SprayPainting.Components; // WOLFGATE(SprayPainting)
using Content.Shared.SprayPainter;
using Content.Shared.SprayPainter.Components;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client.SprayPainter.UI;

public sealed class SprayPainterBoundUserInterface : BoundUserInterface
{
    [ViewVariables]
    private SprayPainterWindow? _window;

    public SprayPainterBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey)
    {
    }

    protected override void Open()
    {
        base.Open();

        _window = this.CreateWindow<SprayPainterWindow>();

        // WOLFGATE(SprayPainting) START: tabbed grids use direct style and colour callbacks
        _window.OnStylePicked = OnStylePicked;
        _window.OnColorPicked = OnColorPicked;
        // WOLFGATE END

        if (EntMan.TryGetComponent(Owner, out SprayPainterComponent? comp))
        {
            _window.Populate(EntMan.System<SprayPainterSystem>().Entries, comp.Index, comp.PickedColor, comp.ColorPalette);
        }

        // WOLFGATE(SprayPainting) START: decal pattern, paint colour and removal controls
        if (EntMan.TryGetComponent<SprayPainterExpansionComponent>(Owner, out var expansion))
        {
            _window.OnDecalPicked = OnDecalPicked;
            _window.OnPaintColorChanged = OnPaintColorChanged;
            _window.OnRemovePaintToggled = OnRemovePaintToggled;
            _window.OnAllowDuplicateDecalsToggled = OnAllowDuplicateDecalsToggled;

            _window.PopulateDecals(
                EntMan.System<SprayPaintingClientSystem>().DecalEntries,
                expansion.PickedDecal,
                expansion.PaintColor,
                expansion.RemovePaint,
                expansion.AllowDuplicateDecals);
        }
        // WOLFGATE END
    }

    // WOLFGATE(SprayPainting) START: tabbed grids send style and colour selections directly
    private void OnStylePicked(int index)
    {
        SendMessage(new SprayPainterSpritePickedMessage(index));
    }

    private void OnColorPicked(string? key)
    {
        SendMessage(new SprayPainterColorPickedMessage(key));
    }
    // WOLFGATE END

    // WOLFGATE(SprayPainting) START: decal pattern, paint colour and removal controls
    private void OnDecalPicked(string? id)
    {
        SendMessage(new SprayPainterDecalPickedMessage(id));
    }

    private void OnPaintColorChanged(Color color)
    {
        SendMessage(new SprayPainterPaintColorMessage(color));
    }

    private void OnRemovePaintToggled(bool remove)
    {
        SendMessage(new SprayPainterRemovePaintMessage(remove));
    }

    private void OnAllowDuplicateDecalsToggled(bool allow)
    {
        SendMessage(new SprayPainterAllowDuplicateDecalsMessage(allow));
    }
    // WOLFGATE END
}
