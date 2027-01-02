using System.Numerics;
using Content.Client.Eui;
using Content.Shared._WG.Crossing;
using Content.Shared.Eui;
using JetBrains.Annotations;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;

namespace Content.Client._WG.Crossing;

/// <summary>Asks whether to leave for the other server.</summary>
[UsedImplicitly]
public sealed class WGCrossingAskEui : BaseEui
{
    private readonly DefaultWindow _window = new() { MinSize = new Vector2(380, 0), Resizable = false };
    private bool _answered;

    public WGCrossingAskEui()
    {
        _window.OnClose += () => Answer(false);
    }

    public override void HandleState(EuiStateBase state)
    {
        if (state is not WGCrossingAskEuiState away || _answered)
            return;

        _window.Title = away.Title;
        var text = new RichTextLabel { MaxWidth = 360 };
        text.SetMessage(away.Text);
        var leave = new Button { Text = away.Leave, HorizontalExpand = true };
        leave.OnPressed += _ => Answer(true);
        var stay = new Button { Text = Loc.GetString("wg-crossing-stay"), HorizontalExpand = true };
        stay.OnPressed += _ => Answer(false);
        _window.Contents.RemoveAllChildren();
        _window.Contents.AddChild(new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 8,
            Margin = new Thickness(6, 4, 6, 6),
            Children = { text, new BoxContainer { SeparationOverride = 6, Children = { leave, stay } } },
        });
        _window.OpenCentered();
        IoCManager.Resolve<IClyde>().RequestWindowAttention();
    }

    public override void Closed()
    {
        base.Closed();
        _answered = true;
        _window.Close();
    }

    private void Answer(bool leave)
    {
        if (_answered)
            return;

        _answered = true;
        SendMessage(new WGCrossingAskMessage(leave));
        _window.Close();
    }
}
