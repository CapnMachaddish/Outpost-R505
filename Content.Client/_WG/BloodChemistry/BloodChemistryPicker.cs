using System.Numerics;
using Content.Client._WG.ChatInput;
using Content.Client._WG.Stylesheets;
using Content.Client.Stylesheets;
using Content.Shared._WG.BloodChemistry;
using Content.Shared.Chemistry.Reagent;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Client._WG.BloodChemistry;

/// <summary>
/// Body card dropdown for the character's blood chemistry, with the picked one's colour, cure and blurb, and the reason
/// when the character has no choice.
/// </summary>
public sealed partial class BloodChemistryPicker : BoxContainer
{
    [Dependency] private IPrototypeManager _proto = default!;

    /// <summary>A chemistry was picked; null is the species' own.</summary>
    public event Action<ProtoId<WGBloodChemistryPrototype>?>? OnChemistryChanged;

    /// <summary>The lightness below which a blood's colour is lightened for its name in the dropdown.</summary>
    private const float ReadableLuma = 0.5f;

    /// <summary>Outline of a colour chip, so a black blood still shows on the dark dropdown.</summary>
    private static readonly Color ChipBorder = Color.FromHex("#8A8A8A");

    private readonly WGIconOptionButton _options;
    private readonly StyleBoxFlat _swatchBox = new();
    private readonly Label _locked;
    private readonly Label _restoredBy;
    private readonly RichTextLabel _description;

    private WGBloodChemistryPrototype? _native;
    private readonly List<WGBloodChemistryPrototype> _offered = new();

    public BloodChemistryPicker()
    {
        IoCManager.InjectDependencies(this);

        Orientation = LayoutOrientation.Vertical;
        SeparationOverride = 6;
        HorizontalExpand = true;

        _options = new WGIconOptionButton
        {
            MinWidth = 180,
            ToolTip = Loc.GetString("wg-blood-chemistry-editor-tooltip"),
        };
        _options.OnItemSelected += OnSelected;

        AddChild(new BoxContainer
        {
            Orientation = LayoutOrientation.Horizontal,
            SeparationOverride = 6,
            HorizontalExpand = true,
            Children =
            {
                new Label
                {
                    Text = Loc.GetString("wg-blood-chemistry-editor-label"),
                    StyleClasses = { StyleWolfgate.StyleClassCreatorFieldLabel },
                    VAlign = Label.VAlignMode.Center,
                },
                new Control { HorizontalExpand = true },
                _options,
            },
        });

        _locked = new Label
        {
            StyleClasses = { StyleBase.StyleClassLabelSubText },
            Visible = false,
        };
        AddChild(_locked);

        _restoredBy = new Label
        {
            StyleClasses = { StyleBase.StyleClassLabelSubText },
            VAlign = Label.VAlignMode.Center,
        };
        AddChild(new BoxContainer
        {
            Orientation = LayoutOrientation.Horizontal,
            SeparationOverride = 6,
            Children =
            {
                new PanelContainer
                {
                    PanelOverride = _swatchBox,
                    SetSize = new Vector2(12, 12),
                    VerticalAlignment = VAlignment.Center,
                },
                _restoredBy,
            },
        });

        _description = new RichTextLabel
        {
            StyleClasses = { StyleBase.StyleClassLabelSubText },
            HorizontalExpand = true,
        };
        // Measured at its own width, the blurb's one long line widened the Body card past the window's edge.
        AddChild(new WrapToArrangedWidth(_description) { HorizontalExpand = true });
    }

    /// <summary>
    /// Holds a wrapping label without letting its text widen the layout: it asks for no width of its own, and measures
    /// the label at the width it is given, so the text wraps to the card instead of stretching it.
    /// </summary>
    private sealed class WrapToArrangedWidth : Control
    {
        private readonly Control _child;
        private float _width = float.PositiveInfinity;

        public WrapToArrangedWidth(Control child)
        {
            _child = child;
            AddChild(child);
        }

        protected override Vector2 MeasureOverride(Vector2 availableSize)
        {
            _child.Measure(new Vector2(MathF.Min(availableSize.X, _width), availableSize.Y));
            return new Vector2(0f, _child.DesiredSize.Y);
        }

        protected override Vector2 ArrangeOverride(Vector2 finalSize)
        {
            // Wrapped at another width the height was wrong; measure again at the width the card gave.
            if (MathF.Abs(finalSize.X - _width) > 0.5f)
            {
                _width = finalSize.X;
                InvalidateMeasure();
            }

            _child.Arrange(UIBox2.FromDimensions(Vector2.Zero, finalSize));
            return finalSize;
        }
    }

    /// <summary>
    /// Lists the species' own chemistry and the ones it may pick, and shows the pick without raising
    /// <see cref="OnChemistryChanged"/>. A <paramref name="locked"/> reason is shown and the dropdown can't be opened.
    /// </summary>
    public void SetChemistries(WGBloodChemistryPrototype native,
        List<WGBloodChemistryPrototype> offered,
        ProtoId<WGBloodChemistryPrototype>? pick,
        string? locked = null)
    {
        _options.Disabled = locked != null;
        _locked.Text = locked;
        _locked.Visible = locked != null;

        _native = native;
        _offered.Clear();
        _offered.AddRange(offered);

        _options.Clear();
        AddOption(Loc.GetString("wg-blood-chemistry-editor-native", ("name", Loc.GetString(native.Name))), 0, native);
        for (var i = 0; i < _offered.Count; i++)
        {
            AddOption(Loc.GetString(_offered[i].Name), i + 1, _offered[i]);
        }

        var index = pick is { } id ? _offered.FindIndex(c => c.ID == id.Id) : -1;
        _options.SelectId(index + 1);
        ShowDetails(index < 0 ? native : _offered[index]);
    }

    /// <summary>Adds a dropdown entry with a chip of the blood's colour, its name tinted to match and its blurb as the tooltip.</summary>
    private void AddOption(string label, int id, WGBloodChemistryPrototype chemistry)
    {
        var colour = BloodColour(chemistry);
        var chip = new PanelContainer
        {
            PanelOverride = new StyleBoxFlat
            {
                BackgroundColor = colour,
                BorderColor = ChipBorder,
                BorderThickness = new Thickness(1),
            },
            SetSize = new Vector2(12, 12),
            VerticalAlignment = VAlignment.Center,
        };

        var look = new WGOptionLook(
            Loc.GetString(chemistry.Description),
            Icons: new Control[] { chip },
            LabelColor: Readable(colour));
        _options.AddItem(label, id, look);
    }

    /// <summary>The colour of the chemistry's blood, opaque; transparent when its reagent is unknown.</summary>
    private Color BloodColour(WGBloodChemistryPrototype chemistry)
    {
        return _proto.TryIndex(chemistry.Reagent, out ReagentPrototype? reagent)
            ? reagent.SubstanceColor.WithAlpha(1f)
            : Color.Transparent;
    }

    /// <summary>The colour lightened until text in it reads on the dark dropdown; a light colour is kept.</summary>
    private static Color Readable(Color colour)
    {
        var luma = 0.2126f * colour.R + 0.7152f * colour.G + 0.0722f * colour.B;
        if (luma >= ReadableLuma)
            return colour.WithAlpha(1f);

        return Color.InterpolateBetween(colour.WithAlpha(1f), Color.White, (ReadableLuma - luma) / (1f - luma));
    }

    private void OnSelected(OptionButton.ItemSelectedEventArgs args)
    {
        if (_native == null)
            return;

        _options.SelectId(args.Id);
        if (args.Id <= 0 || args.Id > _offered.Count)
        {
            ShowDetails(_native);
            OnChemistryChanged?.Invoke(null);
            return;
        }

        var chemistry = _offered[args.Id - 1];
        ShowDetails(chemistry);
        OnChemistryChanged?.Invoke(new ProtoId<WGBloodChemistryPrototype>(chemistry.ID));
    }

    /// <summary>Shows a chemistry's blood colour, what restores it, its description and its advice.</summary>
    private void ShowDetails(WGBloodChemistryPrototype chemistry)
    {
        _swatchBox.BackgroundColor = BloodColour(chemistry);

        var restoration = WGBloodChemistryText.Restoration(_proto, chemistry);
        _restoredBy.Text = restoration.Length == 0
            ? string.Empty
            : Loc.GetString("wg-blood-chemistry-editor-restored-by", ("chemicals", restoration));

        var text = new FormattedMessage();
        text.AddText(Loc.GetString(chemistry.Description));
        if (chemistry.Advice is { } advice)
        {
            text.AddText(" ");
            text.AddText(Loc.GetString(advice));
        }

        _description.SetMessage(text);
    }
}
