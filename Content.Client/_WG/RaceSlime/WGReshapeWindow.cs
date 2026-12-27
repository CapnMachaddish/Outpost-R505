using System.Linq;
using System.Numerics;
using Content.Client.UserInterface.Controls;
using Content.Shared._WG.RaceSlime;
using Robust.Client.Graphics;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.RaceSlime;

/// <summary>Where a slime picks another hairstyle or height. Each has a button of its own, as each is a change to pay for.</summary>
public sealed class WGReshapeWindow : FancyWindow
{
    private readonly LineEdit _search;
    private readonly ItemList _styles;
    private readonly Button _wear;
    private readonly Label _heightLabel;
    private readonly Slider _height;
    private readonly Button _stretch;

    private List<(string Id, string Name, Texture Icon)> _all = new();
    private string? _picked;
    private int _shift;

    public event Action<string>? OnHair;
    public event Action<int>? OnHeight;

    public WGReshapeWindow()
    {
        Title = Loc.GetString("wg-slime-reshape-title");
        SetSize = new Vector2(420, 540);
        MinSize = new Vector2(360, 400);

        var root = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 6,
            Margin = new Thickness(8),
        };
        ContentsContainer.AddChild(root);

        var cost = new RichTextLabel();
        cost.SetMessage(Loc.GetString("wg-slime-reshape-cost"));
        root.AddChild(cost);

        root.AddChild(new Label { Text = Loc.GetString("wg-slime-reshape-hair"), StyleClasses = { "LabelHeading" } });
        _search = new LineEdit { PlaceHolder = Loc.GetString("wg-slime-reshape-search") };
        _search.OnTextChanged += _ => Fill();
        root.AddChild(_search);

        _styles = new ItemList { VerticalExpand = true };
        _styles.OnItemSelected += args =>
        {
            _picked = _styles[args.ItemIndex].Metadata as string;
            _wear!.Disabled = _picked == null;
        };
        root.AddChild(_styles);

        _wear = new Button { Text = Loc.GetString("wg-slime-reshape-hair-button"), Disabled = true };
        _wear.OnPressed += _ =>
        {
            if (_picked != null)
                OnHair?.Invoke(_picked);
        };
        root.AddChild(_wear);

        root.AddChild(new Label { Text = Loc.GetString("wg-slime-reshape-height"), StyleClasses = { "LabelHeading" } });
        _heightLabel = new Label();
        root.AddChild(_heightLabel);

        _height = new Slider { Rounded = true, HorizontalExpand = true };
        _height.OnValueChanged += _ => ShowHeight();
        root.AddChild(_height);

        _stretch = new Button { Text = Loc.GetString("wg-slime-reshape-height-button"), Disabled = true };
        _stretch.OnPressed += _ => OnHeight?.Invoke(PickedShift);
        root.AddChild(_stretch);
    }

    private int PickedShift => (int) MathF.Round(_height.Value);

    /// <summary>Sets the hairstyles to choose from.</summary>
    public void SetStyles(List<(string Id, string Name, Texture Icon)> styles)
    {
        _all = styles;
        Fill();
    }

    public void UpdateState(WGReshapeState state)
    {
        _shift = state.Shift;
        _height.Visible = state.Highest > state.Lowest;
        if (_height.Visible)
        {
            _height.MinValue = state.Lowest;
            _height.MaxValue = state.Highest;
            _height.Value = state.Shift;
        }

        ShowHeight();
    }

    private void ShowHeight()
    {
        _heightLabel.Text = Loc.GetString("wg-slime-reshape-height-value", ("percent", 100 + PickedShift));
        _stretch.Disabled = PickedShift == _shift;
    }

    private void Fill()
    {
        _styles.Clear();
        _picked = null;
        _wear.Disabled = true;
        foreach (var (id, name, icon) in _all.Where(style => style.Name.Contains(_search.Text, StringComparison.CurrentCultureIgnoreCase)))
        {
            _styles.AddItem(name, icon, metadata: id);
        }
    }
}
