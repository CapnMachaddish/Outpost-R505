using System.Numerics;
using Content.Client._WG.UserInterface.Controls;
using Content.Shared._WG.ChatFormatting;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.ChatFormatting;

/// <summary>A row of colours to blend between: a chip for each, buttons to add and take away, and a picker for the chosen one.</summary>
public sealed class WGColorStops : BoxContainer
{
    private static readonly Color Chosen = Color.White;
    private static readonly Color Unchosen = Color.FromHex("#00000080");

    private readonly int _min;
    private readonly int _max;
    private readonly List<int> _colors = new();
    private readonly BoxContainer _chips;
    private readonly Button _add;
    private readonly Button _remove;
    private readonly WolfgateColorPicker _picker;
    private int _chosen;

    /// <summary>Raised when the player changes the colours; not when they are set.</summary>
    public event Action? OnChanged;

    public int[] Colors => _colors.ToArray();

    public WGColorStops(int min, int max)
    {
        _min = min;
        _max = max;
        Orientation = LayoutOrientation.Vertical;
        SeparationOverride = 4;

        _chips = new BoxContainer { Orientation = LayoutOrientation.Horizontal, SeparationOverride = 2, HorizontalExpand = true };
        _add = new Button { Text = "+", ToolTip = Loc.GetString("wg-chat-style-stop-add") };
        _add.OnPressed += _ =>
        {
            _colors.Insert(_chosen + 1, _colors[_chosen]);
            _chosen++;
            Refresh();
            OnChanged?.Invoke();
        };
        _remove = new Button { Text = "-", ToolTip = Loc.GetString("wg-chat-style-stop-remove") };
        _remove.OnPressed += _ =>
        {
            _colors.RemoveAt(_chosen);
            _chosen = Math.Min(_chosen, _colors.Count - 1);
            Refresh();
            OnChanged?.Invoke();
        };
        AddChild(new BoxContainer
        {
            Orientation = LayoutOrientation.Horizontal,
            SeparationOverride = 2,
            Visible = max > 1,
            Children = { _chips, _add, _remove },
        });

        _picker = new WolfgateColorPicker();
        _picker.OnColorChanged += color => Choose(WGChatStyle.Pack(color));
        AddChild(_picker);

        SetColors(new[] { 0xFFFFFF });
    }

    /// <summary>Shows these colours, filled up or cut to as many as the row takes.</summary>
    public void SetColors(IReadOnlyList<int> colors)
    {
        _colors.Clear();
        for (var i = 0; i < colors.Count && i < _max; i++)
        {
            _colors.Add(colors[i]);
        }

        while (_colors.Count < Math.Max(_min, 1))
        {
            _colors.Add(_colors.Count > 0 ? _colors[^1] : 0xFFFFFF);
        }

        _chosen = 0;
        Refresh();
    }

    /// <summary>Gives the chosen chip a colour, as the player would.</summary>
    public void Choose(int color)
    {
        _colors[_chosen] = color;
        Refresh();
        OnChanged?.Invoke();
    }

    /// <summary>A square of one colour that can be clicked.</summary>
    public static ContainerButton Chip(int color, bool chosen, Action pressed)
    {
        var chip = new ContainerButton
        {
            ToolTip = WGChatStyle.Hex(color),
            Children =
            {
                new PanelContainer
                {
                    MinSize = new Vector2(22, 22),
                    PanelOverride = new StyleBoxFlat
                    {
                        BackgroundColor = WGChatStyle.Unpack(color),
                        BorderColor = chosen ? Chosen : Unchosen,
                        BorderThickness = new Thickness(2),
                    },
                },
            },
        };
        chip.OnPressed += _ => pressed();
        return chip;
    }

    private void Refresh()
    {
        _chips.RemoveAllChildren();
        for (var i = 0; i < _colors.Count; i++)
        {
            var index = i;
            _chips.AddChild(Chip(_colors[i], i == _chosen, () =>
            {
                _chosen = index;
                Refresh();
            }));
        }

        _add.Disabled = _colors.Count >= _max;
        _remove.Disabled = _colors.Count <= _min;
        _picker.Color = WGChatStyle.Unpack(_colors[_chosen]);
    }
}
