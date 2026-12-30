using System.Linq;
using System.Numerics;
using System.Text;
using Content.Client._WG.BodyRig;
using Content.Client._WG.Stylesheets;
using Content.Client.Humanoid;
using Content.Shared._NF.Bank;
using Content.Shared._WG.Augments;
using Content.Shared._WG.BodyRig;
using Content.Shared._WG.CyborgModules;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Preferences;
using Content.Shared.Traits;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client._WG.Augments.UI;

/// <summary>
/// The creator's Augments tab: the character as a doll whose parts are clicked to pick their limb, organs and implants,
/// each a card with its icon and price, with the loadout and what confirming it costs or pays back beside it. A custom
/// body is shown as it is drawn, with a list of its limbs for those that others cover.
/// </summary>
public sealed partial class WGAugmentEditor : BoxContainer
{
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IComponentFactory _factory = default!;
    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private IConfigurationManager _cfg = default!;

    /// <summary>Raised with the new choices and implants when the player changes one.</summary>
    public event Action<Dictionary<WGAugmentPlace, WGAugmentChoice>, HashSet<WGAugmentPick>>? OnAugmentsChanged;

    /// <summary>Raised with the style picked for a limb a trait puts in.</summary>
    public event Action<WGAugmentSlot, ProtoId<WGAugmentStylePrototype>>? OnTraitStyleChanged;

    /// <summary>Raised with the owned copies up for sale when the player adds or takes back one.</summary>
    public event Action<List<ProtoId<WGAugmentPrototype>>>? OnSalesChanged;

    /// <summary>Raised when the player confirms the purchase, which saves the profile.</summary>
    public event Action? OnConfirm;

    /// <summary>The width from which the tab has room for three columns.</summary>
    private const float WideWidth = 1030;
    private const float LoadoutIconSize = 28;
    private const float SideWidth = 310;

    private readonly WGAugmentTheme _theme = new();
    private readonly WGAugmentIcons _icons = new();
    private readonly BoxContainer _columns;
    private readonly PanelContainer _loadoutPanel;
    private readonly PanelContainer _billPanel;
    private readonly WGAugmentBackdrop _dollBlock;
    private readonly PanelContainer _partPanel;
    private readonly WGAugmentDoll _doll;
    private readonly OptionButton _limbs;
    private readonly List<WGAugmentPlace> _listed = new();
    private readonly Label _hint;
    private readonly Label _partTitle;
    private readonly ScrollContainer _partScroll;
    private readonly BoxContainer _part;
    private readonly BoxContainer _loadout;
    private readonly Label _buying;
    private readonly Control _refundRow;
    private readonly Label _refund;
    private readonly Label _total;
    private readonly Label _balance;
    private readonly Label _after;
    private readonly RichTextLabel _short;
    private readonly Button _confirm;

    private HumanoidCharacterProfile? _profile;
    private Dictionary<WGAugmentPlace, WGAugmentChoice> _choices = new();
    private HashSet<WGAugmentPick> _implants = new();
    private Dictionary<WGAugmentSlot, ProtoId<TraitPrototype>> _claimed = new();
    private EntityUid _dollEntity;
    private string? _dollSpecies;
    private WGAugmentPlace? _shownRegion;

    /// <summary>The character's custom body, once it is here.</summary>
    private WGAugmentBodyShape? _body;

    private BodyRigSystem? _bodies;
    private bool _wide;

    public WGAugmentEditor()
    {
        IoCManager.InjectDependencies(this);
        Orientation = LayoutOrientation.Vertical;
        SeparationOverride = 8;

        AddChild(_theme.Wrapped(Loc.GetString("wg-augments-intro", ("percent", WGAugmentRules.RefundPercent)), _theme.Muted));
        _columns = new BoxContainer { Orientation = LayoutOrientation.Horizontal, SeparationOverride = 10, VerticalExpand = true };
        AddChild(_columns);

        var loadout = new BoxContainer { Orientation = LayoutOrientation.Vertical, SeparationOverride = 4 };
        loadout.AddChild(Title(Loc.GetString("wg-augments-loadout")));
        loadout.AddChild(_theme.Rule());
        _loadout = new BoxContainer { Orientation = LayoutOrientation.Vertical, SeparationOverride = 2 };
        loadout.AddChild(new ScrollContainer { VerticalExpand = true, HScrollEnabled = false, Children = { _loadout } });
        _loadoutPanel = Panel(loadout);
        _loadoutPanel.VerticalExpand = true;
        _loadoutPanel.SizeFlagsStretchRatio = 1;

        var bill = new BoxContainer { Orientation = LayoutOrientation.Vertical, SeparationOverride = 3 };
        bill.AddChild(BillRow("wg-augments-bill-buying", _theme.Price, out _buying));
        bill.AddChild(_refundRow = BillRow("wg-augments-bill-refund", _theme.Good, out _refund));
        bill.AddChild(_theme.Rule());
        bill.AddChild(BillRow("wg-augments-bill-total", _theme.Text, out _total, true));
        bill.AddChild(BillRow("wg-augments-bill-balance", _theme.Muted, out _balance));
        bill.AddChild(BillRow("wg-augments-bill-after", _theme.Muted, out _after));
        _short = _theme.Wrapped(Loc.GetString("wg-augments-short"), _theme.Bad);
        bill.AddChild(_short);
        _confirm = new Button
        {
            Text = Loc.GetString("wg-augments-confirm"),
            Margin = new Thickness(0, 6, 0, 0),
            MinHeight = 36,
            StyleClasses = { StyleWolfgate.StyleClassCreatorPrimary },
        };
        _confirm.OnPressed += _ => OnConfirm?.Invoke();
        bill.AddChild(_confirm);
        _billPanel = Panel(bill);

        // The plate fills its column, the doll in its middle and the hovered part's name along its foot.
        _doll = new WGAugmentDoll
        {
            HorizontalAlignment = HAlignment.Center,
            VerticalAlignment = VAlignment.Center,
            Margin = new Thickness(10, 10, 10, 30),
            HoverColor = _theme.Text,
            SelectedColor = _theme.Accent,
        };
        _doll.OnRegionHovered += _ => UpdateHint();
        _doll.OnRegionPressed += _ => RebuildPart();
        _hint = _theme.Label(string.Empty, _theme.Muted, _theme.Heading);
        _hint.HorizontalAlignment = HAlignment.Center;
        _hint.VerticalAlignment = VAlignment.Bottom;
        _hint.Margin = new Thickness(0, 0, 0, 8);
        _limbs = new OptionButton
        {
            HorizontalAlignment = HAlignment.Center,
            VerticalAlignment = VAlignment.Top,
            Margin = new Thickness(0, 8, 0, 0),
            Visible = false,
        };
        _limbs.OnItemSelected += args =>
        {
            _doll.Selected = _listed[args.Id - 1];
            RebuildPart();
        };
        _dollBlock = new WGAugmentBackdrop(_theme) { VerticalExpand = true, Children = { _doll, _hint, _limbs } };

        var part = new BoxContainer { Orientation = LayoutOrientation.Vertical, SeparationOverride = 4 };
        _partTitle = Title(string.Empty);
        part.AddChild(_partTitle);
        part.AddChild(BioFilter());
        part.AddChild(_theme.Rule());
        _part = new BoxContainer { Orientation = LayoutOrientation.Vertical, SeparationOverride = 4 };
        _partScroll = new ScrollContainer { VerticalExpand = true, HScrollEnabled = false, Children = { _part } };
        part.AddChild(_partScroll);
        _partPanel = Panel(part);
        _partPanel.HorizontalExpand = true;
        _partPanel.VerticalExpand = true;
        _partPanel.SizeFlagsStretchRatio = 2;

        Lay(true);
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        UpdateLiveBio();
        if (Width > 0 && Width >= WideWidth != _wide)
            Lay(!_wide);
    }

    /// <summary>
    /// Places the blocks: the loadout and bill, the doll, then the part where there is room for three columns; else
    /// the doll over the bill beside the part over the loadout.
    /// </summary>
    private void Lay(bool wide)
    {
        _wide = wide;
        _loadoutPanel.Orphan();
        _billPanel.Orphan();
        _dollBlock.Orphan();
        _partPanel.Orphan();
        _columns.RemoveAllChildren();

        if (wide)
        {
            _columns.AddChild(Stack(_loadoutPanel, _billPanel, SideWidth));
            _columns.AddChild(_dollBlock);
            _columns.AddChild(_partPanel);
        }
        else
        {
            _columns.AddChild(Stack(_dollBlock, _billPanel, null));
            _columns.AddChild(Stack(_partPanel, _loadoutPanel, null));
        }
    }

    /// <summary>Two blocks, one over the other; with no width given the column takes the room left over.</summary>
    private static BoxContainer Stack(Control top, Control bottom, float? width)
    {
        var stack = new BoxContainer { Orientation = LayoutOrientation.Vertical, SeparationOverride = 10, Children = { top, bottom } };
        if (width is { } set)
            stack.SetWidth = set;
        else
            stack.HorizontalExpand = top.HorizontalExpand;
        return stack;
    }

    /// <summary>One of the tab's framed blocks, in the creator's card.</summary>
    private static PanelContainer Panel(Control content)
    {
        return new PanelContainer { StyleClasses = { StyleWolfgate.StyleClassCreatorCard }, Children = { content } };
    }

    private static Label Title(string text)
    {
        return new Label { Text = text, StyleClasses = { StyleWolfgate.StyleClassCreatorCardTitle } };
    }

    /// <summary>Shows a profile: its doll, its loadout and the selected part's choices.</summary>
    public void SetProfile(HumanoidCharacterProfile profile)
    {
        if (_profile == null || _profile.BioAugments != profile.BioAugments)
            _biological = profile.BioAugments.Length > 0 || profile.BioOrder.Count > 0;
        _profile = profile;
        _choices = new Dictionary<WGAugmentPlace, WGAugmentChoice>(profile.Augments);
        _implants = new HashSet<WGAugmentPick>(profile.AugmentImplants);
        _claimed = WGAugmentRules.ClaimedSlots(profile.TraitPreferences, _proto);

        UpdateBody();
        UpdateDoll();
        RebuildLoadout();
        RebuildPart();
    }

    protected override void EnteredTree()
    {
        base.EnteredTree();
        if (_entities.TrySystem(out _bodies))
            _bodies.BodyLoaded += OnBodyLoaded;

        if (_profile != null)
            SetProfile(_profile);
    }

    protected override void ExitedTree()
    {
        base.ExitedTree();
        if (_bodies != null)
            _bodies.BodyLoaded -= OnBodyLoaded;

        _bodies = null;
        DeleteDoll();
    }

    private void OnBodyLoaded(string hash)
    {
        if (_profile?.BodyRig == hash)
            SetProfile(_profile);
    }

    /// <summary>Takes the layout of the character's custom body if it is here, else that of a humanoid.</summary>
    private void UpdateBody()
    {
        if (!IsInsideTree)
            return;

        if (_profile?.BodyRig is not { } key || _bodies == null || !_bodies.TryGetBody(key, out var rig))
            _body = null;
        else if (_body?.Rig != rig)
            _body = new WGAugmentBodyShape(rig);

        _doll.SetBody(_body);
        if (_doll.Selected is { } selected && !Has(selected) && !Places().Contains(selected))
            _doll.Selected = null;
    }

    /// <summary>Whether the character's body has a region.</summary>
    private bool Has(WGAugmentPlace region)
    {
        return _body?.Parts.ContainsKey(region) ?? WGAugmentRegions.IsHumanoid(region);
    }

    /// <summary>Whether the character's body is known to lack a region. A custom body has to be here to tell.</summary>
    private bool Lacks(WGAugmentPlace region)
    {
        return !Has(region) && (_body != null || _profile?.BodyRig == null);
    }

    /// <summary>The regions augments are picked for.</summary>
    private IEnumerable<WGAugmentPlace> Places()
    {
        foreach (var place in _choices.Keys)
        {
            yield return WGAugmentRegions.Of(place);
        }

        foreach (var pick in _implants)
        {
            if (_proto.TryIndex(pick.Augment, out var implant))
                yield return WGAugmentRegions.Of(new WGAugmentPlace(implant.Slot, pick.Index));
        }
    }

    /// <summary>Lists a custom body's limbs to pick from, and those it lacks that augments are picked for.</summary>
    private void UpdateLimbs()
    {
        _listed.Clear();
        _limbs.Clear();
        var lacking = Places().Where(place => !Has(place)).Distinct().ToList();
        _limbs.Visible = !_biological && (_body != null || lacking.Count > 0);
        _doll.Margin = new Thickness(10, _limbs.Visible ? 44 : 10, 10, 30);
        if (!_limbs.Visible)
            return;

        IEnumerable<WGAugmentPlace> regions = _body != null ? _body.Parts.Keys : WGAugmentRegions.HitOrder;
        _listed.AddRange(regions.Concat(lacking).OrderBy(WGAugmentRegions.Order).ThenBy(region => region.Index));
        _limbs.AddItem(Loc.GetString("wg-augments-pick-limb"), 0);
        _limbs.SetItemDisabled(0, true);
        for (var i = 0; i < _listed.Count; i++)
        {
            _limbs.AddItem(Where(_listed[i]), i + 1);
        }

        _limbs.SelectId(_doll.Selected is { } selected ? _listed.IndexOf(selected) + 1 : 0);
    }

    /// <summary>Spawns the species' doll if it changed, and dresses it in the profile with no clothes on.</summary>
    private void UpdateDoll()
    {
        if (_profile == null || !IsInsideTree)
            return;

        string species = _proto.HasIndex<SpeciesPrototype>(_profile.Species)
            ? (string) _profile.Species
            : (string) SharedHumanoidAppearanceSystem.DefaultSpecies;
        if (_dollSpecies != species || !_entities.EntityExists(_dollEntity))
        {
            DeleteDoll();
            _dollEntity = _entities.Spawn(_proto.Index<SpeciesPrototype>(species).DollPrototype, MapCoordinates.Nullspace);
            _dollSpecies = species;
            _doll.SetEntity(_dollEntity);
        }

        _entities.System<HumanoidAppearanceSystem>().LoadProfile(_dollEntity, _profile);
    }

    private void DeleteDoll()
    {
        _doll.SetEntity(null);
        if (_dollEntity.IsValid())
            _entities.DeleteEntity(_dollEntity);
        _dollEntity = EntityUid.Invalid;
        _dollSpecies = null;
    }

    private void UpdateHint()
    {
        var region = _doll.Hovered ?? _doll.Selected;
        _hint.Text = _biological ? Loc.GetString("wg-bio-whole-body")
            : region is { } shown ? RegionName(shown) : Loc.GetString("wg-augments-pick");
    }

    private void Changed()
    {
        OnAugmentsChanged?.Invoke(new Dictionary<WGAugmentPlace, WGAugmentChoice>(_choices),
            new HashSet<WGAugmentPick>(_implants));
    }

    #region Loadout

    private void RebuildLoadout()
    {
        _loadout.RemoveAllChildren();
        if (_profile == null)
            return;

        var quote = BioQuote(_profile);
        var any = BioLoadout(_profile, quote);
        foreach (var (place, choice) in _choices.OrderBy(c => WGAugmentRegions.Order(WGAugmentRegions.Of(c.Key))).ThenBy(c => c.Key))
        {
            if (_proto.TryIndex(choice.Augment, out var augment))
            {
                _loadout.AddChild(LoadoutRow(place, augment));
                any = true;
            }
        }

        foreach (var pick in _implants.OrderBy(i => i.Augment.Id).ThenBy(i => i.Index))
        {
            if (_proto.TryIndex(pick.Augment, out var implant))
            {
                _loadout.AddChild(LoadoutRow(new WGAugmentPlace(implant.Slot, pick.Index), implant));
                any = true;
            }
        }

        foreach (var unfitted in WGAugmentRules.Unfitted(_profile, _proto))
        {
            _loadout.AddChild(UnpickedRow(unfitted,
                Loc.GetString("wg-augments-unfitted", ("name", Named(unfitted))),
                Loc.GetString("wg-augments-owned"),
                _theme.Good,
                false));
            any = true;
        }

        var given = WGAugmentRules.Sold(_profile, _proto);
        foreach (var (sold, back) in given)
        {
            // One kept from a round was never paid for, so it is scrapped for nothing.
            _loadout.AddChild(UnpickedRow(sold,
                Loc.GetString(back > 0 ? "wg-augments-sold" : "wg-augments-scrapped", ("name", Named(sold))),
                back > 0 ? "+" + BankSystemExtensions.ToSpesoString(back) : Loc.GetString("wg-augments-no-refund"),
                back > 0 ? _theme.Good : _theme.Bad,
                true));
            any = true;
        }

        if (!any)
            _loadout.AddChild(_theme.Label(Loc.GetString("wg-augments-loadout-empty"), _theme.Faint));

        var due = WGAugmentRules.Due(_profile, _proto) + (quote?.Credits ?? 0);
        var refund = given.Sum(sold => sold.Refund);
        var net = due - refund;
        // The modules on the tab's other page come out of the same account.
        var after = _profile.BankBalance - net - WGCyborgModuleRules.Net(_profile, _proto);
        _buying.Text = BankSystemExtensions.ToSpesoString(due);
        _refund.Text = Negative(refund);
        _refundRow.Visible = refund > 0;
        _total.Text = Signed(net);
        _total.FontColorOverride = net > 0 ? _theme.Price : net < 0 ? _theme.Good : _theme.Text;
        _balance.Text = BankSystemExtensions.ToSpesoString(_profile.BankBalance);
        _after.Text = Signed(after);
        _after.FontColorOverride = after < 0 ? _theme.Bad : _theme.Muted;
        var pending = _profile.BioOrder.Count > 0;
        _short.Visible = after < 0;
        if (_short.Visible)
            _short.SetMessage(pending
                ? Loc.GetString("wg-bio-short-thalers", ("missing", -after))
                : Loc.GetString("wg-augments-short"), _theme.Bad);
        _confirm.Disabled = pending
            ? BioLocked || quote == null || !quote.CoversChemicals(_profile) || after < 0
            : due == 0 && given.Count == 0;
    }

    /// <summary>An augment in the loadout; clicking it opens its part.</summary>
    private Control LoadoutRow(WGAugmentPlace place, WGAugmentPrototype augment)
    {
        var (price, color) = PriceText(augment, place.Index);
        var row = new WGAugmentRowButton(_theme.Row, _theme.RowHover, _theme.RowHover, _theme.Row);
        row.AddChild(LoadoutEntry(_icons.Of(augment), false, Named(augment), Where(place), price, color));
        row.OnPressed += _ =>
        {
            _doll.Selected = WGAugmentRegions.Of(place);
            ShowBio(false);
        };
        return row;
    }

    /// <summary>An owned augment the character doesn't pick, with a button that puts it up for sale or keeps it.</summary>
    private Control UnpickedRow(WGAugmentPrototype augment, string name, string amount, Color color, bool selling)
    {
        var row = new PanelContainer { PanelOverride = _theme.Row, HorizontalExpand = true };
        row.AddChild(LoadoutEntry(_icons.Of(augment), true, name, SlotName(augment.Slot), amount, color));
        var sale = new Button
        {
            Text = Loc.GetString(selling ? "wg-augments-keep" : "wg-augments-sell"),
            ToolTip = Loc.GetString(selling ? "wg-augments-keep-tooltip" : "wg-augments-sell-tooltip"),
            VerticalAlignment = VAlignment.Center,
        };
        sale.OnPressed += _ => SetSale(augment.ID, !selling);
        return new BoxContainer { Orientation = LayoutOrientation.Horizontal, SeparationOverride = 4, Children = { row, sale } };
    }

    private void SetSale(ProtoId<WGAugmentPrototype> augment, bool selling)
    {
        if (_profile == null)
            return;

        var sales = _profile.AugmentSales.ToList();
        if (selling)
            sales.Add(augment);
        else
            sales.Remove(augment);

        OnSalesChanged?.Invoke(sales);
    }

    private Control LoadoutEntry(IReadOnlyList<WGAugmentIconLayer> icon, bool gone, string name, string where, string amount, Color amountColor)
    {
        var text = new BoxContainer
        {
            Orientation = LayoutOrientation.Vertical,
            VerticalAlignment = VAlignment.Center,
            MouseFilter = MouseFilterMode.Ignore,
        };
        text.AddChild(_theme.WrappedName(name, gone ? _theme.Muted : _theme.Text, false));

        // Where it sits and what it costs share the second line, so the name has the whole first.
        var second = new BoxContainer { Orientation = LayoutOrientation.Horizontal, MouseFilter = MouseFilterMode.Ignore };
        var slot = _theme.Label(where, _theme.Faint, small: true);
        slot.HorizontalExpand = true;
        slot.VerticalAlignment = VAlignment.Center;
        second.AddChild(slot);
        second.AddChild(_theme.Label(amount, amountColor, _theme.Amount));
        text.AddChild(second);
        return new WGAugmentEntry(_theme.Icon(icon, LoadoutIconSize, gone), text);
    }

    /// <summary>A line of the bill: what it is on the left, the amount on the right.</summary>
    private Control BillRow(string label, Color color, out Label amount, bool total = false)
    {
        var row = new BoxContainer { Orientation = LayoutOrientation.Horizontal };
        var name = _theme.Label(Loc.GetString(label), total ? _theme.Text : _theme.Muted, total ? _theme.Name : null);
        name.HorizontalExpand = true;
        name.VerticalAlignment = VAlignment.Center;
        row.AddChild(name);
        amount = _theme.Label(string.Empty, color, total ? _theme.Total : _theme.Amount);
        row.AddChild(amount);
        return row;
    }

    #endregion

    #region Part

    /// <summary>Lists the selected region's choices: each slot's options, a limb's style, and the part's implants.</summary>
    private void RebuildPart()
    {
        _part.RemoveAllChildren();
        _bioButton.Pressed = _biological;
        _cyberButton.Pressed = !_biological;
        _doll.MouseFilter = _biological ? MouseFilterMode.Ignore : MouseFilterMode.Stop;
        UpdateHint();
        UpdateLimbs();
        if (_shownRegion != _doll.Selected)
        {
            _shownRegion = _doll.Selected;
            _partScroll.SetScrollValue(Vector2.Zero);
        }

        if (_profile == null)
            return;
        if (_biological)
        {
            _partTitle.Text = Loc.GetString("wg-bio-whole-body");
            AddBiological(_profile);
            return;
        }

        _partTitle.Text = Loc.GetString("wg-augments-cyberware");
        if (_profile.BioAugments.Length > 0 || _profile.BioOrder.Count > 0)
        {
            _part.AddChild(_theme.Wrapped(Loc.GetString("wg-bio-remove-dna"), _theme.Bad));
            return;
        }
        if (_doll.Selected is not { } region)
        {
            _part.AddChild(_theme.Label(Loc.GetString("wg-augments-pick"), _theme.Faint));
            return;
        }

        _partTitle.Text = RegionName(region);
        if (Lacks(region))
        {
            AddLeftBehind(region);
            return;
        }

        var any = false;
        var slots = WGAugmentRegions.Slots(region);
        var custom = _profile.BodyRig != null;
        foreach (var slot in slots)
        {
            var place = new WGAugmentPlace(slot, region.Index);
            var claimed = WGAugmentRules.Claims(_claimed, place);
            var augments = WGAugmentRules.AugmentsFor(_profile.Species, slot, _proto, _factory, _profile.Biotype, custom);
            if (!claimed && augments.Count == 0)
                continue;

            any = true;
            // A region of one slot already has the slot's name as its title.
            if (slots.Length > 1)
                _part.AddChild(_theme.Section(SlotName(slot)));

            if (claimed)
            {
                var trait = _claimed[slot];
                var name = _proto.TryIndex(trait, out var traitProto) ? Loc.GetString(traitProto.Name) : trait.Id;
                _part.AddChild(_theme.Label(Loc.GetString("wg-augments-claimed", ("trait", name)), _theme.Faint));
                if (_body == null)
                    AddStyleRow(slot, WGAugmentRules.TraitStyle(_profile, slot), style => OnTraitStyleChanged?.Invoke(slot, style));
                continue;
            }

            AddSlotOptions(place, augments);
        }

        var implants = WGAugmentRules.ImplantsFor(_profile.Species, region.Slot, _proto, _factory, _profile.Biotype, custom);
        if (implants.Count > 0)
        {
            any = true;
            AddImplants(region, implants);
        }

        if (!any)
            _part.AddChild(_theme.Label(Loc.GetString("wg-augments-nothing"), _theme.Faint));
    }

    /// <summary>Lists what is picked for a limb this body lacks, to be taken off and picked elsewhere or sold.</summary>
    private void AddLeftBehind(WGAugmentPlace region)
    {
        _part.AddChild(_theme.Wrapped(Loc.GetString("wg-augments-not-on-body"), _theme.Bad));
        var slots = WGAugmentRegions.Slots(region);
        foreach (var slot in slots)
        {
            var place = new WGAugmentPlace(slot, region.Index);
            if (_choices.TryGetValue(place, out var choice) && _proto.TryIndex(choice.Augment, out var picked))
                Add(picked, () => _choices.Remove(place));
        }

        foreach (var pick in _implants.Where(pick => pick.Index == region.Index).ToList())
        {
            if (_proto.TryIndex(pick.Augment, out var implant) && slots.Contains(implant.Slot))
                Add(implant, () => _implants.Remove(pick));
        }

        void Add(WGAugmentPrototype augment, Action remove)
        {
            var (price, color) = PriceText(augment, region.Index);
            var info = new WGAugmentCardInfo(_icons.Of(augment), Named(augment), WGAugmentRules.Description(augment, _proto), null, price, color);
            _part.AddChild(WGAugmentCard.Create(_theme, info, true, false, () =>
            {
                remove();
                Changed();
            }));
        }
    }

    private void AddSlotOptions(WGAugmentPlace place, List<WGAugmentPrototype> augments)
    {
        var slot = place.Slot;
        _choices.TryGetValue(place, out var current);
        var picked = augments.FirstOrDefault(a => a.ID == current.Augment.Id);

        var natural = new WGAugmentCardInfo(_icons.Natural(_profile!, slot), Loc.GetString("wg-augments-none"), null, null, string.Empty, _theme.Muted);
        _part.AddChild(WGAugmentCard.Create(_theme, natural, picked == null, false, () =>
        {
            _choices.Remove(place);
            Changed();
        }));

        foreach (var augment in augments)
        {
            var (price, color) = PriceText(augment, place.Index, augment == picked);
            var info = new WGAugmentCardInfo(_icons.Of(augment),
                Named(augment),
                WGAugmentRules.Description(augment, _proto),
                null,
                price,
                color);
            _part.AddChild(WGAugmentCard.Create(_theme, info, augment == picked, false, () =>
            {
                _choices[place] = new WGAugmentChoice(augment.ID, current.Style);
                Changed();
            }));
        }

        // A custom body's art is all its own: styles don't show on it.
        if (picked is not { Styled: true } || _body != null)
            return;

        AddStyleRow(slot, current.Style, style =>
        {
            _choices[place] = new WGAugmentChoice(picked.ID, style);
            Changed();
        });
    }

    /// <summary>The row that picks the style of a slot's limb.</summary>
    private void AddStyleRow(WGAugmentSlot slot, ProtoId<WGAugmentStylePrototype>? current, Action<ProtoId<WGAugmentStylePrototype>> pick)
    {
        var styles = WGAugmentRules.StylesFor(slot, _proto);
        var entries = new List<(IReadOnlyList<WGAugmentIconLayer> Icon, string Name)>();
        foreach (var style in styles)
        {
            var icon = style.Natural && _profile != null ? _icons.Natural(_profile, slot) : _icons.Of(style, slot);
            entries.Add((icon, Loc.GetString(style.Name)));
        }

        var row = new BoxContainer { Orientation = LayoutOrientation.Horizontal, SeparationOverride = 8, Margin = new Thickness(0, 2, 0, 0) };
        var label = _theme.Label(Loc.GetString("wg-augments-style"), _theme.Muted, _theme.Heading);
        label.VerticalAlignment = VAlignment.Center;
        row.AddChild(label);
        var picker = new WGAugmentStylePicker(_theme, entries, styles.FindIndex(s => s.ID == current?.Id));
        picker.OnPicked += index => pick(styles[index].ID);
        row.AddChild(picker);
        _part.AddChild(row);
    }

    /// <summary>The part's implants, each toggled on or off, greyed when the part can't take it.</summary>
    private void AddImplants(WGAugmentPlace host, List<WGAugmentPrototype> implants)
    {
        WGAugmentPlace? above = _body == null ? null : WGAugmentLayout.Above(_body.Rig, _body.Parts, host);
        var spareHands = _body != null && _cfg.GetCVar(BodyRigCVars.ShapeStats) ? WGAugmentLayout.SpareHands(_body.Rig) : 0;
        var slots = WGAugmentRules.ImplantSlots(host, _choices, _claimed, _proto, _body != null, above, spareHands);
        var synthetic = WGAugmentRules.Synthetic(_profile!.Species,
            host,
            _choices,
            _claimed,
            _proto,
            _factory,
            _profile.Biotype,
            _body != null,
            above);
        var used = implants.Count(i => _implants.Contains(new WGAugmentPick(i.ID, host.Index)));
        _part.AddChild(_theme.Section(Loc.GetString("wg-augments-implants", ("used", used), ("slots", slots)), new Pips(used, slots, _theme.Accent, _theme.Faint)));
        if (spareHands > 0 && host.Slot == WGAugmentSlot.Chest)
            _part.AddChild(_theme.Wrapped(Loc.GetString("wg-augments-spare-hands"), _theme.Muted));
        if (used > slots)
            _part.AddChild(_theme.Wrapped(Loc.GetString("wg-augments-over-room", ("count", used - slots)), _theme.Bad));

        foreach (var implant in implants)
        {
            var pick = new WGAugmentPick(implant.ID, host.Index);
            var installed = _implants.Contains(pick);
            string? blocked = null;
            if (!WGAugmentRules.HostFits(implant, synthetic))
                blocked = Loc.GetString(implant.Host == WGAugmentHost.Synthetic ? "wg-augments-needs-synthetic" : "wg-augments-needs-organic");
            else if (!installed && used >= slots)
                blocked = Loc.GetString("wg-augments-no-room");
            else if (!installed && ExclusiveTaken(pick, implant))
                blocked = Loc.GetString("wg-augments-exclusive");

            var (price, color) = PriceText(implant, host.Index, installed);
            var info = new WGAugmentCardInfo(_icons.Of(implant),
                Named(implant),
                WGAugmentRules.Description(implant, _proto),
                blocked,
                price,
                color);
            _part.AddChild(WGAugmentCard.Create(_theme, info, installed, blocked != null && !installed, () =>
            {
                if (!_implants.Remove(pick))
                    _implants.Add(pick);
                Changed();
            }));
        }
    }

    /// <summary>Whether another implant of the same exclusive group is already fitted anywhere on the body.</summary>
    private bool ExclusiveTaken(WGAugmentPick pick, WGAugmentPrototype implant)
    {
        return implant.Exclusive is { } group
            && _implants.Any(taken => taken != pick && _proto.TryIndex(taken.Augment, out var other) && other.Exclusive == group);
    }

    /// <summary>A square for each implant slot of a part, filled for the ones in use.</summary>
    private sealed class Pips : Control
    {
        private const float Pip = 8;
        private const float Gap = 3;

        private readonly int _used;
        private readonly int _slots;
        private readonly Color _full;
        private readonly Color _empty;

        public Pips(int used, int slots, Color full, Color empty)
        {
            _full = full;
            _empty = empty;
            _used = used;
            _slots = Math.Max(slots, 0);
            SetSize = new Vector2(Math.Max(_slots * (Pip + Gap) - Gap, 0), Pip);
            VerticalAlignment = VAlignment.Center;
            MouseFilter = MouseFilterMode.Ignore;
        }

        protected override void Draw(DrawingHandleScreen handle)
        {
            base.Draw(handle);
            for (var i = 0; i < _slots; i++)
            {
                var box = UIBox2.FromDimensions(i * (Pip + Gap) * UIScale, 0, Pip * UIScale, Pip * UIScale);
                if (i < _used)
                    handle.DrawRect(box, _full);
                else
                    handle.DrawRect(box, _empty, filled: false);
            }
        }
    }

    #endregion

    #region Text

    /// <summary>
    /// What an augment costs this character: free, owned, or its price. Each copy it owns covers one it picked, the
    /// first limbs first; the next is for one not picked yet.
    /// </summary>
    private (string Text, Color Color) PriceText(WGAugmentPrototype augment, byte index, bool picked = true)
    {
        if (augment.Price <= 0)
            return (Loc.GetString("wg-augments-free"), _theme.Muted);

        var copies = _choices.Where(c => c.Value.Augment == augment.ID).Select(c => c.Key.Index)
            .Concat(_implants.Where(i => i.Augment == augment.ID).Select(i => i.Index));
        var before = picked ? copies.Count(i => i < index) : copies.Count();
        if (_profile != null && before < _profile.AugmentUnlocks.Count(u => u == augment.ID))
            return (Loc.GetString("wg-augments-owned"), _theme.Good);
        return (BankSystemExtensions.ToSpesoString(augment.Price), _theme.Price);
    }

    /// <summary>The augment's name with a capital; one taken from its entity starts in lower case.</summary>
    private string Named(WGAugmentPrototype augment)
    {
        var name = WGAugmentRules.Name(augment, _proto);
        return name.Length == 0 ? name : name[..1].ToUpperInvariant() + name[1..];
    }

    private static string Negative(int amount)
    {
        return "-" + BankSystemExtensions.ToSpesoString(amount);
    }

    private static string Signed(int amount)
    {
        return amount < 0 ? Negative(-amount) : BankSystemExtensions.ToSpesoString(amount);
    }

    private string RegionName(WGAugmentPlace region)
    {
        return region.Slot == WGAugmentSlot.Chest ? Loc.GetString("wg-augments-torso") : PlaceName(region);
    }

    /// <summary>A place's name: that of the part a custom body has there if no other limb has it, else its slot's and number.</summary>
    private string PlaceName(WGAugmentPlace place)
    {
        if (_body != null
            && WGAugmentLayout.IsLimb(place.Slot)
            && _body.Parts.TryGetValue(place, out var part)
            && _body.Rig.Parts[part].Name is { Length: > 0 } name
            && _body.Parts.Values.Count(other => _body.Rig.Parts[other].Name == name) == 1)
            return name;

        var several = place.Index > 0 || _body != null && _body.Parts.ContainsKey(new WGAugmentPlace(place.Slot, 1));
        return several
            ? Loc.GetString("wg-augments-limb", ("limb", SlotName(place.Slot)), ("number", place.Index + 1))
            : SlotName(place.Slot);
    }

    /// <summary>A place's name in a list, with a note if this body has no such limb.</summary>
    private string Where(WGAugmentPlace place)
    {
        var name = PlaceName(place);
        return Lacks(WGAugmentRegions.Of(place)) ? Loc.GetString("wg-augments-limb-missing", ("limb", name)) : name;
    }

    /// <summary>The slot's name as players read it.</summary>
    internal static string SlotName(WGAugmentSlot slot)
    {
        return Loc.GetString("wg-augment-slot-" + SlotKey(slot));
    }

    /// <summary>The slot's name in kebab case, as its Fluent key ends: LeftHand is left-hand.</summary>
    private static string SlotKey(WGAugmentSlot slot)
    {
        var name = slot.ToString();
        var key = new StringBuilder();
        for (var i = 0; i < name.Length; i++)
        {
            if (i > 0 && char.IsUpper(name[i]))
                key.Append('-');
            key.Append(char.ToLowerInvariant(name[i]));
        }

        return key.ToString();
    }

    #endregion
}
