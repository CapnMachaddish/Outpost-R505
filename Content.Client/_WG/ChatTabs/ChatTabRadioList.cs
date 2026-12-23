using System.Linq;
using Content.Shared.Radio;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;

namespace Content.Client._WG.ChatTabs;

/// <summary>
/// The radio channels one chat tab shows: every one, or the ones ticked in a list. Shown in the tab's settings while it
/// shows radio.
/// </summary>
public sealed class ChatTabRadioList : BoxContainer
{
    private const float ListHeight = 170;

    private readonly CheckBox _every;
    private readonly BoxContainer _picker;
    private readonly Dictionary<string, CheckBox> _channels = new();

    /// <summary>The player changed the pick; null for every radio channel.</summary>
    public event Action<HashSet<string>?>? OnChanged;

    /// <summary>The checkbox for every radio channel, for tests.</summary>
    public CheckBox Every => _every;

    /// <summary>The single channels' checkboxes by prototype id, for tests.</summary>
    public IReadOnlyDictionary<string, CheckBox> Channels => _channels;

    public ChatTabRadioList()
    {
        Orientation = LayoutOrientation.Vertical;
        SeparationOverride = 4;

        _every = new CheckBox { Text = Loc.GetString("wg-chat-tabs-radio-every"), ToolTip = Loc.GetString("wg-chat-tabs-radio-every-tooltip") };
        _every.OnPressed += _ =>
        {
            // Unticked, the list starts with every channel ticked, so nothing disappears until one is unticked.
            SetTicked(true);
            _picker!.Visible = !_every.Pressed;
            Apply();
        };
        AddChild(_every);

        var list = new GridContainer { Columns = 2, HorizontalExpand = true };
        var radios = IoCManager.Resolve<IPrototypeManager>().EnumeratePrototypes<RadioChannelPrototype>();
        foreach (var radio in radios.OrderBy(radio => radio.LocalizedName).ThenBy(radio => radio.ID))
        {
            var checkbox = new CheckBox { Text = radio.LocalizedName };
            checkbox.Label.FontColorOverride = radio.Color;
            checkbox.OnPressed += _ => Apply();
            _channels.Add(radio.ID, checkbox);
            list.AddChild(checkbox);
        }

        var tickAll = new Button { Text = Loc.GetString("wg-chat-tabs-radio-tick-all"), HorizontalExpand = true };
        tickAll.OnPressed += _ =>
        {
            SetTicked(true);
            Apply();
        };
        var tickNone = new Button { Text = Loc.GetString("wg-chat-tabs-radio-tick-none"), HorizontalExpand = true };
        tickNone.OnPressed += _ =>
        {
            SetTicked(false);
            Apply();
        };

        _picker = new BoxContainer
        {
            Orientation = LayoutOrientation.Vertical,
            SeparationOverride = 4,
            Children =
            {
                new ScrollContainer { HScrollEnabled = false, MinHeight = ListHeight, MaxHeight = ListHeight, Children = { list } },
                new BoxContainer
                {
                    Orientation = LayoutOrientation.Horizontal,
                    SeparationOverride = 4,
                    Children = { tickAll, tickNone },
                },
            },
        };
        AddChild(_picker);
    }

    /// <summary>Shows a tab's pick without raising <see cref="OnChanged"/>.</summary>
    public void Show(HashSet<string>? radio)
    {
        _every.Pressed = radio == null;
        _picker.Visible = radio != null;
        foreach (var (id, checkbox) in _channels)
        {
            checkbox.Pressed = radio == null || radio.Contains(id);
        }
    }

    private void SetTicked(bool ticked)
    {
        foreach (var checkbox in _channels.Values)
        {
            checkbox.Pressed = ticked;
        }
    }

    private void Apply()
    {
        OnChanged?.Invoke(_every.Pressed
            ? null
            : _channels.Where(entry => entry.Value.Pressed).Select(entry => entry.Key).ToHashSet());
    }
}
