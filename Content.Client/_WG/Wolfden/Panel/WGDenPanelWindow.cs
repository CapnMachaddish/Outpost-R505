using System.Numerics;
using Content.Client._WG.PlayerPanel;
using Content.Shared._WG.Wolfden.Panel;
using Content.Shared.Eui;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;

namespace Content.Client._WG.Wolfden.Panel;

/// <summary>
/// The Wolfden panel, laid out as Shipmaster is: a list on the left, what is open in it on the right, the result of the last
/// action under both, and big buttons for the pages along the bottom.
/// </summary>
public sealed class WGDenPanelWindow : DefaultWindow
{
    private readonly WGDenPanelDesk _desk;
    private readonly Label _off = WGPlayerPanelParts.Label(Loc.GetString("wg-den-panel-loading"), WGPanelStyle.Muted);
    private readonly BoxContainer _pages = WGPlayerPanelParts.Stack(0);
    private readonly WGPanelIcon _resultIcon = new(null);
    private readonly RichTextLabel _result = WGPlayerPanelParts.Rich(string.Empty);
    private readonly Dictionary<WGDenPanelPage, Button> _buttons = new();

    /// <summary>Raised with a message for the server.</summary>
    public event Action<EuiMessageBase>? OnMessage;

    public readonly WGDenZonesPage Zones;
    public readonly WGDenPeoplePage People;
    public readonly WGDenServerPage Server;

    public WGDenPanelPage Page { get; private set; }

    /// <summary>What stands in the result line, for tests.</summary>
    public string Result { get; private set; } = string.Empty;

    /// <summary>Whether the window only says that there is no Wolfden here.</summary>
    public bool IsOff => _off.Visible;

    public WGDenPanelWindow()
    {
        Title = Loc.GetString("wg-den-panel-title");
        MinSize = new Vector2(940, 540);
        SetSize = new Vector2(1120, 720);
        _desk = new WGDenPanelDesk(this);
        _desk.OnMessage += message => OnMessage?.Invoke(message);
        _desk.OnZone += zone =>
        {
            Turn(WGDenPanelPage.Zones);
            Zones!.Pick(zone);
        };
        Zones = new WGDenZonesPage(_desk);
        People = new WGDenPeoplePage(_desk);
        Server = new WGDenServerPage(_desk);

        _pages.VerticalExpand = true;
        _pages.Visible = false;
        _pages.AddChild(Zones);
        _pages.AddChild(People);
        _pages.AddChild(Server);
        _off.HorizontalAlignment = HAlignment.Center;
        _off.VerticalExpand = true;

        var bar = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, SeparationOverride = 2, Margin = new Thickness(4) };
        foreach (var page in Enum.GetValues<WGDenPanelPage>())
        {
            var button = new Button
            {
                Text = Loc.GetString($"wg-den-panel-page-{page.ToString().ToLowerInvariant()}"),
                ToggleMode = true,
                HorizontalExpand = true,
                MinHeight = 38,
                StyleClasses = { "ButtonBig", page == WGDenPanelPage.Zones ? "OpenRight" : page == WGDenPanelPage.Server ? "OpenLeft" : "OpenBoth" },
            };
            button.OnPressed += _ => Turn(page);
            _buttons[page] = button;
            bar.AddChild(button);
        }

        var well = new PanelContainer { StyleClasses = { WGPanelStyle.Frame } };
        well.AddChild(bar);
        var result = new WGPanelTextRow(6, _result, _resultIcon, _result) { MinHeight = WGPlayerPanelSizes.Line, Margin = new Thickness(8, 2) };
        var root = WGPlayerPanelParts.Stack(4);
        root.VerticalExpand = true;
        root.AddChild(_off);
        root.AddChild(_pages);
        root.AddChild(WGPlayerPanelParts.Divider(WGPanelStyle.Edge, true));
        root.AddChild(result);
        root.AddChild(well);

        // The skins' window lets the world through, which a page full of text can't have behind it.
        var ground = new PanelContainer { StyleClasses = { WGPanelStyle.Ground }, VerticalExpand = true, HorizontalExpand = true };
        ground.AddChild(root);
        Contents.AddChild(ground);
        Open(WGDenPanelPage.Zones);
    }

    /// <summary>Shows a page and has the server send what is on it.</summary>
    public void Turn(WGDenPanelPage page)
    {
        Open(page);
        OnMessage?.Invoke(new WGDenPanelPageMessage(page));
    }

    private void Open(WGDenPanelPage page)
    {
        Page = page;
        Zones.Visible = page == WGDenPanelPage.Zones;
        People.Visible = page == WGDenPanelPage.People;
        Server.Visible = page == WGDenPanelPage.Server;
        foreach (var (one, button) in _buttons)
        {
            button.Pressed = one == page;
        }
    }

    /// <summary>Takes something the server has sent.</summary>
    public void Take(EuiMessageBase message)
    {
        switch (message)
        {
            case WGDenPanelSetupMessage setup:
                _desk.SetUp(setup);
                _pages.Visible = setup.Enabled;
                _off.Visible = !setup.Enabled;
                _off.Text = Loc.GetString("wg-den-panel-off");
                break;
            case WGDenPanelShowMessage show:
                Open(show.Page);
                MoveToFront();
                break;
            case WGDenPanelZonesMessage zones:
                Zones.Take(zones);
                break;
            case WGDenPanelZoneMessage zone:
                Zones.Take(zone.Zone);
                break;
            case WGDenPanelFilesMessage files:
                Zones.Danger.ShowFiles(files);
                break;
            case WGDenPanelPlanMessage plan:
                Zones.Land.ShowPlan(plan);
                break;
            case WGDenPanelPeopleMessage people:
                People.Take(people);
                break;
            case WGDenPanelLoadMessage load:
                Server.Take(load.Load);
                break;
            case WGDenPanelServerMessage server:
                Server.Take(server.Server);
                break;
            case WGDenPanelResultMessage result:
                Result = result.Text;
                _resultIcon.Set(result.Done ? "check" : "triangle-exclamation", result.Done ? WGPanelStyle.Good : WGPanelStyle.Danger);
                WGPlayerPanelParts.SetRich(_result, result.Text);
                break;
        }

        _desk.Regate();
    }
}
