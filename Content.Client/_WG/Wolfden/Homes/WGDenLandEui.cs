using System.Numerics;
using Content.Client.Eui;
using Content.Shared._WG.Wolfden.Homes;
using Content.Shared.Eui;
using JetBrains.Annotations;
using Robust.Client.Graphics;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;

namespace Content.Client._WG.Wolfden.Homes;

/// <summary>Lets somebody choose what the land around their home is to be like.</summary>
[UsedImplicitly]
public sealed class WGDenLandEui : BaseEui
{
    private readonly DefaultWindow _window = new() { Title = Loc.GetString("wg-den-land-title"), MinSize = new Vector2(360, 0), Resizable = false };
    private bool _answered;

    public WGDenLandEui()
    {
        _window.OnClose += () => Answer(null);
    }

    public override void HandleState(EuiStateBase state)
    {
        if (state is not WGDenLandEuiState land || _answered)
            return;

        var rows = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, SeparationOverride = 6, Margin = new Thickness(6, 4, 6, 6) };
        rows.AddChild(new Label { Text = Loc.GetString("wg-den-land-text") });
        var grid = new GridContainer { Columns = 2 };
        foreach (var (id, name) in land.Shapes)
        {
            var button = new Button { Text = Loc.GetString(name), HorizontalExpand = true };
            button.OnPressed += _ => Answer(id);
            grid.AddChild(button);
        }

        rows.AddChild(grid);
        var chance = new Button { Text = Loc.GetString("wg-den-land-chance") };
        chance.OnPressed += _ => Answer(null);
        rows.AddChild(chance);
        _window.Contents.RemoveAllChildren();
        _window.Contents.AddChild(rows);
        _window.OpenCentered();
        IoCManager.Resolve<IClyde>().RequestWindowAttention();
    }

    public override void Closed()
    {
        base.Closed();
        _answered = true;
        _window.Close();
    }

    private void Answer(string? shape)
    {
        if (_answered)
            return;

        _answered = true;
        SendMessage(new WGDenLandMessage(shape));
        _window.Close();
    }
}
