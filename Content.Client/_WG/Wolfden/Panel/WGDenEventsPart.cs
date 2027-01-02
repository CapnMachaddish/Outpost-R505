using System.Linq;
using Content.Client._WG.PlayerPanel;
using Content.Shared._WG.Wolfden;
using Content.Shared._WG.Wolfden.Panel;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.Wolfden.Panel;

/// <summary>
/// What a gamemaster does: begin or plan an event, speak, and change the weather. For one zone, or for every zone somebody is in.
/// </summary>
public sealed class WGDenEventsPart : BoxContainer
{
    private readonly WGDenPanelDesk _desk;
    private readonly WGDenPicker _event = WGDenPanelDesk.Picker(300);
    private readonly WGDenPicker _weather = WGDenPanelDesk.Picker(300);
    private readonly LineEdit _after = WGDenPanelDesk.Field("wg-den-panel-after-hint", 270, 6);
    private readonly LineEdit _lasts = WGDenPanelDesk.Field("wg-den-board-lasts", 270, 6, "15");
    private readonly LineEdit _words = WGDenPanelDesk.Field("wg-den-board-words", 574, WGDenLimits.LongestText);
    private readonly BoxContainer _planned = WGPlayerPanelParts.Stack(4);
    private readonly WGPanelBlock _plan;

    /// <summary>The zone it is for. Null for everywhere somebody is.</summary>
    public Guid? Zone;

    /// <param name="awake">Whether anything can happen in the zone now.</param>
    public WGDenEventsPart(WGDenPanelDesk desk, Func<bool> awake)
    {
        _desk = desk;
        Orientation = LayoutOrientation.Vertical;
        SeparationOverride = WGPlayerPanelSizes.BlockGap;
        HorizontalExpand = true;
        string? Asleep() => awake() ? null : Loc.GetString("wg-den-panel-nobody-there");
        foreach (var field in new[] { _after, _lasts, _words })
        {
            field.OnTextChanged += _ => desk.Regate();
        }

        var begin = WGDenPanelDesk.Block("wg-den-board-begin", desk.Button("wg-den-panel-begin", "play", WGDenPanelAction.BeginEvent, () => new WGDenPanelWish(WGDenPanelAction.BeginEvent)
        {
            Zone = Zone,
            Choice = _event.Picked,
            Minutes = WGDenPanelText.Typed(_after.Text, 0) ?? 0,
        }, blocked: () => WGDenPanelText.Typed(_after.Text, 0) is not (>= 0 and <= WGDenLimits.LongestEvent) ? Loc.GetString("wg-den-panel-event-minutes-help")
            : WGDenPanelText.Typed(_after.Text, 0) > 0 ? null : Asleep()));
        begin.AddChild(WGDenPanelDesk.Note("wg-den-panel-begin-help"));
        begin.AddChild(WGDenPanelDesk.Row(_event, _after));

        _plan = WGDenPanelDesk.Block("wg-den-board-planned");
        _plan.AddChild(_planned);

        var say = WGDenPanelDesk.Block("wg-den-board-say", desk.Button("wg-den-panel-say", "volume-high", WGDenPanelAction.Say, () => new WGDenPanelWish(WGDenPanelAction.Say) { Zone = Zone, Text = _words.Text },
            blocked: () => _words.Text.Trim().Length == 0 ? Loc.GetString("wg-den-panel-type-words") : Asleep()));
        say.AddChild(WGDenPanelDesk.Note("wg-den-board-say-help"));
        say.AddChild(WGDenPanelDesk.Row(_words));

        var weather = WGDenPanelDesk.Block("wg-den-board-weather", desk.Button("wg-den-panel-set-weather", "cloud-rain", WGDenPanelAction.SetWeather, () => new WGDenPanelWish(WGDenPanelAction.SetWeather)
        {
            Zone = Zone,
            Choice = _weather.Picked,
            Minutes = WGDenPanelText.Typed(_lasts.Text, 15) ?? 0,
        }, blocked: () => WGDenPanelText.Typed(_lasts.Text, 15) is >= 1 and <= WGDenLimits.LongestEvent ? Asleep() : Loc.GetString("wg-den-panel-event-minutes-help")));
        weather.AddChild(WGDenPanelDesk.Note("wg-den-board-weather-help"));
        weather.AddChild(WGDenPanelDesk.Row(_weather, _lasts));

        AddChild(begin);
        AddChild(_plan);
        AddChild(say);
        AddChild(weather);
    }

    public void Show(List<WGDenPlannedRow> planned)
    {
        _event.Fill(_desk.Setup.Events);
        _weather.Fill(_desk.Setup.Weathers, "wg-den-panel-clear-weather");
        if (!_desk.IsNew(_planned, planned.Select(one => $"{one}")))
            return;

        _plan.Count = planned.Count.ToString();
        _planned.RemoveAllChildren();
        if (planned.Count == 0)
            _planned.AddChild(WGDenPanelDesk.Note("wg-den-panel-nothing-planned"));
        foreach (var one in planned)
        {
            _planned.AddChild(WGDenPanelDesk.Entry(WGDenPanelText.Planned(one),
                _desk.Button("wg-den-board-forget", "xmark", WGDenPanelAction.ForgetEvent, () => new WGDenPanelWish(WGDenPanelAction.ForgetEvent) { Who = one.Id }, toolTip: "wg-den-board-forget-help")));
        }
    }
}
