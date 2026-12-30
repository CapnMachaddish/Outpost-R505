using System.Numerics;
using Content.Client._WG.UserInterface.Controls;
using Content.Shared._WG.CCVar;
using Content.Shared._WG.Intimacy;
using Content.Shared.GameTicking;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Configuration;

namespace Content.Client._WG.Intimacy;

/// <summary>Render only the stock the server offers this buyer.</summary>
public sealed partial class LustVendorSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    private DefaultWindow? _window;
    private int _token;
    private readonly BoxContainer _rows = new() { Orientation = BoxContainer.LayoutOrientation.Vertical, SeparationOverride = 4 };
    private readonly Label _balance = new() { Modulate = Color.FromHex("#F7B6DC") };

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<LustCatalogue>(Show);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => _window?.Close());
        Subs.CVar(_cfg, WolfgateCVars.IntimacyLustVendor, OnFlag);
        Subs.CVar(_cfg, WolfgateCVars.IntimacyNsfwEnabled, OnFlag);
        Subs.CVar(_cfg, WolfgateCVars.AnatomyEnabled, OnFlag);
        Subs.CVar(_cfg, WolfgateCVars.IntimacyEnabled, OnFlag);
    }

    private void OnFlag(bool enabled)
    {
        if (!enabled)
            _window?.Close();
    }

    public override void Shutdown()
    {
        _token = 0;
        _window?.Close();
        base.Shutdown();
    }

    private void Show(LustCatalogue catalogue)
    {
        if (catalogue.Products.Length == 0 || !WolfgateCVars.AllowsLustVendor(_cfg))
        {
            _token = 0;
            _window?.Close();
            return;
        }

        _token = catalogue.Token;
        if (_window == null)
        {
            _window = new DefaultWindow { Name = "LustVendorWindow", Title = Loc.GetString("wg-lust-title"), SetSize = new Vector2(450, 520) };
            var box = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, SeparationOverride = 8 };
            var scroll = new ScrollContainer { VerticalExpand = true, HScrollEnabled = false };
            box.AddChild(_balance);
            scroll.AddChild(_rows);
            box.AddChild(scroll);
            _window.Contents.AddChild(box);
            _window.OnClose += () =>
            {
                _balance.Orphan();
                _rows.Orphan();
                _window = null;
                if (_token != 0)
                    RaiseNetworkEvent(new LustOrder(_token, string.Empty));
                _token = 0;
            };
            _window.OpenCentered();
        }

        _balance.Text = Loc.GetString("wg-lust-balance", ("cash", catalogue.Cash));
        _rows.RemoveAllChildren();
        foreach (var product in catalogue.Products)
        {
            // Its own name may be a plain one.
            if (!Loc.TryGetString($"wg-intimacy-item-{product.Id}", out var name))
                name = Loc.GetString($"ent-{product.Id}");
            var row = new BoxContainer { SeparationOverride = 6 };
            row.AddChild(new Label { Text = name, HorizontalExpand = true });
            row.AddChild(new Label { Text = Loc.GetString("wg-lust-stock", ("stock", product.Stock)) });
            var buy = new WGWarnButton
            {
                Name = $"Buy{product.Id}",
                Text = Loc.GetString("wg-lust-cost", ("price", product.Price)),
                Warning = Loc.GetString("wg-lust-confirm", ("price", product.Price), ("name", name)),
                Disabled = product.Stock <= 0 || product.Price > catalogue.Cash,
                MinWidth = 80,
            };
            buy.OnConfirmed += _ => RaiseNetworkEvent(new LustOrder(catalogue.Token, product.Id));
            row.AddChild(buy);
            _rows.AddChild(row);
        }
    }
}
