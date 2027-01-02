using Content.Client.Popups;
using Content.Client.UserInterface.Controls;
using Content.Shared._WG.Crossing;
using Robust.Client;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.Crossing;

/// <summary>Has the launcher start the game again at the other server. Where it can't, a window says where to go.</summary>
public sealed partial class WGCrossingClientSystem : EntitySystem
{
    [Dependency] private IClipboardManager _clipboard = default!;
    [Dependency] private IGameController _controller = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<WGCrossingGoEvent>(OnGo);
    }

    private void OnGo(WGCrossingGoEvent args)
    {
        if (!_controller.LaunchState.FromLauncher)
        {
            Show(args.Address);
            return;
        }

        try
        {
            _controller.Redial(args.Address, Loc.GetString("wg-crossing-redial"));
        }
        catch (Exception e)
        {
            // An old launcher can't.
            Log.Warning($"Could not go on at {args.Address}: {e.Message}");
            Show(args.Address);
        }
    }

    private void Show(string address)
    {
        var copy = new Button { Text = Loc.GetString("wg-crossing-copy"), HorizontalAlignment = Control.HAlignment.Center, Margin = new Thickness(0, 8, 0, 0) };
        copy.OnPressed += _ => _clipboard.SetText(address);
        var window = new FancyWindow { Title = Loc.GetString("wg-crossing-title"), MinWidth = 380 };
        window.ContentsContainer.AddChild(new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            Margin = new Thickness(10),
            Children =
            {
                new Label { Text = Loc.GetString("wg-crossing-by-hand") },
                new Label { Text = address, HorizontalAlignment = Control.HAlignment.Center, Margin = new Thickness(0, 8, 0, 0) },
                copy,
            },
        });
        window.OpenCentered();
    }
}
