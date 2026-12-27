using System.Linq;
using System.Numerics;
using Content.Client._WG.FontAwesome;
using Content.Client._WG.Stylesheets;
using Content.Client._WG.UserInterface.Controls;
using Content.Shared._WG.CCVar;
using Content.Shared._WG.Genitals.Profile;
using Content.Shared._WG.MarkingGlow;
using Content.Shared._WG.Species;
using Robust.Shared.Configuration;
using Content.Shared._WG.Underwear;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Humanoid.Prototypes;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.Utility;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Client._WG.Humanoid;

/// <summary>
/// Grid marking picker: one toggle per body part the species can decorate, a tile grid where applied markings are
/// lit and toggle on and off, and a card per applied marking with rank and colour controls. Markings are grouped by
/// their body part rather than their points category, so left and right limbs, snout, tail and so on each get their
/// own view while points are still tracked per category. Same surface as MarkingPicker.
/// </summary>
public sealed partial class WolfgateMarkingPicker : BoxContainer
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private MarkingManager _markingManager = default!;
    [Dependency] private IPrototypeManager _prototypeManager = default!;

    public Action<MarkingSet>? OnMarkingAdded;
    public Action<MarkingSet>? OnMarkingRemoved;
    public Action<MarkingSet>? OnMarkingColorChange;
    public Action<MarkingSet>? OnMarkingRankChange;

    public Color CurrentSkinColor = Color.White;
    public Color CurrentEyeColor = Color.Black;
    public Marking? HairMarking;
    public Marking? FacialHairMarking;
    public bool Forced { get; set; }

    /// <summary>Whether a marking glows, by ID. Null hides the glow switch on the applied markings.</summary>
    public Func<string, bool>? IsGlowing;

    /// <summary>Raised with a marking's ID when its glow switch is flipped.</summary>
    public Action<string, bool>? OnGlowChanged;

    /// <summary>Whether one colour of a marking glows. Only asked while <see cref="IsGlowing"/> is set.</summary>
    public Func<MarkingPrototype, int, bool>? IsColorGlowing;

    /// <summary>Raised with a marking and a colour's index when that colour's glow switch is flipped.</summary>
    public Action<MarkingPrototype, int, bool>? OnColorGlowChanged;

    /// <summary>Raised when the player has their underwear shown on their custom body or not.</summary>
    public Action<bool>? OnBodyUnderwearChanged;

    /// <summary>Whether the underwear picked shows on the character's custom body. Null, without one, hides the tick box.</summary>
    public bool? BodyUnderwear
    {
        get => _showBodyUnderwear;
        set
        {
            _showBodyUnderwear = value;
            UpdateBodyUnderwear();
        }
    }

    /// <summary>Body parts in the order they are offered, head to tail; anything else follows in enum order.</summary>
    private static readonly HumanoidVisualLayers[] PartOrder =
    {
        HumanoidVisualLayers.Head, HumanoidVisualLayers.HeadTop, HumanoidVisualLayers.HeadSide, HumanoidVisualLayers.Snout,
        HumanoidVisualLayers.Eyes, HumanoidVisualLayers.Chest,
        HumanoidVisualLayers.LArm, HumanoidVisualLayers.RArm, HumanoidVisualLayers.LHand, HumanoidVisualLayers.RHand,
        HumanoidVisualLayers.LLeg, HumanoidVisualLayers.RLeg, HumanoidVisualLayers.LFoot, HumanoidVisualLayers.RFoot,
        HumanoidVisualLayers.UndergarmentTop, HumanoidVisualLayers.UndergarmentBottom, HumanoidVisualLayers.UndergarmentSocks,
        HumanoidVisualLayers.Tail, HumanoidVisualLayers.Wings,
    };

    private readonly GridContainer _garments = new() { Columns = 3, HSeparationOverride = 4 };
    private readonly CheckBox _startShown = new() { Text = Loc.GetString("wg-underwear-start-shown") };
    private readonly Button _drawGarment = new() { Text = Loc.GetString("wg-underwear-draw") };
    private readonly BoxContainer _garmentSettings = new() { SeparationOverride = 8 };

    /// <summary>Changes one slot's initial visibility for standard and custom designs.</summary>
    public Action<UnderwearSlot, bool>? OnUnderwearShown;

    /// <summary>Opens the selected garment in Character Studio.</summary>
    public Action<UnderwearSlot>? OnDrawGarment;

    private UnderwearSlot _hiddenUnderwear;
    private UnderwearSlot CurrentSlot => UnderwearSlots.Of(MarkingCategoriesConversion.FromHumanoidVisualLayers(_part));

    /// <summary>Refreshes the slot controls after a profile change.</summary>
    public void SetUnderwear(UnderwearSlot hidden, bool canDraw)
    {
        _hiddenUnderwear = hidden;
        _drawGarment.Visible = canDraw;
        UpdateBodyUnderwear();
    }

    /// <summary>Opens the first available garment from the anatomy editor.</summary>
    public void OpenUnderwear()
    {
        foreach (var part in _partButtons.Keys)
        {
            if (UnderwearSlots.Of(MarkingCategoriesConversion.FromHumanoidVisualLayers(part)) == UnderwearSlot.None)
                continue;

            _part = part;
            _search.Text = string.Empty;
            Populate(string.Empty);
            PopulateUsed();
            return;
        }
    }

    private readonly GridContainer _parts;
    private readonly Label _points;
    private readonly LineEdit _search;
    private readonly CheckBox _bodyUnderwear;
    private bool? _showBodyUnderwear;
    private readonly GridContainer _grid;
    private readonly Label _appliedHeading;
    private readonly BoxContainer _applied;
    private readonly PanelContainer _appliedCard;
    private readonly Button _clearAll;
    private readonly BoxContainer _clearConfirm;
    private readonly ButtonGroup _partGroup = new();
    private readonly Dictionary<HumanoidVisualLayers, Button> _partButtons = new();
    private readonly HashSet<MarkingCategories> _ignoreCategories = new();
    private readonly List<MarkingCategories> _allCategories = Enum.GetValues<MarkingCategories>().ToList();
    private IReadOnlySet<string> _hiddenMarkings = new HashSet<string>();

    private MarkingSet _current = new();
    private HumanoidVisualLayers _part = HumanoidVisualLayers.Chest;
    private string _species = SharedHumanoidAppearanceSystem.DefaultSpecies;
    private Sex _sex = Sex.Unsexed;
    private bool _ignoreSpecies;
    private Direction _direction = Direction.South;
    private readonly List<WolfgateMarkingIcon> _appliedIcons = new();

    /// <summary>Direction the tile and card sprites face; follows the preview pawn.</summary>
    public Direction PreviewDirection
    {
        get => _direction;
        set
        {
            _direction = value;
            foreach (var child in _grid.Children)
            {
                if (child is WolfgateMarkingTile tile)
                    tile.SetDirection(value);
            }
            foreach (var icon in _appliedIcons)
                icon.SetDirection(value);
        }
    }

    public string IgnoreCategories
    {
        get => string.Join(',', _ignoreCategories);
        set
        {
            _ignoreCategories.Clear();
            foreach (var category in value.Split(','))
            {
                if (Enum.TryParse(category, out MarkingCategories parsed))
                    _ignoreCategories.Add(parsed);
            }
            SetupPartButtons();
        }
    }

    public bool IgnoreSpecies
    {
        get => _ignoreSpecies;
        set
        {
            _ignoreSpecies = value;
            Populate(_search.Text);
        }
    }

    /// <summary>
    /// Mismatched parts: every species' markings are offered, and a category the species has no points for gets one.
    /// Takes effect on the next <see cref="SetData(List{Marking}, string, Sex, Color, Color)"/>.
    /// </summary>
    public bool MismatchedParts { get; set; }

    /// <summary>Marking ids never offered as tiles, e.g. the adult-only markings while the character is below the adult age.</summary>
    public IReadOnlySet<string> HiddenMarkings
    {
        get => _hiddenMarkings;
        set
        {
            if (_hiddenMarkings.SetEquals(value))
                return;

            _hiddenMarkings = value;
            Populate(_search.Text);
        }
    }

    protected override void EnteredTree()
    {
        base.EnteredTree();
        _cfg.OnValueChanged(WolfgateCVars.IntimacyNsfwEnabled, OnAdultFlag);
        _cfg.OnValueChanged(WolfgateCVars.AnatomyEnabled, OnAdultFlag);
    }

    protected override void ExitedTree()
    {
        _cfg.UnsubValueChanged(WolfgateCVars.IntimacyNsfwEnabled, OnAdultFlag);
        _cfg.UnsubValueChanged(WolfgateCVars.AnatomyEnabled, OnAdultFlag);
        base.ExitedTree();
    }

    private void OnAdultFlag(bool value)
    {
        Populate(_search.Text);
        PopulateUsed();
    }

    private bool HiddenByServer(string id)
    {
        return !WolfgateCVars.AllowsAnatomy(_cfg)
            && GenitalProfileValidator.GetSettings(_prototypeManager).AdultOnlyMarkings.Contains(id);
    }

    public WolfgateMarkingPicker()
    {
        IoCManager.InjectDependencies(this);
        Orientation = LayoutOrientation.Vertical;
        SeparationOverride = 8;

        _parts = new GridContainer { Columns = 6, HSeparationOverride = 4, VSeparationOverride = 4 };
        _points = new Label { StyleClasses = { StyleWolfgate.StyleClassCreatorFieldLabel }, HorizontalAlignment = HAlignment.Right };
        _search = new LineEdit { PlaceHolder = Loc.GetString("markings-search"), HorizontalExpand = true };
        _search.OnTextChanged += args => Populate(args.Text);
        _startShown.OnToggled += args =>
        {
            if (CurrentSlot != UnderwearSlot.None)
                OnUnderwearShown?.Invoke(CurrentSlot, args.Pressed);
        };
        _drawGarment.OnPressed += _ => OnDrawGarment?.Invoke(CurrentSlot);
        _garmentSettings.AddChild(_startShown);
        _garmentSettings.AddChild(_drawGarment);
        _bodyUnderwear = new CheckBox
        {
            Text = Loc.GetString("wg-body-rig-creator-underwear"),
            ToolTip = Loc.GetString("wg-body-rig-creator-underwear-tooltip"),
            Visible = false,
        };
        _bodyUnderwear.OnToggled += args =>
        {
            _showBodyUnderwear = args.Pressed;
            OnBodyUnderwearChanged?.Invoke(args.Pressed);
        };
        _grid = new GridContainer { Columns = 8, HSeparationOverride = 4, VSeparationOverride = 4 };
        _appliedHeading = new Label { Text = Loc.GetString("wg-creator-markings-applied"), StyleClasses = { StyleWolfgate.StyleClassCreatorHeading } };
        _clearAll = new Button { Text = Loc.GetString("wg-markings-clear-all"), StyleClasses = { StyleWolfgate.StyleClassLinkButton } };
        _clearConfirm = BuildClearConfirm();
        _applied = new BoxContainer { Orientation = LayoutOrientation.Vertical, SeparationOverride = 6 };

        AddChild(Card(new BoxContainer
        {
            Orientation = LayoutOrientation.Vertical,
            SeparationOverride = 6,
            Children =
            {
                new BoxContainer
                {
                    Orientation = LayoutOrientation.Horizontal,
                    SeparationOverride = 8,
                    Children =
                    {
                        new Label { Text = Loc.GetString("wg-creator-markings-available"), StyleClasses = { StyleWolfgate.StyleClassCreatorHeading }, HorizontalExpand = true },
                        _points,
                        _clearAll,
                    },
                },
                _clearConfirm,
                _parts,
                new Label { Text = Loc.GetString("wg-underwear-title"), StyleClasses = { StyleWolfgate.StyleClassCreatorHeading } },
                _garments,
                _garmentSettings,
                _bodyUnderwear,
                _search,
                // Capped height: past it the grid scrolls inside its box
                new WolfgateNestedScrollContainer { ReturnMeasure = true, MaxHeight = 420, HorizontalExpand = true, Children = { _grid } },
            },
        }));
        _appliedCard = Card(new BoxContainer
        {
            Orientation = LayoutOrientation.Vertical,
            SeparationOverride = 6,
            Children = { _appliedHeading, _applied },
        });
        _appliedCard.Visible = false;
        AddChild(_appliedCard);
    }

    /// <summary>
    /// Confirmation row for Clear all, hidden until the button is pressed. Inline rather than a dialog so
    /// the warning sits next to what it is about to wipe.
    /// </summary>
    private BoxContainer BuildClearConfirm()
    {
        var confirm = new Button { Text = Loc.GetString("wg-markings-clear-confirm"), StyleClasses = { StyleWolfgate.StyleClassCreatorPrimary } };
        var cancel = new Button { Text = Loc.GetString("wg-markings-clear-cancel") };

        var row = new BoxContainer
        {
            Orientation = LayoutOrientation.Horizontal,
            SeparationOverride = 8,
            Visible = false,
            Children =
            {
                new RichTextLabel { HorizontalExpand = true, VerticalAlignment = VAlignment.Center },
                confirm,
                cancel,
            },
        };
        ((RichTextLabel) row.Children.First()).SetMessage(Loc.GetString("wg-markings-clear-warning"));

        _clearAll.OnPressed += _ => SetClearConfirmVisible(true);
        cancel.OnPressed += _ => SetClearConfirmVisible(false);
        confirm.OnPressed += _ =>
        {
            SetClearConfirmVisible(false);
            ClearAll();
        };

        return row;
    }

    private void SetClearConfirmVisible(bool visible)
    {
        _clearConfirm.Visible = visible;
        _clearAll.Visible = !visible;
    }

    /// <summary>
    /// Drops every marking this tab owns, then puts back the ones the species requires. Hair and facial
    /// hair are not touched: they have their own pickers on the Appearance tab.
    /// </summary>
    private void ClearAll()
    {
        foreach (var category in _allCategories)
        {
            if (_ignoreCategories.Contains(category) || UnderwearSlots.Of(category) != UnderwearSlot.None
                || !_current.Markings.TryGetValue(category, out var list))
                continue;

            foreach (var marking in list.Where(m => !m.Forced).Select(m => m.MarkingId).ToList())
                _current.Remove(category, marking);
        }

        // Required categories would otherwise leave the character missing a part it cannot go without.
        foreach (var (category, points) in _current.Points)
        {
            if (!points.Required || _ignoreCategories.Contains(category) || UnderwearSlots.Of(category) != UnderwearSlot.None)
                continue;

            foreach (var id in points.DefaultMarkings)
            {
                if (_markingManager.Markings.TryGetValue(id, out var proto))
                    _current.AddBack(category, new Marking(id, proto.ResolveLinkedColors(MarkingColoring.GetMarkingLayerColors(proto, CurrentSkinColor, CurrentEyeColor, _current))));
            }
        }

        if (!IgnoreSpecies)
            _current.EnsureSpecies(_species, CurrentSkinColor, MismatchedParts, _markingManager);

        Populate(_search.Text);
        PopulateUsed();
        OnMarkingRemoved?.Invoke(_current);
    }

    private static PanelContainer Card(Control content)
    {
        return new PanelContainer { StyleClasses = { StyleWolfgate.StyleClassCreatorCard }, HorizontalExpand = true, Children = { content } };
    }

    public void SetData(List<Marking> newMarkings, string species, Sex sex, Color skinColor, Color eyeColor)
    {
        var points = _prototypeManager.Index<SpeciesPrototype>(species).MarkingPoints;
        SetData(MarkingSet.ForProfile(newMarkings, points, MismatchedParts, _markingManager, _prototypeManager), species, sex, skinColor, eyeColor);
    }

    public void SetData(MarkingSet set, string species, Sex sex, Color skinColor, Color eyeColor)
    {
        _current = set;
        if (!IgnoreSpecies)
            _current.EnsureSpecies(species, skinColor, MismatchedParts, _markingManager);

        _species = species;
        _sex = sex;
        CurrentSkinColor = skinColor;
        CurrentEyeColor = eyeColor;
        _current.EnsureChassis(skinColor, eyeColor, _markingManager);

        Populate(_search.Text);
        PopulateUsed();
    }

    public void SetSkinColor(Color color) => CurrentSkinColor = color;
    public void SetEyeColor(Color color) => CurrentEyeColor = color;

    public void SetSpecies(string species)
    {
        _species = species;
        Rebuild();
    }

    public void SetSex(Sex sex)
    {
        _sex = sex;
        Rebuild();
    }

    /// <summary>Re-validates the set for the current species and sex, keeping whatever markings survive.</summary>
    private void Rebuild()
    {
        var list = _current.GetForwardEnumerator().ToList();
        var speciesProto = _prototypeManager.Index<SpeciesPrototype>(_species);
        _current = MarkingSet.ForProfile(list, speciesProto.MarkingPoints, MismatchedParts, _markingManager, _prototypeManager);
        _current.EnsureSpecies(_species, null, MismatchedParts, _markingManager);
        _current.EnsureSexes(_sex, _markingManager);
        _current.EnsureChassis(CurrentSkinColor, CurrentEyeColor, _markingManager);
        Populate(_search.Text);
        PopulateUsed();
    }

    // Columns come from the width on offer, not the current width, so the grids can shrink as well as grow.
    protected override Vector2 MeasureOverride(Vector2 availableSize)
    {
        if (float.IsFinite(availableSize.X))
        {
            var inner = availableSize.X - 32;
            var columns = Math.Max(1, (int) (inner / WolfgateMarkingTile.TileWidth));
            if (_grid.Columns != columns)
                _grid.Columns = columns;

            var widest = 0f;
            foreach (var button in _parts.Children)
            {
                button.Measure(new Vector2(float.PositiveInfinity, float.PositiveInfinity));
                widest = Math.Max(widest, button.DesiredSize.X);
            }

            var partColumns = widest > 0 ? Math.Clamp((int) ((inner + 4) / (widest + 4)), 1, 6) : 6;
            if (_parts.Columns != partColumns)
                _parts.Columns = partColumns;
        }

        return base.MeasureOverride(availableSize);
    }

    private IReadOnlyDictionary<string, MarkingPrototype> GetMarkings(MarkingCategories category)
    {
        return IgnoreSpecies || MismatchedParts
            ? _markingManager.MarkingsByCategoryAndSex(category, _sex)
            : _markingManager.MarkingsByCategoryAndSpeciesAndSex(category, _species, _sex);
    }

    /// <summary>
    /// Every marking the species can use, from every category that is not ignored, minus the hidden ones and the
    /// ones on a body part the character's sprite has no layer for.
    /// </summary>
    private IEnumerable<MarkingPrototype> ValidMarkings()
    {
        var valid = _allCategories.Where(c => !_ignoreCategories.Contains(c))
            .SelectMany(c => GetMarkings(c).Values)
            .Where(m => !_hiddenMarkings.Contains(m.ID) && !HiddenByServer(m.ID))
            .Where(m => MismatchedPartsRules.Drawable(m, _species, _prototypeManager));
        return IgnoreSpecies || MismatchedParts ? WithoutCopies(valid) : valid;
    }

    /// <summary>
    /// One marking per look when every species' markings are offered: another species' copy of the same art, such as
    /// the Shadekin's moth wings, is dropped in favour of the one the species takes, else the first by id. Copies on
    /// different body parts are kept apart, as each takes its own part's points.
    /// </summary>
    private IEnumerable<MarkingPrototype> WithoutCopies(IEnumerable<MarkingPrototype> markings)
    {
        return markings.GroupBy(m => (m.BodyPart, ArtKey(m)))
            .Select(copies => copies.OrderBy(m => Native(m) ? 0 : 1).ThenBy(m => m.ID, StringComparer.Ordinal).First());
    }

    /// <summary>The art a marking draws, as one key; a marking that draws nothing is its own.</summary>
    private static string ArtKey(MarkingPrototype marking)
    {
        return marking.Sprites.Count == 0
            ? marking.ID
            : string.Join('|', marking.Sprites.Select(s => s is SpriteSpecifier.Rsi rsi ? $"{rsi.RsiPath}/{rsi.RsiState}" : s.ToString()));
    }

    private bool Native(MarkingPrototype marking)
    {
        return marking.SpeciesRestrictions == null || marking.SpeciesRestrictions.Contains(_species);
    }

    private IEnumerable<MarkingPrototype> PartMarkings(HumanoidVisualLayers part)
    {
        return ValidMarkings().Where(m => Tab(m) == part);
    }

    /// <summary>The tab a marking is listed under: its body part, or Special for markings that only borrow a part's layer.</summary>
    private static HumanoidVisualLayers Tab(MarkingPrototype marking)
    {
        return marking.MarkingCategory == MarkingCategories.Special ? HumanoidVisualLayers.Special : marking.BodyPart;
    }

    private static int PartRank(HumanoidVisualLayers part)
    {
        var index = Array.IndexOf(PartOrder, part);
        return index >= 0 ? index : PartOrder.Length + (int) part;
    }

    private static string PartName(HumanoidVisualLayers part)
    {
        return IoCManager.Resolve<ILocalizationManager>().TryGetString($"wg-bodypart-{part}", out var name) ? name : part.ToString();
    }

    /// <summary>One toggle per body part that has markings; only rebuilt when that list changes.</summary>
    private void SetupPartButtons()
    {
        var valid = ValidMarkings().Select(Tab)
            .Concat(new[] { HumanoidVisualLayers.UndergarmentTop, HumanoidVisualLayers.UndergarmentBottom, HumanoidVisualLayers.UndergarmentSocks })
            .Distinct().OrderBy(PartRank).ToList();
        if (!valid.Contains(_part))
            _part = valid.Count > 0 ? valid[0] : HumanoidVisualLayers.Chest;
        if (!valid.SequenceEqual(_partButtons.Keys))
        {
            _parts.RemoveAllChildren();
            _garments.RemoveAllChildren();
            _partButtons.Clear();
            foreach (var part in valid)
            {
                var button = new Button
                {
                    Text = PartName(part),
                    ToggleMode = true,
                    Group = _partGroup,
                    StyleClasses = { StyleWolfgate.StyleClassCreatorToggle },
                    HorizontalExpand = true,
                };
                var chosen = part;
                button.OnPressed += _ =>
                {
                    _part = chosen;
                    Populate(_search.Text);
                    PopulateUsed();
                };
                _partButtons[part] = button;
                var garment = UnderwearSlots.Of(MarkingCategoriesConversion.FromHumanoidVisualLayers(part));
                (garment == UnderwearSlot.None ? _parts : _garments).AddChild(button);
            }
        }

        foreach (var (part, button) in _partButtons)
            button.Pressed = part == _part;

        UpdateBodyUnderwear();
    }

    /// <summary>Shows the custom body's tick box on the underwear tabs.</summary>
    private void UpdateBodyUnderwear()
    {
        _bodyUnderwear.Visible = _showBodyUnderwear != null && CurrentSlot != UnderwearSlot.None;
        _bodyUnderwear.Pressed = _showBodyUnderwear == true;
        _garmentSettings.Visible = CurrentSlot != UnderwearSlot.None;
        _startShown.Pressed = (_hiddenUnderwear & CurrentSlot) == 0;
        _clearAll.Visible = CurrentSlot == UnderwearSlot.None && !_clearConfirm.Visible;
    }

    /// <summary>Rebuilds the tile grid for the selected body part; applied markings are lit and tinted.</summary>
    public void Populate(string filter)
    {
        SetClearConfirmVisible(false);
        SetupPartButtons();
        _grid.RemoveAllChildren();

        foreach (var proto in GridMarkings(_part, filter))
        {
            var applied = _current.TryGetMarking(proto.MarkingCategory, proto.ID, out var marking);
            var tile = new WolfgateMarkingTile(proto.ID, LocName(proto), proto.Sprites, _direction)
            {
                Pressed = applied,
            };
            if (applied && marking!.MarkingColors.Count > 0)
                tile.SetColors(proto.ResolveLinkedColors(marking.MarkingColors));
            var chosen = proto;
            tile.OnPressed += _ => Toggle(chosen);
            _grid.AddChild(tile);
        }

        UpdatePoints();
    }

    /// <summary>The markings of a body part that match the search, in the order the grid shows them.</summary>
    private IEnumerable<MarkingPrototype> GridMarkings(HumanoidVisualLayers part, string filter)
    {
        return PartMarkings(part).Where(m =>
                m.ID.Contains(filter, StringComparison.OrdinalIgnoreCase) ||
                LocName(m).Contains(filter, StringComparison.OrdinalIgnoreCase))
            .OrderBy(m => m.MarkingCategory != MarkingCategories.Chassis)
            .ThenBy(LocName);
    }

    /// <summary>
    /// Points left in every category the selected body part draws its markings from. The chassis is left out: it
    /// always holds one part per body part.
    /// </summary>
    private void UpdatePoints()
    {
        var categories = PartMarkings(_part)
            .Select(m => m.MarkingCategory)
            .Distinct()
            .Where(c => c != MarkingCategories.Chassis)
            .ToList();
        var counts = categories
            .Select(c => (category: c, left: _current.PointsLeft(c)))
            .Where(p => p.left != -1)
            .ToList();

        _points.Visible = counts.Count > 0;
        // A part that also draws from an unlimited category names the limited one, so its count isn't read as the part's.
        if (counts.Count == 1 && categories.Count == 1)
            _points.Text = Loc.GetString("marking-points-remaining", ("points", counts[0].left));
        else if (counts.Count > 0)
            _points.Text = string.Join("   ", counts.Select(p => Loc.GetString("wg-marking-points-category",
                ("category", Loc.GetString($"markings-category-{p.category}")), ("points", p.left))));
    }

    /// <summary>Puts a marking on or takes it off, as pressing its tile does.</summary>
    public void Toggle(MarkingPrototype proto)
    {
        if (_current.TryGetMarking(proto.MarkingCategory, proto.ID, out _))
            Remove(proto);
        else
            Add(proto);
    }

    private void Add(MarkingPrototype proto)
    {
        var category = proto.MarkingCategory;

        // A full category whose whole budget is one marking (an undergarment top or bottom, a tail) swaps that
        // marking for the new one in place, as the hair slot picker does, instead of refusing the pick.
        // A chassis holds one part per body part, so a new part takes the place of the one on its body part.
        var replaceAt = category == MarkingCategories.Chassis ? ChassisIndex(proto.BodyPart) : -1;
        if (replaceAt < 0 && _current.PointsLeft(category) == 0 && !Forced)
        {
            replaceAt = SingleSlotIndex(category);
            if (replaceAt < 0)
            {
                Populate(_search.Text);
                return;
            }
        }

        Put(proto, replaceAt);
    }

    /// <summary>
    /// Swaps a worn marking for the one before or after it in the grid, going round at the ends. Worn ones and those of
    /// other categories are skipped, since a swap has to cost the same points.
    /// </summary>
    /// <param name="step">1 for the next one, -1 for the one before.</param>
    public void Cycle(MarkingPrototype proto, int step)
    {
        var index = _current.FindIndexOf(proto.MarkingCategory, proto.ID);
        if (index < 0 || _current.Markings[proto.MarkingCategory][index].Forced)
            return;

        var choices = GridMarkings(Tab(proto), _search.Text)
            .Where(m => m.MarkingCategory == proto.MarkingCategory
                        && (m.ID == proto.ID || !_current.TryGetMarking(m.MarkingCategory, m.ID, out _)))
            .ToList();
        var at = choices.FindIndex(m => m.ID == proto.ID);
        // A marking the search leaves out goes to the first or the last of those it finds.
        var next = at < 0 && step < 0 ? choices.Count - 1 : at + step;
        if (choices.Count == 0 || choices.Count == 1 && at == 0)
            return;

        Put(choices[(next + choices.Count) % choices.Count], index);
    }

    /// <summary>Puts a marking on, in place of the one at an index of its category or, at -1, over the rest.</summary>
    private void Put(MarkingPrototype proto, int replaceAt)
    {
        var category = proto.MarkingCategory;
        Marking? replaced = replaceAt >= 0 ? _current.Markings[category][replaceAt] : null;
        var marking = proto.AsMarking();

        // Hair lives outside this set, so clone it in for the default colouring rules. The marking being replaced
        // is left out, as if it had been removed first.
        var withHair = new MarkingSet(_current);
        if (replaced != null)
            withHair.Remove(category, replaceAt);
        if (HairMarking != null)
            withHair.AddBack(MarkingCategories.Hair, HairMarking);
        if (FacialHairMarking != null)
            withHair.AddBack(MarkingCategories.FacialHair, FacialHairMarking);

        if (!_markingManager.MustMatchSkin(_species, proto.BodyPart, out _, _prototypeManager))
        {
            var colors = MarkingColoring.GetMarkingLayerColors(proto, CurrentSkinColor, CurrentEyeColor, withHair);
            if (replaced != null)
                KeepColors(proto, replaced, colors);

            // Linked sprites take their parent's colour, so the stored colours match what is drawn.
            colors = proto.ResolveLinkedColors(colors);
            for (var i = 0; i < colors.Count; i++)
                marking.SetColor(i, colors[i]);
        }
        else
        {
            for (var i = 0; i < proto.Sprites.Count; i++)
                marking.SetColor(i, CurrentSkinColor);
        }

        marking.Forced = Forced;
        // Replace keeps the points as they are: both markings count against the same single point.
        if (replaced != null)
            _current.Replace(category, replaceAt, marking);
        else
            _current.AddBack(category, marking);

        Populate(_search.Text);
        PopulateUsed();
        OnMarkingAdded?.Invoke(_current);
    }

    /// <summary>
    /// Index of the only marking counted in a full category whose whole budget is one marking, or -1 when the
    /// category is not such a single slot. Forced markings cost no points, so they are skipped.
    /// </summary>
    private int SingleSlotIndex(MarkingCategories category)
    {
        if (_current.PointsLeft(category) != 0 || !_current.Markings.TryGetValue(category, out var applied))
            return -1;

        var index = -1;
        for (var i = 0; i < applied.Count; i++)
        {
            if (applied[i].Forced)
                continue;

            if (index >= 0)
                return -1;

            index = i;
        }

        return index;
    }

    /// <summary>
    /// A swapped-in marking keeps the colours of the one it replaces, sprite by sprite, as a new hairstyle keeps the
    /// hair colour. Markings with forced colouring keep their own colours.
    /// </summary>
    private void KeepColors(MarkingPrototype proto, Marking replaced, List<Color> colors)
    {
        if (proto.ForcedColoring
            || !_markingManager.TryGetMarking(replaced, out var replacedProto)
            || replacedProto.ForcedColoring)
        {
            return;
        }

        for (var i = 0; i < colors.Count && i < replaced.MarkingColors.Count; i++)
            colors[i] = replaced.MarkingColors[i];
    }

    /// <summary>Index of the chassis part worn on a body part, or -1.</summary>
    private int ChassisIndex(HumanoidVisualLayers part)
    {
        if (!_current.Markings.TryGetValue(MarkingCategories.Chassis, out var applied))
            return -1;

        return applied.FindIndex(m => _markingManager.TryGetMarking(m, out var worn) && worn.BodyPart == part);
    }

    /// <summary>The chassis part the species wears on a body part by default, if it has a chassis.</summary>
    private MarkingPrototype? ChassisDefault(HumanoidVisualLayers part)
    {
        if (!_current.Points.TryGetValue(MarkingCategories.Chassis, out var points))
            return null;

        foreach (var id in points.DefaultMarkings)
        {
            if (_markingManager.Markings.TryGetValue(id, out var proto) && proto.BodyPart == part)
                return proto;
        }

        return null;
    }

    private void Remove(MarkingPrototype proto)
    {
        // A body part can't go without its chassis part: taking one off puts the default back.
        if (proto.MarkingCategory == MarkingCategories.Chassis && ChassisDefault(proto.BodyPart) is { } fallback)
        {
            if (fallback.ID != proto.ID)
                Add(fallback);
            else
                Populate(_search.Text);
            return;
        }

        _current.Remove(proto.MarkingCategory, proto.ID);
        Populate(_search.Text);
        PopulateUsed();
        OnMarkingRemoved?.Invoke(_current);
    }

    /// <summary>One card per applied marking on the selected body part; within a category the top card draws on top.</summary>
    public void PopulateUsed()
    {
        _applied.RemoveAllChildren();
        _appliedIcons.Clear();
        if (!IgnoreSpecies)
            _current.EnsureSpecies(_species, null, MismatchedParts, _markingManager);

        var any = false;
        foreach (var category in _allCategories)
        {
            if (_ignoreCategories.Contains(category))
                continue;

            var stack = new List<(Marking marking, MarkingPrototype proto)>();
            foreach (var marking in _current.GetReverseEnumerator(category))
            {
                if (!HiddenByServer(marking.MarkingId) && _markingManager.TryGetMarking(marking, out var proto) && Tab(proto) == _part)
                    stack.Add((marking, proto));
            }

            for (var i = 0; i < stack.Count; i++)
            {
                any = true;
                // Draw order only changes among markings on one layer, so the move buttons stop at that layer's ends;
                // the Special tab lists markings that borrow several.
                var part = stack[i].proto.BodyPart;
                var first = !stack.Take(i).Any(s => s.proto.BodyPart == part);
                var last = !stack.Skip(i + 1).Any(s => s.proto.BodyPart == part);
                _applied.AddChild(BuildAppliedCard(stack[i].marking, stack[i].proto, first, last));
            }
        }

        _appliedCard.Visible = any;
        if (any)
            InvalidateArrangeTree(_appliedCard);
        UpdatePoints();
    }

    /// <summary>
    /// The engine still arranges the card's list while the card is hidden, at zero height, and skips re-arranging a
    /// control whose rect is unchanged when it is shown again, so the rebuilt rows would stay stacked on one line.
    /// </summary>
    private static void InvalidateArrangeTree(Control control)
    {
        control.InvalidateArrange();
        foreach (var child in control.Children)
            InvalidateArrangeTree(child);
    }

    private Control BuildAppliedCard(Marking marking, MarkingPrototype proto, bool topmost, bool bottommost)
    {
        var icon = new WolfgateMarkingIcon(proto.Sprites, _direction);
        icon.SetColors(proto.ResolveLinkedColors(marking.MarkingColors));
        _appliedIcons.Add(icon);
        var name = new Label
        {
            Text = Loc.GetString(marking.Forced ? "marking-used-forced" : "marking-used",
                ("marking-name", LocName(proto)), ("marking-category", Loc.GetString($"markings-category-{proto.MarkingCategory}"))),
            HorizontalExpand = true,
            VerticalAlignment = VAlignment.Center,
        };
        var previous = new Button { ToolTip = Loc.GetString("wg-marking-previous"), StyleClasses = { StyleWolfgate.StyleClassLinkButton }, Disabled = marking.Forced };
        var next = new Button { ToolTip = Loc.GetString("wg-marking-next"), StyleClasses = { StyleWolfgate.StyleClassLinkButton }, Disabled = marking.Forced };
        WGFontAwesome.SetIcon(previous.Label, "caret-left");
        WGFontAwesome.SetIcon(next.Label, "caret-right");
        previous.OnPressed += _ => Cycle(proto, -1);
        next.OnPressed += _ => Cycle(proto, 1);
        var up = new Button { Text = Loc.GetString("wg-marking-up"), StyleClasses = { StyleWolfgate.StyleClassLinkButton }, Disabled = topmost };
        var down = new Button { Text = Loc.GetString("wg-marking-down"), StyleClasses = { StyleWolfgate.StyleClassLinkButton }, Disabled = bottommost };
        var remove = new Button { Text = Loc.GetString("wg-marking-remove"), StyleClasses = { StyleWolfgate.StyleClassLinkButton } };
        up.OnPressed += _ => Shift(proto, true);
        down.OnPressed += _ => Shift(proto, false);
        remove.OnPressed += _ => Remove(proto);

        var row = new BoxContainer
        {
            Orientation = LayoutOrientation.Horizontal,
            SeparationOverride = 8,
            Children = { icon, name },
        };

        // A marking with a shader of its own already draws the way it was made to.
        var glows = IsGlowing != null && proto.Shader == null;
        // One with several colours has a switch beside each instead.
        var glowsByColour = glows && !proto.ForcedColoring && MarkingGlowRules.OwnColors(proto).Count > 1;
        if (glows && !glowsByColour)
        {
            var glow = GlowSwitch("wg-marking-glow-tooltip", IsGlowing!(proto.ID));
            glow.OnToggled += args => OnGlowChanged?.Invoke(proto.ID, args.Pressed);
            row.AddChild(glow);
        }

        row.AddChild(previous);
        row.AddChild(next);
        row.AddChild(up);
        row.AddChild(down);
        row.AddChild(remove);

        var card = new BoxContainer { Orientation = LayoutOrientation.Vertical, SeparationOverride = 4 };
        card.AddChild(row);

        if (!proto.ForcedColoring)
        {
            var layers = GetMarkingStateNames(proto);
            // A sprite linked to another takes that sprite's colour, so only the unlinked ones get a picker.
            var ownColours = Enumerable.Range(0, proto.Sprites.Count).Count(j => !proto.IsColorLinked(j));
            for (var i = 0; i < proto.Sprites.Count && i < marking.MarkingColors.Count; i++)
            {
                if (proto.IsColorLinked(i))
                    continue;

                var layer = i;
                var picker = new WolfgateColorPicker { HorizontalExpand = true, Color = marking.MarkingColors[i] };
                picker.SelectorType = ColorSelectorSliders.ColorSelectorType.Hsv;
                picker.OnColorChanged += color =>
                {
                    Recolor(proto, layer, color);
                    if (_current.TryGetMarking(proto.MarkingCategory, proto.ID, out var updated))
                        icon.SetColors(updated.MarkingColors);
                };
                var caption = ownColours == 1
                    ? Loc.GetString("wg-marking-colour")
                    : Loc.GetString("wg-marking-layer-colour", ("layer", layers[i]));
                var heading = new BoxContainer { Orientation = LayoutOrientation.Horizontal, SeparationOverride = 8 };
                heading.AddChild(new Label { Text = caption, StyleClasses = { StyleWolfgate.StyleClassCreatorFieldLabel }, HorizontalExpand = true });
                if (glowsByColour)
                {
                    var glow = GlowSwitch("wg-marking-glow-color-tooltip", IsColorGlowing?.Invoke(proto, layer) == true);
                    glow.OnToggled += args => OnColorGlowChanged?.Invoke(proto, layer, args.Pressed);
                    heading.AddChild(glow);
                }

                card.AddChild(heading);
                card.AddChild(picker);
            }
        }

        var panel = new PanelContainer { StyleClasses = { StyleWolfgate.StyleClassCreatorCard }, HorizontalExpand = true };
        panel.AddChild(card);
        return panel;
    }

    private static Button GlowSwitch(string tooltip, bool on)
    {
        return new Button
        {
            Text = Loc.GetString("wg-marking-glow-toggle"),
            ToolTip = Loc.GetString(tooltip),
            ToggleMode = true,
            Pressed = on,
            VerticalAlignment = VAlignment.Center,
            StyleClasses = { StyleWolfgate.StyleClassCreatorToggle },
        };
    }

    /// <summary>
    /// Moves a marking past the next applied marking on the same body part within its category's draw order.
    /// Later entries draw on top, and entries on other body parts are stepped over since their order is irrelevant.
    /// </summary>
    private void Shift(MarkingPrototype proto, bool towardsTop)
    {
        var category = proto.MarkingCategory;
        if (!_current.Markings.TryGetValue(category, out var list))
            return;

        var index = _current.FindIndexOf(category, proto.ID);
        if (index < 0)
            return;

        var step = towardsTop ? 1 : -1;
        var target = -1;
        for (var i = index + step; i >= 0 && i < list.Count; i += step)
        {
            if (_markingManager.TryGetMarking(list[i], out var other) && Tab(other) == _part && other.BodyPart == proto.BodyPart)
            {
                target = i;
                break;
            }
        }
        if (target < 0)
            return;

        while (index != target)
        {
            if (step > 0)
                _current.ShiftRankDown(category, index);
            else
                _current.ShiftRankUp(category, index);
            index += step;
        }

        PopulateUsed();
        OnMarkingRankChange?.Invoke(_current);
    }

    private void Recolor(MarkingPrototype proto, int layer, Color color)
    {
        var category = proto.MarkingCategory;
        var index = _current.FindIndexOf(category, proto.ID);
        if (index < 0)
            return;

        var marking = new Marking(_current.Markings[category][index]);
        marking.SetColor(layer, color);

        // Keep linked sprites in step with the sprite they follow, so the tiles and the saved colours agree.
        var resolved = proto.ResolveLinkedColors(marking.MarkingColors);
        for (var i = 0; i < resolved.Count; i++)
            marking.SetColor(i, resolved[i]);
        _current.Replace(category, index, marking);

        foreach (var child in _grid.Children)
        {
            if (child is WolfgateMarkingTile { MarkingId: { } id } tile && id == proto.ID)
                tile.SetColors(marking.MarkingColors);
        }

        OnMarkingColorChange?.Invoke(_current);
    }

    private static string LocName(MarkingPrototype proto) => Loc.GetString($"marking-{proto.ID}");

    /// <summary>
    /// Display name per sprite layer. Most markings have no per-layer string - only about two thirds are
    /// translated - so an untranslated layer falls back to its readable state name rather than the raw key.
    /// </summary>
    private static List<string> GetMarkingStateNames(MarkingPrototype proto)
    {
        var result = new List<string>();
        foreach (var state in proto.Sprites)
        {
            switch (state)
            {
                case SpriteSpecifier.Rsi rsi:
                    result.Add(LayerName(proto.ID, rsi.RsiState));
                    break;
                case SpriteSpecifier.Texture texture:
                    result.Add(LayerName(proto.ID, texture.TexturePath.Filename));
                    break;
                default:
                    result.Add(proto.ID);
                    break;
            }
        }
        return result;
    }

    private static string LayerName(string markingId, string state)
    {
        return WolfgateMarkingNames.LayerName(markingId, state);
    }
}
