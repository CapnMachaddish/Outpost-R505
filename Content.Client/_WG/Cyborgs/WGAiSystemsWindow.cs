using System.Numerics;
using Content.Client._WG.FontAwesome;
using Content.Client.UserInterface.Controls;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._WG.Cyborgs;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Timing;

namespace Content.Client._WG.Cyborgs;

/// <summary>
/// Lists the ship's latest alarms, each with a button that moves the AI's view there, and the consoles the AI could click
/// now, each a button that opens it. Below them an AI that owns its ship can rename it, and an AI can leave its core.
/// </summary>
public sealed partial class WGAiSystemsWindow : FancyWindow
{
    [Dependency] private IGameTiming _timing = default!;

    private static readonly Color Dim = Color.FromHex("#9aa4b1");
    private static readonly Color Warn = Color.FromHex("#e0a33a");

    /// <summary>Raised with a message for the server.</summary>
    public event Action<BoundUserInterfaceMessage>? OnSend;

    private readonly BoxContainer _alarms;
    private readonly BoxContainer _consoles;
    private readonly CheckBox _mute;
    private readonly BoxContainer _ship;
    private readonly LineEdit _shipName;

    /// <summary>The ship's name as the server last gave it, so that an update doesn't undo what is being typed.</summary>
    private string? _knownName;

    public WGAiSystemsWindow()
    {
        IoCManager.InjectDependencies(this);
        Title = Loc.GetString("wg-ai-systems-title");
        SetSize = new Vector2(420, 520);
        MinSize = new Vector2(320, 320);

        var root = Column();
        root.Margin = new Thickness(8);
        root.VerticalExpand = true;
        ContentsContainer.AddChild(root);

        var alarmHead = Row();
        alarmHead.AddChild(Heading("wg-ai-systems-alarms"));
        _mute = new CheckBox { Text = Loc.GetString("wg-ai-systems-mute"), ToolTip = Loc.GetString("wg-ai-systems-mute-tooltip") };
        _mute.OnToggled += args => OnSend?.Invoke(new WGAiMuteAlarmsMessage(args.Pressed));
        alarmHead.AddChild(_mute);
        root.AddChild(alarmHead);

        _alarms = Column();
        root.AddChild(_alarms);

        var consoleHead = Row();
        consoleHead.Margin = new Thickness(0, 10, 0, 0);
        consoleHead.AddChild(Heading("wg-ai-systems-consoles"));
        var refresh = new Button { Text = Loc.GetString("wg-ai-systems-refresh") };
        refresh.OnPressed += _ => OnSend?.Invoke(new WGAiRefreshSystemsMessage());
        consoleHead.AddChild(refresh);
        root.AddChild(consoleHead);

        var scroll = new ScrollContainer { VerticalExpand = true, HScrollEnabled = false };
        _consoles = Column();
        scroll.AddChild(_consoles);
        root.AddChild(scroll);

        _ship = Column();
        _ship.Margin = new Thickness(0, 10, 0, 0);
        _ship.AddChild(Heading("wg-ai-systems-ship-name"));
        var naming = Row();
        _shipName = new LineEdit { HorizontalExpand = true, IsValid = text => text.Length <= ShuttleDeedComponent.MaxNameLength };
        _shipName.OnTextEntered += _ => Rename();
        naming.AddChild(_shipName);
        var rename = new Button { Text = Loc.GetString("wg-ai-systems-rename") };
        rename.OnPressed += _ => Rename();
        naming.AddChild(rename);
        _ship.AddChild(naming);
        _ship.Visible = false;
        root.AddChild(_ship);
    }

    private void Rename()
    {
        OnSend?.Invoke(new WGAiRenameShipMessage(_shipName.Text));
    }

    /// <summary>Rebuilds both lists from the server's state.</summary>
    public void UpdateState(WGAiSystemsState state)
    {
        _mute.Pressed = state.Muted;

        _ship.Visible = state.ShipName != null;
        if (state.ShipName != _knownName)
        {
            _knownName = state.ShipName;
            _shipName.Text = state.ShipName ?? string.Empty;
        }

        _alarms.RemoveAllChildren();
        if (state.Alarms.Count == 0)
            _alarms.AddChild(new Label { Text = Loc.GetString("wg-ai-systems-no-alarms"), FontColorOverride = Dim });
        foreach (var alarm in state.Alarms)
        {
            _alarms.AddChild(AlarmRow(alarm));
        }

        _consoles.RemoveAllChildren();
        if (state.Consoles.Count == 0)
            _consoles.AddChild(new Label { Text = Loc.GetString("wg-ai-systems-no-consoles"), FontColorOverride = Dim });
        foreach (var entry in state.Consoles)
        {
            var button = new Button { Text = entry.Name, HorizontalExpand = true, Margin = new Thickness(0, 1) };
            button.OnPressed += _ => OnSend?.Invoke(new WGAiOpenConsoleMessage(entry.Console));
            _consoles.AddChild(button);
        }
    }

    private Control AlarmRow(WGAiAlarmEntry alarm)
    {
        var (icon, text) = alarm.Kind switch
        {
            WGAiAlarmKind.Breach => ("wind", "wg-ai-systems-alarm-breach"),
            WGAiAlarmKind.Fire => ("fire", "wg-ai-systems-alarm-fire"),
            WGAiAlarmKind.Power => ("bolt", "wg-ai-systems-alarm-power"),
            _ => ("user-secret", "wg-ai-systems-alarm-boarding"),
        };

        var row = Row();
        var glyph = WGFontAwesome.Label(icon, 11);
        glyph.FontColorOverride = Warn;
        glyph.MinWidth = 22;
        row.AddChild(glyph);

        var minutes = (int) Math.Max(0, (_timing.CurTime - alarm.At).TotalMinutes);
        row.AddChild(new Label
        {
            Text = Loc.GetString(text, ("count", alarm.Count), ("minutes", minutes)),
            HorizontalExpand = true,
            ClipText = true,
        });

        var view = new Button
        {
            Text = Loc.GetString("wg-ai-systems-view"),
            Disabled = !alarm.Placed,
            ToolTip = alarm.Placed ? null : Loc.GetString("wg-ai-systems-view-unplaced"),
        };
        view.OnPressed += _ => OnSend?.Invoke(new WGAiViewAlarmMessage(alarm.Id));
        row.AddChild(view);
        return row;
    }

    private static Label Heading(string key)
    {
        return new Label { Text = Loc.GetString(key), HorizontalExpand = true, StyleClasses = { "LabelHeading" } };
    }

    private static BoxContainer Row() => new() { Orientation = BoxContainer.LayoutOrientation.Horizontal, HorizontalExpand = true };

    private static BoxContainer Column() => new() { Orientation = BoxContainer.LayoutOrientation.Vertical, HorizontalExpand = true };
}
