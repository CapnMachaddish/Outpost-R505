using System.Numerics;
using Content.Client._WG.FontAwesome;
using Content.Client._WG.Stylesheets;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Timing;

namespace Content.Client._WG.CharacterStudio.UI;

/// <summary>A button that opens a small panel of controls under it, or above it where there is no room.</summary>
public sealed partial class StudioMenu : Button
{
    private const float Gap = 2;

    [Dependency] private IGameTiming _timing = default!;

    private readonly Popup _popup = new();
    private readonly PanelContainer _card = new() { StyleClasses = { StyleWolfgate.StyleClassCreatorCard } };
    private uint _closedFrame;
    private bool _closing;

    /// <summary>What is in the menu, from the top.</summary>
    public readonly BoxContainer Items = new() { Orientation = BoxContainer.LayoutOrientation.Vertical, SeparationOverride = 4 };

    /// <param name="text">What it says, or nothing for one that is only an arrow.</param>
    public StudioMenu(string text)
    {
        IoCManager.InjectDependencies(this);
        var row = new BoxContainer { SeparationOverride = 6, HorizontalAlignment = HAlignment.Center };
        if (text.Length > 0)
            row.AddChild(new Label { Text = text });

        row.AddChild(WGFontAwesome.Label("chevron-down", 9));
        AddChild(row);
        _popup.AddChild(new PanelContainer { StyleClasses = { StyleWolfgate.StyleClassCreatorBackdrop } });
        _popup.AddChild(_card);
        _card.AddChild(Items);
        _popup.OnPopupHide += () =>
        {
            _closedFrame = _timing.CurFrame;
            _popup.Orphan();
        };
        // Pressing the button while the menu is open closes it, as any click beside it does, and shouldn't open it again.
        OnButtonDown += _ => _closing = _timing.CurFrame == _closedFrame;
        OnPressed += _ =>
        {
            if (!_closing)
                Open();
        };
    }

    public bool IsOpen => _popup.Visible;

    public void Open()
    {
        if (Root is not { } root || _popup.Visible)
            return;

        root.ModalRoot.AddChild(_popup);
        // The popup itself has no size while it is hidden.
        _card.Measure(root.Size);
        // Lined up with the button's right side here where the screen ends, as the container forgets that once it opens the
        // menu upward.
        var width = _card.DesiredSize.X;
        var left = GlobalPosition.X + width > root.Size.X ? MathF.Max(0, GlobalPosition.X + Size.X - width) : GlobalPosition.X;
        _popup.Open(
            UIBox2.FromDimensions(new Vector2(left, GlobalPosition.Y + Size.Y + Gap), Vector2.One),
            altPosUp: new Vector2(left, GlobalPosition.Y - Gap));
    }

    public void Close()
    {
        _popup.Close();
    }

    /// <summary>Has a button in the menu close it once it is pressed.</summary>
    public T ClosedBy<T>(T button) where T : BaseButton
    {
        button.OnPressed += _ => Close();
        return button;
    }

    protected override void ExitedTree()
    {
        base.ExitedTree();
        Close();
    }
}