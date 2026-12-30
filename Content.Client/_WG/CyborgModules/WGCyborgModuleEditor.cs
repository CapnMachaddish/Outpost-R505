using System.Linq;
using System.Numerics;
using Content.Client._WG.Augments.UI;
using Content.Client._WG.FontAwesome;
using Content.Client._WG.Stylesheets;
using Content.Shared._NF.Bank;
using Content.Shared._WG.Augments;
using Content.Shared._WG.CyborgModules;
using Content.Shared.Preferences;
using Content.Shared.Silicons.Borgs;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Prototypes;

namespace Content.Client._WG.CyborgModules;

/// <summary>
/// The Cyborg Modules page: a card for every module on sale, the ones the character starts with in the order they go in,
/// and the bill. What fits is shown for one cyborg type at a time. With less room, the cards go down to a line, then the
/// start modules go under them and the bill in a bar at the foot, which stays in view.
/// </summary>
public sealed partial class WGCyborgModuleEditor : BoxContainer
{
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IComponentFactory _factory = default!;

    private const float SmallIcon = 28;
    private const float BriefIcon = 22;
    private const float ButtonWidth = 100;
    private const float BriefButtonWidth = 80;

    /// <summary>The page width from which the start modules and the bill have a column of their own.</summary>
    private const float ColumnsWidth = 700;

    /// <summary>The page width from which a card shows what its module does.</summary>
    private const float CardsWidth = 820;

    /// <summary>Under this page width nothing but a name and a button fits on a line.</summary>
    private const float TightWidth = 360;

    /// <summary>The least height of the module list, two one-line cards. In a low window it gives way to the bill down to that.</summary>
    private const float CardsHeight = 75;

    private const float TooltipWidth = 400;

    /// <summary>Raised with the modules switched on, those to buy and those to sell when the player changes one.</summary>
    public event Action<List<ProtoId<WGCyborgModulePrototype>>, List<ProtoId<WGCyborgModulePrototype>>, List<ProtoId<WGCyborgModulePrototype>>>? OnChanged;

    /// <summary>Raised when the player confirms the purchase, which saves the profile.</summary>
    public event Action? OnConfirm;

    private readonly WGAugmentTheme _theme = new();
    private readonly WGAugmentIcons _icons = new();
    private readonly List<BorgTypePrototype> _types;
    private readonly OptionButton _type;
    private readonly Label _slots;
    private readonly BoxContainer _cards;
    private readonly BoxContainer _list;
    private readonly Label _total;
    private readonly Label _balance;
    private readonly Label _after;
    private readonly Control _short;
    private readonly Button _confirm;
    private readonly Control _intro;
    private readonly WGCyborgModuleColumns _columns = new() { VerticalExpand = true };
    private readonly PanelContainer _shopPanel;
    private readonly Label _typeLabel;
    private readonly Label _rules;
    private readonly ScrollContainer _rows;
    private readonly BoxContainer _below;
    private readonly PanelContainer _bar;
    private readonly BoxContainer _barAmounts;
    private readonly Label _barTotal;
    private readonly Label _barAfter;
    private readonly Button _barConfirm;
    private readonly StyleBox _card;
    private readonly StyleBox _cardPicked;

    private bool _sideBySide = true;
    private bool _brief;
    private bool _tight;
    private HumanoidCharacterProfile? _profile;
    private int _bioCost;

    public WGCyborgModuleEditor()
    {
        IoCManager.InjectDependencies(this);
        Orientation = LayoutOrientation.Vertical;
        SeparationOverride = 8;
        _types = WGCyborgModuleRules.Types(_proto, _factory);

        _card = Flattened(_theme.Card);
        _cardPicked = Flattened(_theme.CardPicked);

        var intro = Loc.GetString("wg-cyborg-modules-intro", ("percent", WGAugmentRules.RefundPercent));
        _intro = _theme.Wrapped(intro, _theme.Muted);
        _intro.Name = "LossRule";
        _rules = WGFontAwesome.Label("circle-info", 14);
        Explain(_rules, intro);
        _rules.VerticalAlignment = VAlignment.Center;

        _type = new OptionButton { ToolTip = Loc.GetString("wg-cyborg-modules-type-tooltip"), MinWidth = 120 };
        for (var i = 0; i < _types.Count; i++)
        {
            _type.AddItem(TypeName(_types[i]), i);
        }

        _type.OnItemSelected += args =>
        {
            _type.SelectId(args.Id);
            Rebuild();
        };
        _slots = _theme.Label(string.Empty, _theme.Muted, _theme.Heading);
        _slots.VerticalAlignment = VAlignment.Center;
        _typeLabel = _theme.Label(Loc.GetString("wg-cyborg-modules-type"), _theme.Muted, _theme.Heading);
        _typeLabel.VerticalAlignment = VAlignment.Center;

        _cards = new BoxContainer { Orientation = LayoutOrientation.Vertical, SeparationOverride = 4 };
        _below = new BoxContainer { Orientation = LayoutOrientation.Vertical, SeparationOverride = 4, Children = { ListTitle(), _theme.Rule() } };
        var cards = new ScrollContainer
        {
            Name = "ModuleScroll",
            VerticalExpand = true,
            HScrollEnabled = false,
            MinHeight = CardsHeight,
            Children = { new BoxContainer { Orientation = LayoutOrientation.Vertical, SeparationOverride = 8, Children = { _cards, _below } } },
        };
        var shop = new BoxContainer
        {
            Orientation = LayoutOrientation.Vertical,
            SeparationOverride = 6,
            Children =
            {
                new BoxContainer { Orientation = LayoutOrientation.Horizontal, SeparationOverride = 8, Children = { _typeLabel, _type, _slots, _rules } },
                cards,
            },
        };

        _list = new BoxContainer { Orientation = LayoutOrientation.Vertical, SeparationOverride = 2 };
        _rows = new ScrollContainer { VerticalExpand = true, HScrollEnabled = false, MinHeight = 60 };
        var list = new BoxContainer
        {
            Orientation = LayoutOrientation.Vertical,
            SeparationOverride = 4,
            Children =
            {
                ListTitle(),
                _theme.Rule(),
                _rows,
            },
        };

        var bill = new BoxContainer { Orientation = LayoutOrientation.Vertical, SeparationOverride = 3 };
        bill.AddChild(BillRow("wg-augments-bill-total", out _total));
        bill.AddChild(BillRow("wg-augments-bill-balance", out _balance));
        bill.AddChild(BillRow("wg-augments-bill-after", out _after));
        bill.AddChild(_short = _theme.Wrapped(Loc.GetString("wg-cyborg-modules-short"), _theme.Bad));
        _confirm = new Button
        {
            Text = Loc.GetString("wg-augments-confirm"),
            Margin = new Thickness(0, 6, 0, 0),
            MinHeight = 36,
            StyleClasses = { StyleWolfgate.StyleClassCreatorPrimary },
        };
        _confirm.OnPressed += _ => OnConfirm?.Invoke();
        bill.AddChild(_confirm);

        _shopPanel = Panel(shop, "ShopPanel");
        _shopPanel.VerticalExpand = true;
        var listPanel = Panel(list, "ListPanel");
        listPanel.VerticalExpand = true;
        _columns.AddChild(new BoxContainer
        {
            Orientation = LayoutOrientation.Vertical,
            SeparationOverride = 10,
            Children = { listPanel, Panel(bill, "BillPanel") },
        });

        _barConfirm = new Button
        {
            Text = Loc.GetString("wg-cyborg-modules-confirm"),
            ToolTip = Loc.GetString("wg-augments-confirm"),
            MinWidth = 90,
            StyleClasses = { StyleWolfgate.StyleClassCreatorPrimary },
        };
        _barConfirm.OnPressed += _ => OnConfirm?.Invoke();
        _barAmounts = new BoxContainer
        {
            SeparationOverride = 12,
            HorizontalExpand = true,
            Children = { BarAmount("wg-augments-bill-total", out _barTotal), BarAmount("wg-cyborg-modules-after", out _barAfter) },
        };
        // The button goes under the amounts only when they are too long for it.
        var barLine = new WrapContainer { SeparationOverride = 6, CrossSeparationOverride = 4, Children = { _barAmounts, _barConfirm } };
        var rule = _theme.Wrapped(Loc.GetString("wg-cyborg-modules-loss-rule", ("percent", WGAugmentRules.RefundPercent)), _theme.Muted);
        rule.Name = "LossRule";
        Explain(rule, intro);
        _bar = Panel(new BoxContainer
        {
            Orientation = LayoutOrientation.Vertical,
            SeparationOverride = 3,
            Children = { rule, barLine },
        }, "BillBar");

        Lay();
    }

    /// <summary>Picks the layout for the width before anything in it is measured.</summary>
    protected override Vector2 MeasureOverride(Vector2 availableSize)
    {
        var width = availableSize.X;
        var (sideBySide, brief, tight) = (width >= ColumnsWidth, width < CardsWidth, width < TightWidth);
        if (sideBySide != _sideBySide || brief != _brief || tight != _tight)
        {
            (_sideBySide, _brief, _tight) = (sideBySide, brief, tight);
            Lay();
            Rebuild();
            Remeasure(this);
        }

        return base.MeasureOverride(availableSize);
    }

    /// <summary>A block offered the size it had in the last layout would keep what it measured there.</summary>
    private static void Remeasure(Control control)
    {
        foreach (var child in control.Children)
        {
            child.InvalidateMeasure();
            Remeasure(child);
        }
    }

    /// <summary>
    /// Places the blocks: the shop beside the start modules and the bill, or the shop with the start modules under its cards
    /// and the bill as a bar at the foot. There the bar says how a module is lost, and the rest of the rules is a tooltip.
    /// </summary>
    private void Lay()
    {
        _shopPanel.Orphan();
        _list.Orphan();
        RemoveAllChildren();
        _typeLabel.Visible = !_tight;
        _rules.Visible = !_sideBySide;
        _below.Visible = !_sideBySide;
        _barAmounts.Orientation = _tight ? LayoutOrientation.Vertical : LayoutOrientation.Horizontal;
        if (_sideBySide)
        {
            _columns.AddChild(_shopPanel);
            _shopPanel.SetPositionFirst();
            _rows.AddChild(_list);
            AddChild(_intro);
            AddChild(_columns);
        }
        else
        {
            _below.AddChild(_list);
            AddChild(_shopPanel);
            AddChild(_bar);
        }
    }

    /// <summary>Shows a profile's modules.</summary>
    /// <param name="bioCost">What the bioaugments ordered on the tab's other page cost.</param>
    public void SetProfile(HumanoidCharacterProfile profile, int bioCost = 0)
    {
        _bioCost = bioCost;
        _profile = profile;
        Rebuild();
    }

    private void Rebuild()
    {
        _cards.RemoveAllChildren();
        _list.RemoveAllChildren();
        if (_profile is not { } profile || _types.Count == 0)
            return;

        var type = _types[Math.Clamp(_type.SelectedId, 0, _types.Count - 1)];
        var fits = WGCyborgModuleRules.Evaluate(type, profile.CyborgModulesFitted, _proto, _factory)
            .ToDictionary(entry => entry.Module.ID, entry => entry.Fit);
        var used = fits.Count(entry => entry.Value == WGCyborgModuleFit.Fits && !Replaces(type, entry.Key));
        _slots.Text = Loc.GetString("wg-cyborg-modules-slots", ("used", used), ("slots", type.ExtraModuleCount));

        foreach (var module in WGCyborgModuleRules.All(_proto))
        {
            // One that is off is shown as if it were switched on last.
            if (!fits.TryGetValue(module.ID, out var fit))
                fit = WGCyborgModuleRules.Evaluate(type, profile.CyborgModulesFitted.Append(module.ID), _proto, _factory).Last().Fit;
            _cards.AddChild(Card(profile, module, fit));
        }

        for (var i = 0; i < profile.CyborgModulesFitted.Count; i++)
        {
            if (_proto.TryIndex(profile.CyborgModulesFitted[i], out var module))
                _list.AddChild(ListRow(profile, module, fits[module.ID], i));
        }

        if (_list.ChildCount == 0)
            _list.AddChild(_theme.Label(Loc.GetString("wg-cyborg-modules-list-empty"), _theme.Faint));

        // The augments and bioaugments on the tab's other page come out of the same account.
        var net = WGCyborgModuleRules.Net(profile, _proto);
        var after = profile.BankBalance - net - _bioCost - WGAugmentRules.Due(profile, _proto) + WGAugmentRules.Sold(profile, _proto).Sum(sold => sold.Refund);
        _total.Text = Signed(net);
        _total.FontColorOverride = net > 0 ? _theme.Price : net < 0 ? _theme.Good : _theme.Text;
        _balance.Text = BankSystemExtensions.ToSpesoString(profile.BankBalance);
        _after.Text = Signed(after);
        _after.FontColorOverride = after < 0 ? _theme.Bad : _theme.Muted;
        _short.Visible = after < 0;
        _confirm.Disabled = profile.CyborgModuleOrder.Count == 0 && profile.CyborgModuleSales.Count == 0;

        _barTotal.Text = _total.Text;
        _barTotal.FontColorOverride = _total.FontColorOverride;
        _barAfter.Text = _after.Text;
        _barAfter.FontColorOverride = _after.FontColorOverride;
        var left = Loc.GetString("wg-cyborg-modules-after-tooltip", ("balance", _balance.Text));
        // A line of its own would push the bill out of view in the smallest window. The amount is red then.
        if (after < 0)
            left += "\n" + Loc.GetString("wg-cyborg-modules-short");
        Explain(_barAfter, left);
        _barConfirm.Disabled = _confirm.Disabled;
    }

    /// <summary>Whether a module goes in place of a standard one of the type, and so takes no spare slot.</summary>
    private bool Replaces(BorgTypePrototype type, string id)
    {
        return _proto.Index<WGCyborgModulePrototype>(id).Replaces is { } old && type.DefaultModules.Any(module => module.Id == old.Id);
    }

    private Control Card(HumanoidCharacterProfile profile, WGCyborgModulePrototype module, WGCyborgModuleFit fit)
    {
        ProtoId<WGCyborgModulePrototype> id = module.ID;
        var owned = profile.CyborgModules.Contains(id);
        var selling = profile.CyborgModuleSales.Contains(id);
        var buying = profile.CyborgModuleOrder.Contains(id);
        var fitted = profile.CyborgModulesFitted.Contains(id);
        var good = fit is WGCyborgModuleFit.Fits or WGCyborgModuleFit.Standard;

        var text = new BoxContainer { Orientation = LayoutOrientation.Vertical, VerticalAlignment = VAlignment.Center };
        text.AddChild(_theme.WrappedName(Loc.GetString(module.Name), fitted ? _theme.Accent : _theme.Text, true));
        if (!_brief)
        {
            text.AddChild(_theme.Wrapped(Loc.GetString(module.Description), _theme.Muted));
            text.AddChild(_theme.Wrapped(FitsText(module), _theme.Faint));
        }

        if (!_brief || !good)
            text.AddChild(_theme.Label(FitName(fit), good ? _theme.Good : _theme.Bad, small: true));

        var refund = WGCyborgModuleRules.Refund(profile, module);
        var state = selling
            ? refund > 0
                ? _theme.Label(Loc.GetString("wg-cyborg-modules-selling", ("refund", BankSystemExtensions.ToSpesoString(refund))), _theme.Good, _theme.Amount)
                : _theme.Label(Loc.GetString("wg-augments-no-refund"), _theme.Bad, _theme.Amount)
            : owned
                ? _theme.Label(Loc.GetString("wg-cyborg-modules-owned"), _theme.Good, _theme.Amount)
                : _theme.Label(BankSystemExtensions.ToSpesoString(module.Price), _theme.Price, _theme.Amount);
        state.HorizontalAlignment = HAlignment.Right;
        state.VerticalAlignment = VAlignment.Center;
        // On one line the buttons tell well enough that a module is owned.
        state.Visible = !_brief || selling || !owned;
        var across = _brief && !_tight ? LayoutOrientation.Horizontal : LayoutOrientation.Vertical;
        var buttons = new BoxContainer { Orientation = across, HorizontalAlignment = HAlignment.Right, SeparationOverride = 4 };
        if (!owned)
        {
            buttons.AddChild(Act(buying ? "wg-cyborg-modules-buy-cancel" : "wg-cyborg-modules-buy", () =>
                Change(Toggled(profile.CyborgModulesFitted, id, !buying), Toggled(profile.CyborgModuleOrder, id, !buying), profile.CyborgModuleSales)));
        }
        else if (selling)
        {
            buttons.AddChild(Act("wg-cyborg-modules-keep", () =>
                Change(profile.CyborgModulesFitted, profile.CyborgModuleOrder, Toggled(profile.CyborgModuleSales, id, false))));
        }
        else
        {
            var power = Act(fitted ? "wg-cyborg-modules-on" : "wg-cyborg-modules-off", () =>
                Change(Toggled(profile.CyborgModulesFitted, id, !fitted), profile.CyborgModuleOrder, profile.CyborgModuleSales));
            power.ToggleMode = true;
            power.Pressed = fitted;
            power.ToolTip = Loc.GetString("wg-cyborg-modules-switch-tooltip");
            buttons.AddChild(power);
            buttons.AddChild(Act("wg-cyborg-modules-sell", () =>
                Change(Toggled(profile.CyborgModulesFitted, id, false), profile.CyborgModuleOrder, Toggled(profile.CyborgModuleSales, id, true))));
        }

        var side = new BoxContainer
        {
            Orientation = across,
            VerticalAlignment = VAlignment.Center,
            SeparationOverride = _brief ? 6 : 4,
            Children = { state, buttons },
        };
        var card = new PanelContainer
        {
            Name = "ModuleCard",
            PanelOverride = fitted ? _cardPicked : _card,
            HorizontalExpand = true,
            Children = { new WGAugmentEntry(_theme.Icon(_icons.Of(module.Module), _brief ? BriefIcon : WGAugmentCard.IconSize), text, side) },
        };
        if (_brief)
        {
            Explain(card, $"{Loc.GetString(module.Description)}\n{FitsText(module)}\n{FitName(fit)}");
        }

        return card;
    }

    /// <summary>A module the character starts with, its place in the order and a button that moves it up.</summary>
    private Control ListRow(HumanoidCharacterProfile profile, WGCyborgModulePrototype module, WGCyborgModuleFit fit, int index)
    {
        var good = fit is WGCyborgModuleFit.Fits or WGCyborgModuleFit.Standard;
        var text = new BoxContainer { Orientation = LayoutOrientation.Vertical, VerticalAlignment = VAlignment.Center };
        text.AddChild(_theme.WrappedName($"{index + 1}. {Loc.GetString(module.Name)}", good ? _theme.Text : _theme.Muted, false));
        text.AddChild(_theme.Label(FitName(fit), good ? _theme.Good : _theme.Bad, small: true));

        var up = new Button
        {
            Disabled = index == 0,
            ToolTip = Loc.GetString("wg-cyborg-modules-up-tooltip"),
            VerticalAlignment = VAlignment.Center,
            Children = { WGFontAwesome.Label("arrow-up", 12) },
        };
        up.OnPressed += _ =>
        {
            var moved = profile.CyborgModulesFitted.ToList();
            (moved[index - 1], moved[index]) = (moved[index], moved[index - 1]);
            Change(moved, profile.CyborgModuleOrder, profile.CyborgModuleSales);
        };
        return new WGAugmentEntry(_theme.Icon(_icons.Of(module.Module), SmallIcon, !good), text, up);
    }

    private void Change(List<ProtoId<WGCyborgModulePrototype>> fitted,
        List<ProtoId<WGCyborgModulePrototype>> order,
        List<ProtoId<WGCyborgModulePrototype>> sales)
    {
        OnChanged?.Invoke(fitted, order, sales);
    }

    /// <summary>The list with a module at its end, or without it.</summary>
    private static List<ProtoId<WGCyborgModulePrototype>> Toggled(List<ProtoId<WGCyborgModulePrototype>> modules, ProtoId<WGCyborgModulePrototype> id, bool on)
    {
        var toggled = modules.Where(module => module != id).ToList();
        if (on)
            toggled.Add(id);
        return toggled;
    }

    /// <summary>The types a module can be bought for; one that starts with it is left out.</summary>
    private string FitsText(WGCyborgModulePrototype module)
    {
        var taking = _types.Where(type => WGCyborgModuleRules.TypeTakes(type, module.Module, _proto, _factory)).ToList();
        var buying = taking.Where(type => type.DefaultModules.All(standard => standard.Id != module.Module.Id)).Select(TypeName).ToList();
        return buying.Count == _types.Count
            ? Loc.GetString("wg-cyborg-modules-every-type")
            : Loc.GetString("wg-cyborg-modules-types", ("types", string.Join(", ", buying)));
    }

    private static string TypeName(BorgTypePrototype type) => Loc.GetString($"borg-type-{type.ID}-name");

    private static string FitName(WGCyborgModuleFit fit) => Loc.GetString("wg-cyborg-modules-fit-" + fit.ToString().ToLowerInvariant());

    private Button Act(string text, Action pressed)
    {
        var button = new Button { Text = Loc.GetString(text), MinWidth = _brief ? BriefButtonWidth : ButtonWidth };
        button.OnPressed += _ => pressed();
        return button;
    }

    private static PanelContainer Panel(Control content, string name)
    {
        return new PanelContainer { Name = name, StyleClasses = { StyleWolfgate.StyleClassCreatorCard }, Children = { content } };
    }

    /// <summary>Gives a control a tooltip that wraps at a readable width. A plain one runs across the screen.</summary>
    private static void Explain(Control control, string text)
    {
        control.MouseFilter = MouseFilterMode.Pass;
        control.TooltipSupplier = _ => new Tooltip { Text = text, MaxWidth = TooltipWidth };
    }

    private static Label ListTitle()
    {
        return new Label { Text = Loc.GetString("wg-cyborg-modules-list"), StyleClasses = { StyleWolfgate.StyleClassCreatorCardTitle } };
    }

    /// <summary>A card's box with less over and under its content, so three whole cards fit in view at 1600x900.</summary>
    private static StyleBox Flattened(StyleBox box)
    {
        return new StyleBoxFlat((StyleBoxFlat) box) { ContentMarginTopOverride = 3, ContentMarginBottomOverride = 3 };
    }

    private Control BarAmount(string label, out Label amount)
    {
        var name = _theme.Label(Loc.GetString(label), _theme.Muted);
        name.VerticalAlignment = VAlignment.Center;
        amount = _theme.Label(string.Empty, _theme.Muted, _theme.Amount);
        amount.VerticalAlignment = VAlignment.Center;
        return new BoxContainer { SeparationOverride = 6, Children = { name, amount } };
    }

    private Control BillRow(string label, out Label amount)
    {
        var name = _theme.Label(Loc.GetString(label), _theme.Muted);
        name.HorizontalExpand = true;
        name.VerticalAlignment = VAlignment.Center;
        amount = _theme.Label(string.Empty, _theme.Muted, _theme.Amount);
        return new BoxContainer { Orientation = LayoutOrientation.Horizontal, Children = { name, amount } };
    }

    private static string Signed(int amount)
    {
        return amount < 0 ? "-" + BankSystemExtensions.ToSpesoString(-amount) : BankSystemExtensions.ToSpesoString(amount);
    }
}
