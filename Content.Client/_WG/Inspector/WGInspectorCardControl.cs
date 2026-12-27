using System.Text;
using Content.Client._WG.PlayerPanel;
using Content.Client.Administration.Managers;
using Content.Shared._WG.Inspector;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;

namespace Content.Client._WG.Inspector;

/// <summary>Draws a component's card from what the server sent. Cards need no code of their own on the client.</summary>
public sealed partial class WGInspectorCardControl : BoxContainer
{
    [Dependency] private IClientAdminManager _admin = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;

    private readonly List<Label> _texts = new();

    /// <summary>The number fields, each with the number that was suggested in it.</summary>
    private readonly Dictionary<string, (LineEdit Field, string Suggested)> _numbers = new();
    private string _built = string.Empty;

    /// <summary>Raised when a button is pressed: the button, the prototype picked and the number typed.</summary>
    public event Action<WGInspectorCardButton, string, string>? OnAct;

    public event Action<NetEntity>? OnOpenEntity;

    public WGInspectorCardControl()
    {
        IoCManager.InjectDependencies(this);
        Orientation = LayoutOrientation.Vertical;
        HorizontalExpand = true;
        SeparationOverride = 2;
        Margin = new Thickness(0, 0, 0, 8);
    }

    /// <summary>Shows a card, or nothing. Only its texts change while its lines and buttons stay the same.</summary>
    public void Display(WGInspectorCardState? card, bool canChange)
    {
        Visible = card != null;
        if (card == null)
            return;

        var shape = Shape(card, canChange);
        if (shape != _built)
        {
            _built = shape;
            Build(card, canChange);
        }

        for (var i = 0; i < card.Lines.Count; i++)
        {
            WGInspectorUi.Say(_texts[i], card.Lines[i].Text);
            foreach (var button in card.Lines[i].Buttons)
            {
                // A new suggestion takes the place of the old one, but not of what was typed.
                var key = KeyOf(button);
                if (!_numbers.TryGetValue(key, out var number) || number.Suggested == button.Number)
                    continue;

                if (number.Field.Text == number.Suggested)
                    number.Field.Text = button.Number;

                _numbers[key] = (number.Field, button.Number);
            }
        }
    }

    private void Build(WGInspectorCardState card, bool canChange)
    {
        var typed = new Dictionary<string, string>();
        foreach (var (key, (field, suggested)) in _numbers)
        {
            if (field.Text != suggested)
                typed[key] = field.Text;
        }

        RemoveAllChildren();
        _texts.Clear();
        _numbers.Clear();
        // The component's own heading stands right above, and often says the same.
        if (card.Title != WGInspectorFormat.Words(card.Component))
            AddChild(WGInspectorUi.Heading(card.Title));

        foreach (var line in card.Lines)
        {
            var text = WGInspectorUi.Line(string.Empty);
            _texts.Add(text);
            var row = WGInspectorUi.Row(text);
            row.Margin = new Thickness(line.Depth * 14, 0, 0, 0);
            if (line.Link is { } link)
                row.AddChild(WGInspectorUi.Icon("magnifying-glass", Loc.GetString("wg-inspector-open-entity"), () => OnOpenEntity?.Invoke(link)));

            foreach (var button in line.Buttons)
            {
                AddButton(row, button, canChange, typed);
            }

            AddChild(row);
        }
    }

    private void AddButton(BoxContainer row, WGInspectorCardButton button, bool canChange, Dictionary<string, string> typed)
    {
        LineEdit? number = null;
        if (button.Input is WGInspectorInput.Number or WGInspectorInput.PrototypeAndNumber)
        {
            var key = KeyOf(button);
            number = new LineEdit { Text = typed.GetValueOrDefault(key, button.Number), SetWidth = 80, Editable = canChange && button.Off == null };
            _numbers[key] = (number, button.Number);
            row.AddChild(number);
        }

        void Press()
        {
            var typedNumber = number?.Text ?? string.Empty;
            if (button.Input is not (WGInspectorInput.Prototype or WGInspectorInput.PrototypeAndNumber))
            {
                OnAct?.Invoke(button, string.Empty, typedNumber);
                return;
            }

            var choices = WGInspectorPicker.Prototypes(_prototypes, button.ProtoKind ?? string.Empty);
            new WGInspectorPicker(button.Label, choices, id => OnAct?.Invoke(button, id, typedNumber)).OpenCentered();
        }

        var control = WGPlayerPanelParts.Button(button.Label, button.Warning, _ => Press(), button.Icon);
        WGPanelToolTip.Use(control, false);
        var allowed = canChange && (button.Needs == 0 || _admin.HasFlag(button.Needs));
        WGPlayerPanelParts.SetOff(control, !allowed || button.Off != null);
        if (!allowed)
            control.ToolTip = Loc.GetString("wg-inspector-refuse-needs", ("flag", (canChange ? button.Needs : WGInspectorPermissions.Change).ToString()));
        else if (button.Off != null)
            control.ToolTip = button.Off;

        row.AddChild(control);
    }

    private static string KeyOf(WGInspectorCardButton button)
    {
        return $"{button.Action}\n{button.Target}";
    }

    /// <summary>Everything about a card but its texts.</summary>
    private static string Shape(WGInspectorCardState card, bool canChange)
    {
        var shape = new StringBuilder();
        shape.Append(card.Component);
        shape.Append(canChange);
        foreach (var line in card.Lines)
        {
            shape.Append('\n');
            shape.Append(line.Depth);
            shape.Append(' ');
            shape.Append(line.Link?.ToString() ?? string.Empty);
            foreach (var button in line.Buttons)
            {
                shape.Append('\t');
                shape.Append(button.Action);
                shape.Append(' ');
                shape.Append(button.Target);
                shape.Append(' ');
                shape.Append(button.Label);
                shape.Append(button.Off ?? string.Empty);
            }
        }

        return shape.ToString();
    }
}
