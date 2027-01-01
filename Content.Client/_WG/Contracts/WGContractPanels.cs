using System.Globalization;
using System.Linq;
using System.Numerics;
using Content.Client._WG.FontAwesome;
using Content.Shared._WG.Contracts;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Client._WG.Contracts;

/// <summary>A box drawn as a vertical gradient with a border and bracket corners, holding its children in a column.</summary>
public sealed class WGContractCard : BoxContainer
{
    private readonly Color _top;
    private readonly Color _bottom;
    private readonly Color _border;
    private readonly bool _dashed;

    /// <summary>A gutter of rungs down the card's left, for a notice.</summary>
    public bool Gutter;

    public WGContractCard(Color top, Color bottom, Color border, bool dashed = false)
    {
        _top = top;
        _bottom = bottom;
        _border = border;
        _dashed = dashed;
        Orientation = LayoutOrientation.Vertical;
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);
        var box = new UIBox2(Vector2.Zero, PixelSize);
        WGContractTheme.Gradient(handle, box, _top, _bottom, WGContractTheme.Panel);
        if (!_dashed)
        {
            var pixel = MathF.Max(1f, MathF.Round(UIScale));
            if (Gutter)
            {
                WGContractOrnament.Rungs(handle, new UIBox2(pixel * 2f, pixel * 3f, 5f * UIScale, box.Bottom - pixel * 2f), _border, UIScale);
                handle.DrawRect(new UIBox2(7f * UIScale, 0f, 7f * UIScale + pixel, box.Bottom), _border);
            }

            WGContractOrnament.CutLine(handle, box, 0f, WGContractCorner.None, _border, pixel);
            WGContractOrnament.Brackets(handle, box, WGContractTheme.Mix(_border, WGContractTheme.White, 0.4f), 7f * UIScale,
                MathF.Max(1f, MathF.Round(2f * UIScale)));
            return;
        }

        var dash = 4f * UIScale;
        for (var x = 0f; x < box.Width; x += dash * 2f)
        {
            handle.DrawLine(new Vector2(x, 0f), new Vector2(MathF.Min(x + dash, box.Width), 0f), _border);
            handle.DrawLine(new Vector2(x, box.Height - 1f), new Vector2(MathF.Min(x + dash, box.Width), box.Height - 1f), _border);
        }

        for (var y = 0f; y < box.Height; y += dash * 2f)
        {
            handle.DrawLine(new Vector2(0f, y), new Vector2(0f, MathF.Min(y + dash, box.Height)), _border);
            handle.DrawLine(new Vector2(box.Width - 1f, y), new Vector2(box.Width - 1f, MathF.Min(y + dash, box.Height)), _border);
        }
    }
}

/// <summary>The large amber button, cut at two corners with a meter's rungs at its ends, or a bracketed outline; dimmed while it cannot be pressed.</summary>
public sealed class WGContractBigButton : ContainerButton
{
    private readonly WGContractLetters _label;
    private readonly bool _solid;

    public WGContractBigButton(bool solid)
    {
        _solid = solid;
        MinHeight = solid ? 46 : 40;
        _label = new WGContractLetters(string.Empty, WGContractTheme.Display(solid ? 14 : 12), solid ? WGContractTheme.AmberInk : WGContractTheme.Light, 0.2f)
        {
            HorizontalAlignment = HAlignment.Center, VerticalAlignment = VAlignment.Center, Margin = new Thickness(14, 0),
        };
        AddChild(_label);
    }

    public string Title
    {
        set => _label.Text = value.ToUpperInvariant();
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);
        var box = new UIBox2(Vector2.Zero, PixelSize);
        if (_solid)
        {
            if (!Disabled)
                WGContractTheme.Glow(handle, box, WGContractTheme.Amber.WithAlpha(0.3f), 14f * UIScale, WGContractTheme.Panel);

            var hovered = DrawMode == DrawModeEnum.Hover;
            var cut = 10f * UIScale;
            const WGContractCorner corners = WGContractCorner.TopLeft | WGContractCorner.BottomRight;
            var face = Disabled ? WGContractTheme.Line : hovered ? Color.FromHex("#ffd08a") : WGContractTheme.Amber;
            WGContractOrnament.CutFill(handle, box, cut, corners, face);
            if (!Disabled)
            {
                var ink = WGContractTheme.Mix(face, WGContractTheme.AmberInk, 0.4f);
                var band = 12f * UIScale;
                var inset = 8f * UIScale;
                WGContractOrnament.Rungs(handle, new UIBox2(cut + 2f * UIScale, inset, cut + 2f * UIScale + band, box.Bottom - inset), ink, UIScale, 4f);
                WGContractOrnament.Rungs(handle, new UIBox2(box.Right - cut - 2f * UIScale - band, inset, box.Right - cut - 2f * UIScale, box.Bottom - inset),
                    ink, UIScale, 4f);
            }

            _label.Color = Disabled ? WGContractTheme.Faint : WGContractTheme.AmberInk;
            return;
        }

        var over = DrawMode == DrawModeEnum.Hover && !Disabled;
        var pixel = MathF.Max(1f, MathF.Round(UIScale));
        if (over)
            handle.DrawRect(box, WGContractTheme.Raised);

        WGContractOrnament.CutLine(handle, box, 0f, WGContractCorner.None, WGContractTheme.LineStrong, pixel);
        WGContractOrnament.Brackets(handle, box, over ? WGContractTheme.Amber : WGContractTheme.Muted, 7f * UIScale, MathF.Max(1f, MathF.Round(2f * UIScale)));
    }
}

/// <summary>A thin bar in a colour across the panel's top, glowing beneath and broken into ticks at its right.</summary>
public sealed class WGContractAccent : Control
{
    public Color Color = WGContractTheme.Line;

    public WGContractAccent()
    {
        MinHeight = 4;
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);
        var box = new UIBox2(Vector2.Zero, PixelSize);
        WGContractTheme.Glow(handle, box, Color.WithAlpha(0.5f), 14f * UIScale, WGContractTheme.Panel);
        handle.DrawRect(box, Color);
        for (var i = 0; i < 9; i++)
        {
            var x = box.Right - (14f + i * 7f) * UIScale;
            handle.DrawRect(new UIBox2(x, 0f, x + 3f * UIScale, box.Bottom), WGContractTheme.Panel);
        }
    }
}

/// <summary>A world's card on a contract's page: its art on the starfield, its name, hazard pay and orbit.</summary>
public sealed class WGContractWorldCard : BoxContainer
{
    private readonly Texture? _sky;
    private readonly Texture? _world;

    public WGContractWorldCard(WGContractMapWorld world)
    {
        Orientation = LayoutOrientation.Horizontal;
        var cache = IoCManager.Resolve<IResourceCache>();
        _sky = cache.TryGetResource<TextureResource>("/Textures/_WG/Contracts/Map/starfield.png", out var sky) ? sky.Texture : null;
        _world = cache.TryGetResource<TextureResource>($"/Textures/_WG/Contracts/Map/{world.Name.ToLowerInvariant()}.png", out var art) ? art.Texture : null;

        var spacer = new Control { MinSize = new Vector2(72, 72), Margin = new Thickness(12, 10, 14, 10) };
        AddChild(spacer);
        var text = new BoxContainer { Orientation = LayoutOrientation.Vertical, VerticalAlignment = VAlignment.Center, HorizontalExpand = true };
        text.AddChild(new WGContractLetters(world.Name.ToUpperInvariant(), WGContractTheme.Display(14), WGContractTheme.White, 0.16f));
        text.AddChild(WGContractTheme.Text(world.Quarantined
                ? Loc.GetString("wg-contract-map-quarantined")
                : Loc.GetString("wg-contract-card-hazard", ("hazard", world.Hazard.ToString("0.##", CultureInfo.InvariantCulture))),
            world.Quarantined ? WGContractTheme.Coda : WGContractTheme.Amber, WGContractTheme.Mono(11)));
        var bearing = (int) MathF.Round((MathF.Atan2(world.Position.X, world.Position.Y) * 180f / MathF.PI + 360f) % 360f) % 360;
        text.AddChild(WGContractTheme.Wrapped(Loc.GetString("wg-contract-card-orbit",
                ("km", (world.Position.Length() / 1000f).ToString("0.#", CultureInfo.InvariantCulture)),
                ("bearing", bearing.ToString("000", CultureInfo.InvariantCulture))),
            WGContractTheme.Soft, 11, margin: new Thickness(0, 2, 10, 0)));
        AddChild(text);
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);
        var box = new UIBox2(Vector2.Zero, PixelSize);
        if (_sky != null)
            handle.DrawTextureRectRegion(_sky, box, WGContractTheme.SkyRegion(_sky, box.Size, new Vector2(300, 300)));
        else
            handle.DrawRect(box, WGContractTheme.Sky);

        WGContractOrnament.CutLine(handle, box, 0f, WGContractCorner.None, WGContractTheme.Line, MathF.Max(1f, MathF.Round(UIScale)));
        WGContractOrnament.Brackets(handle, box, WGContractTheme.Mix(WGContractTheme.Line, WGContractTheme.White, 0.4f), 7f * UIScale,
            MathF.Max(1f, MathF.Round(2f * UIScale)));
        if (_world == null)
            return;

        var size = 72f * UIScale;
        var at = new Vector2(12f * UIScale + size / 2f, PixelSize.Y / 2f);
        handle.DrawTextureRect(_world, new UIBox2(at - new Vector2(size / 2f), at + new Vector2(size / 2f)));
    }
}

/// <summary>A contract's page: poster, title, chips, pay, place, needs and the sign button; with nothing picked, the viewer's summary.</summary>
public sealed partial class WGContractDetails : BoxContainer
{
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IEntityManager _entManager = default!;

    /// <summary>What the viewer may do with the contract shown.</summary>
    public enum Mode
    {
        View,
        Offer,
        Mine,
        Crewmate,
    }

    private readonly IGameTiming _timing;
    private readonly WGContractAccent _accent;
    private readonly WGContractBigButton _sign;
    private readonly BoxContainer _body;
    private Label? _clock;
    private RichTextLabel? _held;
    private WGContractView? _contract;

    /// <summary>A favour pressed once on the contract shown, waiting for the second press that spends it.</summary>
    private (int Id, WGContractFavour Favour)? _armed;

    /// <summary>What the page was last shown with, so arming a favour redraws it the same way.</summary>
    private string? _blocked;
    private bool _confirm;

    public event Action<WGContractView>? OnAction;

    /// <summary>A favour spent on the contract shown.</summary>
    public event Action<WGContractView, WGContractFavour>? OnFavour;
    public event Action? OnClose;
    public event Action<int>? OnPick;

    /// <summary>The bands, worlds and stations of the board's state, for a contract's band and world.</summary>
    public WGContractMapContext? Context;

    /// <summary>Whether the page has its own close button; the PDA's has a bar back to the list instead.</summary>
    public bool Closable = true;

    public WGContractDetails(IGameTiming timing)
    {
        IoCManager.InjectDependencies(this);
        _timing = timing;
        Orientation = LayoutOrientation.Vertical;
        HorizontalExpand = true;
        VerticalExpand = true;

        var panel = new PanelContainer
        {
            PanelOverride = WGContractTheme.Box(WGContractTheme.Panel), VerticalExpand = true,
        };
        var column = new BoxContainer { Orientation = LayoutOrientation.Vertical };
        _accent = new WGContractAccent { Visible = false };
        column.AddChild(_accent);
        var scroll = new ScrollContainer { VerticalExpand = true, HScrollEnabled = false };
        _body = new BoxContainer { Orientation = LayoutOrientation.Vertical, Margin = new Thickness(18, 16, 18, 20), HorizontalExpand = true };
        scroll.AddChild(_body);
        column.AddChild(scroll);
        _sign = new WGContractBigButton(true) { Title = Loc.GetString("wg-hollow-lead"), Margin = new Thickness(18, 8, 18, 16) };
        _sign.OnPressed += _ =>
        {
            if (_contract is { } offer)
                OnAction?.Invoke(offer);
        };
        column.AddChild(_sign);
        panel.AddChild(column);
        AddChild(panel);
        Clear();
    }

    private void Gap(float height)
    {
        _body.AddChild(new Control { MinHeight = height });
    }

    public void Clear()
    {
        _contract = null;
        _clock = null;
        _held = null;
        _accent.Visible = false;
        _sign.Visible = false;
        _body.RemoveAllChildren();
        _body.AddChild(WGContractTheme.Text(Loc.GetString("wg-contract-details-none"), WGContractTheme.Faint, WGContractTheme.Sans(12)));
    }

    /// <summary>With nothing picked: the viewer's character, their first steps or stories, their contracts and how to read the chart.</summary>
    public void ShowSummary(WGContractBoardState state)
    {
        Clear();
        _body.RemoveAllChildren();

        _body.AddChild(WGContractTheme.Section(Loc.GetString("wg-contract-summary-character")));
        Gap(10);
        _body.AddChild(WGContractTheme.Text(state.Character ?? Loc.GetString("wg-contract-chip-no-character"), WGContractTheme.White, WGContractTheme.Display(19)));
        Gap(10);
        var tiles = new WGContractTheme.EvenRow { Separation = 8f };
        tiles.AddChild(Tile(Loc.GetString("wg-contract-summary-crew"), state.CrewSize > 1
            ? Loc.GetString("wg-contract-summary-crew-aboard", ("crew", state.CrewSize))
            : Loc.GetString("wg-contract-chip-solo")));
        tiles.AddChild(Tile(Loc.GetString("wg-contract-summary-standing"), state.Rank ?? "—"));
        var cleared = Context?.Bands.LastOrDefault(b => b.Cleared == true)?.Name;
        tiles.AddChild(cleared != null
            ? Tile(Loc.GetString("wg-contract-summary-cleared"), cleared)
            : Tile(Loc.GetString("wg-contract-summary-held"), Loc.GetString("wg-contract-summary-held-value",
                ("held", state.Active.Count(c => c.Mine)), ("slots", state.MaxActive))));
        _body.AddChild(tiles);
        Gap(20);

        if (state.Customs is { } customs)
        {
            _body.AddChild(WGContractTheme.Wrapped(customs, WGContractTheme.Amber, 12));
            Gap(12);
        }

        if (state.SaleDay is { } saleDay)
        {
            var sale = new WGContractCard(WGContractTheme.Teal.WithAlpha(0.08f), WGContractTheme.Teal.WithAlpha(0.02f), WGContractTheme.TealLine)
            {
                Gutter = true,
            };
            var saleInner = new BoxContainer { Orientation = LayoutOrientation.Vertical, Margin = new Thickness(18, 12, 14, 12) };
            saleInner.AddChild(WGContractTheme.Heading(Loc.GetString("wg-contract-chip-sale-day"), WGContractTheme.Teal, 11));
            saleInner.AddChild(WGContractTheme.Wrapped(saleDay, WGContractTheme.Soft, 12, margin: new Thickness(0, 6, 0, 0)));
            sale.AddChild(saleInner);
            _body.AddChild(sale);
            Gap(20);
        }

        if (state.ShortHanded is { } shortHanded)
        {
            var notice = new WGContractCard(WGContractTheme.Amber.WithAlpha(0.08f), WGContractTheme.Amber.WithAlpha(0.02f),
                WGContractTheme.Mix(WGContractTheme.Panel, WGContractTheme.Amber, 0.5f))
            {
                Gutter = true,
            };
            var inner = new BoxContainer { Orientation = LayoutOrientation.Vertical, Margin = new Thickness(18, 12, 14, 12) };
            inner.AddChild(WGContractTheme.Heading(Loc.GetString("wg-contract-chip-short-handed"), WGContractTheme.Amber, 11));
            inner.AddChild(WGContractTheme.Wrapped(shortHanded, WGContractTheme.Soft, 12, margin: new Thickness(0, 6, 0, 0)));
            notice.AddChild(inner);
            _body.AddChild(notice);
            Gap(20);
        }

        // A newcomer's own story stands out as their first steps; any other under way is a bar of progress.
        if (state.Stories.FirstOrDefault(s => s.Newcomer && s.Done < s.Chapters.Count) is { } first)
        {
            var box = new WGContractCard(WGContractTheme.Teal.WithAlpha(0.08f), WGContractTheme.Teal.WithAlpha(0.02f), WGContractTheme.TealLine);
            var inner = new BoxContainer { Orientation = LayoutOrientation.Vertical, Margin = new Thickness(14) };
            inner.AddChild(WGContractTheme.Heading(Loc.GetString("wg-contract-summary-first-steps", ("done", first.Done), ("count", first.Chapters.Count)),
                WGContractTheme.Teal, 11));
            for (var i = 0; i < first.Chapters.Count; i++)
            {
                var row = new BoxContainer { Orientation = LayoutOrientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) };
                var done = i < first.Done;
                var current = i == first.Done;
                row.AddChild(new WGContractKeyIcon(WGContractKeyIcon.Kind.Step, done ? WGContractTheme.Teal : current ? WGContractTheme.Amber : Color.FromHex("#454d5c"))
                {
                    MinSize = new Vector2(14, 14), Ticked = done, Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VAlignment.Center,
                });
                var step = WGContractTheme.Text(first.Chapters[i].Title, done ? WGContractTheme.Faint : current ? WGContractTheme.White : WGContractTheme.Soft,
                    WGContractTheme.Sans(13, current));
                // A finished step is crossed out.
                row.AddChild(done ? new Control { Children = { step, new WGContractStrike { Color = WGContractTheme.Faint } } } : step);
                inner.AddChild(row);
            }

            inner.AddChild(new WGContractDivider
            {
                Line = WGContractTheme.TealLine, Mark = WGContractTheme.Mix(WGContractTheme.Panel, WGContractTheme.Teal, 0.6f), Margin = new Thickness(0, 6, 0, 5),
            });
            inner.AddChild(WGContractTheme.Wrapped(first.Ending, WGContractTheme.Soft, 11));
            box.AddChild(inner);
            _body.AddChild(box);
            Gap(20);
        }

        var under = state.Stories.Where(s => !s.Newcomer && s.Done > 0 && s.Done < s.Chapters.Count).ToList();
        if (under.Count > 0)
        {
            _body.AddChild(WGContractTheme.Section(Loc.GetString("wg-contract-summary-stories")));
            foreach (var story in under)
            {
                var top = new BoxContainer { Orientation = LayoutOrientation.Horizontal, Margin = new Thickness(0, 10, 0, 5) };
                var name = WGContractTheme.Text(story.Name, WGContractTheme.Light, WGContractTheme.Sans(12), clip: true);
                name.HorizontalExpand = true;
                top.AddChild(name);
                top.AddChild(WGContractTheme.Text(Loc.GetString("wg-contract-stories-progress", ("done", story.Done), ("count", story.Chapters.Count)),
                    WGContractTheme.Muted, WGContractTheme.Mono(11)));
                _body.AddChild(top);
                _body.AddChild(new WGContractProgress((float) story.Done / story.Chapters.Count, story.Color, story.Color, 4));
            }

            Gap(20);
        }

        _body.AddChild(WGContractTheme.Section(Loc.GetString("wg-contract-summary-yours")));
        Gap(8);
        var mine = state.Active.Where(c => c.Mine).ToList();
        if (mine.Count == 0)
            _body.AddChild(WGContractTheme.Text(Loc.GetString("wg-contract-summary-none"), WGContractTheme.Soft, WGContractTheme.Sans(12)));

        foreach (var contract in mine)
        {
            var button = new ContainerButton { Margin = new Thickness(0, 0, 0, 6) };
            var panel = new PanelContainer
            {
                PanelOverride = new WGContractFrameBox
                {
                    Fill = WGContractTheme.Ink, Line = WGContractTheme.LineStrong, Bar = WGContractTheme.Amber, Cut = 7f,
                    CutCorners = WGContractCorner.BottomRight,
                },
            };
            var column = new BoxContainer { Orientation = LayoutOrientation.Vertical, Margin = new Thickness(13, 9, 11, 9) };
            column.AddChild(WGContractTheme.Text(contract.Title, WGContractTheme.White, WGContractTheme.Sans(12, true), clip: true));
            column.AddChild(WGContractTheme.Text(contract.Contractor, WGContractTheme.Muted, WGContractTheme.Sans(11), clip: true));
            panel.AddChild(column);
            button.AddChild(panel);
            var id = contract.Id;
            button.OnPressed += _ => OnPick?.Invoke(id);
            _body.AddChild(button);
        }

        Gap(20);
        _body.AddChild(WGContractTheme.Wrapped(Loc.GetString("wg-contract-summary-help"), WGContractTheme.Soft, 12));
    }

    private static Control Tile(string name, string value)
    {
        var panel = new PanelContainer { PanelOverride = WGContractTheme.Plate(WGContractTheme.Ink, WGContractTheme.Line), HorizontalExpand = true };
        var column = new BoxContainer { Orientation = LayoutOrientation.Vertical, Margin = new Thickness(8) };
        column.AddChild(new WGContractLetters(name.ToUpperInvariant(), WGContractTheme.Display(9), WGContractTheme.Muted, 0.16f));
        // Wrapped, as a full rank's name is longer than a third of the column.
        column.AddChild(WGContractTheme.Wrapped(value, WGContractTheme.Light, 12, margin: new Thickness(0, 4, 0, 0)));
        panel.AddChild(column);
        return panel;
    }

    /// <summary>Shows a contract, with what the viewer may do with it; <paramref name="blocked"/> says why they can't take it.</summary>
    public void Show(WGContractView contract, Mode mode, string? blocked = null, bool confirm = false)
    {
        if (_contract?.Id != contract.Id)
            _armed = null;

        _contract = contract;
        _blocked = blocked;
        _confirm = confirm;
        _clock = null;
        _held = null;
        _body.RemoveAllChildren();
        _accent.Visible = true;
        _accent.Color = contract.ContractorColor;
        _sign.Visible = contract.Ledger && mode == Mode.Offer && blocked == null;

        var top = new BoxContainer { Orientation = LayoutOrientation.Horizontal };
        top.AddChild(new WGContractKeyIcon(WGContractKeyIcon.Kind.Diamond, contract.ContractorColor)
        {
            MinSize = new Vector2(16, 16), Margin = new Thickness(0, 0, 9, 0), VerticalAlignment = VAlignment.Center,
        });
        var contractor = new WGContractLetters(contract.Contractor.ToUpperInvariant(), WGContractTheme.Display(10), WGContractTheme.Soft, 0.16f)
        {
            HorizontalExpand = true, VerticalAlignment = VAlignment.Center,
        };
        top.AddChild(contractor);
        var close = new ContainerButton { MinSize = new Vector2(28, 28) };
        var closePanel = new PanelContainer { PanelOverride = WGContractTheme.Tag(WGContractTheme.Ink, WGContractTheme.LineStrong) };
        var cross = WGFontAwesome.Label("xmark", 11);
        cross.FontColorOverride = WGContractTheme.Muted;
        cross.HorizontalAlignment = HAlignment.Center;
        cross.VerticalAlignment = VAlignment.Center;
        closePanel.AddChild(cross);
        close.AddChild(closePanel);
        close.OnPressed += _ => OnClose?.Invoke();
        close.Visible = Closable;
        top.AddChild(close);
        _body.AddChild(top);
        Gap(12);

        var titleText = WGContractTheme.Title(contract, Context);
        var titleFont = $"[font=\"WGIceberg\" size={WGContractTheme.Pt(21)}]";
        // A title already garbled by its band keeps that; otherwise its mentions of the Coda garble.
        if (titleText == contract.Title && WGContractCoda.In(titleText))
            _body.AddChild(new WGContractCodaText(titleFont, FormattedMessage.EscapeText(titleText), "[/font]", WGContractTheme.White));
        else
        {
            var title = new RichTextLabel();
            title.SetMessage(FormattedMessage.FromMarkupPermissive($"{titleFont}{FormattedMessage.EscapeText(titleText)}[/font]"), WGContractTheme.Tags,
                defaultColor: WGContractTheme.White);
            _body.AddChild(title);
        }
        Gap(14);

        var world = contract.Map?.World is { } worldName ? Context?.Worlds.FirstOrDefault(w => w.Name == worldName) : null;
        if (world != null)
        {
            _body.AddChild(new WGContractWorldCard(world));
            Gap(14);
        }

        var onFoot = contract.Category == WGContractCategory.Errand;
        var chips = new BoxContainer { Orientation = LayoutOrientation.Horizontal };
        chips.AddChild(WGContractTheme.Chip(onFoot ? Loc.GetString("wg-contract-chip-on-foot") : Loc.GetString("wg-contract-chip-tier", ("tier", contract.Tier))));
        if (onFoot)
            chips.AddChild(WGContractTheme.Chip(Loc.GetString("wg-contract-chip-station"), Color.FromHex("#dfe5ee")));
        else if (contract.Map?.Band is { } band)
            chips.AddChild(WGContractTheme.Chip(band, WGContractTheme.BandColor(Context, band)));

        chips.AddChild(WGContractTheme.Chip(contract.Story != null ? Loc.GetString("wg-contract-chip-story")
            : contract.Goal != null ? Loc.GetString("wg-contract-chip-goal")
            : WGContractStyle.Category(contract.Category)));
        _body.AddChild(chips);

        // What it means for the viewer goes on a row of its own, so the chips above keep their room.
        var flags = new BoxContainer { Orientation = LayoutOrientation.Horizontal };
        if (contract.OnFoot && !onFoot)
            flags.AddChild(WGContractTheme.Chip(Loc.GetString("wg-contract-chip-no-ship"), WGContractTheme.Teal));
        if (contract.ShortHanded)
            flags.AddChild(WGContractTheme.Chip(Loc.GetString("wg-contract-chip-short-handed"), WGContractTheme.Amber));
        if (flags.ChildCount > 0)
            _body.AddChild(flags);
        Gap(8);

        if (contract.Story is { } story)
        {
            _body.AddChild(WGContractTheme.Heading(Loc.GetString("wg-contract-card-chapter", ("story", story.ToUpperInvariant()),
                ("chapter", contract.Chapter), ("count", contract.Chapters)), WGContractTheme.Amber, 11, 0.12f));
            Gap(7);
            _body.AddChild(new WGContractChapterBar(contract.Chapters, contract.Chapter, contract.ContractorColor));
            Gap(14);
        }

        if (contract.Goal is { } goal)
        {
            _body.AddChild(WGContractTheme.Heading(Loc.GetString("wg-contract-card-goal", ("goal", goal)), WGContractTheme.Goal, 11, 0.12f));
            Gap(7);
            _body.AddChild(new WGContractProgress(goal / 100f, Color.FromHex("#b8541f"), WGContractTheme.Goal, 8));
            Gap(14);
        }

        if (contract.Stages.Count > 0)
        {
            _body.AddChild(Stages(contract));
            Gap(14);
        }

        _body.AddChild(PayBox(contract, world));
        // Said before the button, as one signature commits everyone in the crew.
        if (contract.Ledger && mode == Mode.Offer)
        {
            Gap(8);
            _body.AddChild(WGContractTheme.Wrapped(Loc.GetString("wg-hollow-lead-help"), WGContractTheme.Amber));
        }
        Gap(14);

        _body.AddChild(WGContractTheme.Section(Loc.GetString("wg-contract-details-where")));
        Gap(5);
        _body.AddChild(WGContractTheme.Wrapped(contract.Location, WGContractTheme.Light, 13));
        // Sightings, a search circle or any board for a sector goal.
        if (contract.Clues is { } clues)
        {
            Gap(4);
            _body.AddChild(WGContractTheme.Wrapped(clues, WGContractTheme.Teal, 12));
        }
        else if (contract.Map is { Centre: not null, World: null, Radius: > 0f } && !onFoot && contract.Goal == null)
        {
            Gap(4);
            _body.AddChild(WGContractTheme.Wrapped(Loc.GetString(mode == Mode.Mine || contract.Coordinates != null
                ? "wg-contract-card-where-exact"
                : "wg-contract-card-where-area"), WGContractTheme.Teal, 12));
        }

        // On foot, which way to walk; helm coordinates mean nothing for an errand.
        if (contract.Bearing is { } bearing)
        {
            Gap(4);
            _body.AddChild(WGContractTheme.Wrapped(bearing, WGContractTheme.Teal, 12));
        }
        else if (contract.Coordinates is { } coords && contract.Category != WGContractCategory.Errand)
        {
            Gap(2);
            _body.AddChild(WGContractTheme.Wrapped(Loc.GetString("wg-contract-details-coordinates", ("x", (int) coords.X), ("y", (int) coords.Y)),
                WGContractTheme.Teal, 12));
        }

        Gap(14);
        var grid = new WGContractTheme.EvenRow { Separation = 8f };
        grid.AddChild(Fact(Loc.GetString("wg-contract-card-from-you"), FromYou(contract, onFoot)));
        var time = Fact(Loc.GetString("wg-contract-card-time"), TimeText(contract), out var clock);
        if (contract.Status == WGContractStatus.Active)
            _clock = clock;
        grid.AddChild(time);
        _body.AddChild(grid);

        var needs = new List<string>();
        if (contract.MinCrew > 1)
            needs.Add(Loc.GetString("wg-contract-card-need-crew", ("crew", contract.MinCrew)));
        needs.AddRange(contract.Requires);
        if (needs.Count > 0)
        {
            Gap(14);
            _body.AddChild(WGContractTheme.Section(Loc.GetString("wg-contract-details-need")));
            foreach (var need in needs)
            {
                Gap(5);
                _body.AddChild(Bullet("–", WGContractTheme.Dash, need));
            }
        }

        if (contract.Bonuses.Count > 0)
        {
            Gap(14);
            _body.AddChild(WGContractTheme.Section(Loc.GetString("wg-contract-card-bonuses")));
            foreach (var bonus in contract.Bonuses)
            {
                Gap(5);
                // Still open in amber, met in teal with a tick, lost dimmed behind a dash.
                var (mark, markColor, textColor) = bonus.State switch
                {
                    WGContractBonusState.Met => ("✓", WGContractTheme.Teal, WGContractTheme.Light),
                    WGContractBonusState.Lost => ("–", WGContractTheme.Dash, WGContractTheme.Dash),
                    _ => ("+", WGContractTheme.Amber, WGContractTheme.Light),
                };
                _body.AddChild(Bullet(mark, markColor, bonus.Text, textColor));
            }
        }

        if (contract.Rival is { } rival)
        {
            Gap(14);
            _body.AddChild(WGContractTheme.Section(Loc.GetString("wg-contract-card-rival")));
            Gap(5);
            _body.AddChild(WGContractTheme.Wrapped(rival, WGContractTheme.Light, 12));
        }

        if (contract.Twist)
        {
            Gap(14);
            // Once it has fired, the box says what happened, solid rather than dashed.
            var fired = contract.TwistNote != null;
            var twist = new WGContractCard(WGContractTheme.Twist.WithAlpha(fired ? 0.1f : 0.05f), WGContractTheme.Twist.WithAlpha(0.05f),
                WGContractTheme.Twist, dashed: !fired);
            var inner = new BoxContainer { Orientation = LayoutOrientation.Vertical, Margin = new Thickness(11, 9) };
            inner.AddChild(WGContractTheme.Heading(Loc.GetString(fired ? "wg-contract-card-twist-fired" : "wg-contract-card-twist"), WGContractTheme.Twist));
            inner.AddChild(WGContractTheme.Wrapped(contract.TwistNote ?? Loc.GetString("wg-contract-card-twist-text"), WGContractTheme.Light, 12));
            twist.AddChild(inner);
            _body.AddChild(twist);
        }

        Gap(14);
        _body.AddChild(WGContractTheme.Section(Loc.GetString("wg-contract-card-brief")));
        Gap(5);
        // Briefings keep their markup but not font tags, so text can't resize or close the wrapper.
        var brief = contract.Briefing.Replace("[font", "\\[font", StringComparison.OrdinalIgnoreCase)
            .Replace("[/font", "\\[/font", StringComparison.OrdinalIgnoreCase);
        var briefFont = $"[font size={WGContractTheme.Pt(13)}]";
        if (WGContractCoda.In(brief))
            _body.AddChild(new WGContractCodaText(briefFont, brief, "[/font]", WGContractTheme.Soft));
        else
        {
            var briefing = new RichTextLabel();
            briefing.SetMessage(FormattedMessage.FromMarkupPermissive($"{briefFont}{brief}[/font]"), WGContractTheme.Tags, WGContractTheme.Soft);
            _body.AddChild(briefing);
        }

        if (contract.Objectives.Count > 0)
        {
            Gap(14);
            _body.AddChild(WGContractTheme.Section(Loc.GetString("wg-contract-details-objectives")));
            foreach (var objective in contract.Objectives)
            {
                Gap(5);
                _body.AddChild(Bullet(objective.Done ? "✓" : "›", objective.Done ? WGContractTheme.Teal : WGContractTheme.Amber, objective.Text));
            }
        }

        var terms = new List<(string, string, Color)>();
        if (contract.Holder is { } holder)
            terms.Add((Loc.GetString("wg-contract-details-holder"), holder, WGContractTheme.Teal));
        if (contract.Deposit > 0)
            terms.Add((Loc.GetString("wg-contract-details-deposit"), WGContractStyle.Money(contract.Deposit), WGContractTheme.Amber));
        if (contract.Perk is { } perk)
            terms.Add((Loc.GetString("wg-contract-details-standing"), perk, WGContractTheme.Teal));
        if (contract.Credits is { } credits)
            terms.Add((Loc.GetString("wg-contract-details-bonus"), credits, WGContractTheme.Light));
        foreach (var harm in contract.Harms)
        {
            terms.Add((Loc.GetString("wg-contract-details-harms"), harm, WGContractTheme.Bad));
        }

        if (terms.Count > 0)
        {
            Gap(14);
            _body.AddChild(WGContractTheme.Section(Loc.GetString("wg-contract-details-terms")));
            foreach (var (name, value, color) in terms)
            {
                Gap(5);
                var row = new BoxContainer { Orientation = LayoutOrientation.Horizontal };
                var label = WGContractTheme.Text(name, WGContractTheme.Muted, WGContractTheme.Sans(11));
                label.MinWidth = 90;
                row.AddChild(label);
                var text = WGContractTheme.Wrapped(value, color, 12);
                text.HorizontalExpand = true;
                row.AddChild(text);
                _body.AddChild(row);
            }
        }

        Favours(contract, mode);
        Repairs(contract);

        Gap(16);
        if (blocked != null)
        {
            var lockBox = new PanelContainer
            {
                PanelOverride = new WGContractFrameBox
                {
                    Fill = WGContractTheme.LockBack, Line = WGContractTheme.LockLine, Gutter = WGContractTheme.LockLine,
                },
            };
            var row = new BoxContainer { Orientation = LayoutOrientation.Horizontal, Margin = new Thickness(19, 11, 12, 11) };
            row.AddChild(new WGContractKeyIcon(WGContractKeyIcon.Kind.Lock, WGContractTheme.LockText)
            {
                MinSize = new Vector2(14, 16), Margin = new Thickness(0, 2, 10, 0), VerticalAlignment = VAlignment.Top,
            });
            var text = WGContractTheme.Wrapped(blocked, WGContractTheme.LockText, 13);
            text.HorizontalExpand = true;
            row.AddChild(text);
            lockBox.AddChild(row);
            _body.AddChild(lockBox);
            return;
        }

        switch (mode)
        {
            case Mode.Offer when !contract.Ledger:
            {
                var accept = new WGContractBigButton(true)
                {
                    Title = contract.Goal != null ? Loc.GetString("wg-contract-card-join") : Loc.GetString("wg-contract-card-accept"),
                };
                accept.OnPressed += _ => OnAction?.Invoke(contract);
                _body.AddChild(accept);
                break;
            }
            case Mode.Mine:
            {
                _body.AddChild(WGContractTheme.Wrapped(Loc.GetString("wg-contract-card-taken"), WGContractTheme.Amber, 13));
                Gap(8);
                var abandon = new WGContractBigButton(false)
                {
                    Title = confirm
                        ? Loc.GetString("wg-contract-card-abandon-confirm", ("deposit", contract.Deposit), ("pay", WGContractTheme.Number(contract.Deposit)))
                        : Loc.GetString("wg-contract-card-abandon"),
                };
                abandon.OnPressed += _ => OnAction?.Invoke(contract);
                _body.AddChild(abandon);
                break;
            }
        }
    }

    /// <summary>The favours that apply to an offer or the viewer's live contract. Spending one takes a second press.</summary>
    private void Favours(WGContractView contract, Mode mode)
    {
        if (mode == Mode.Offer && contract.HeldUntil is { } until)
        {
            Gap(14);
            _held = WGContractTheme.Wrapped(HeldText(until), WGContractTheme.Teal, 12);
            _body.AddChild(_held);
        }

        var options = new List<WGContractFavour>();
        if (mode == Mode.Offer)
        {
            if (!contract.NoSwap)
                options.Add(WGContractFavour.Reroll);
            if (contract.HeldUntil == null)
                options.Add(WGContractFavour.Hold);
        }
        else if (mode == Mode.Mine)
        {
            if (!contract.Extended)
                options.Add(WGContractFavour.Extend);
            options.Add(WGContractFavour.LetOff);
        }

        if (contract.Favours <= 0 || options.Count == 0)
            return;

        Gap(14);
        _body.AddChild(new WGContractSection(Loc.GetString("wg-contract-card-favours", ("count", contract.Favours)).ToUpperInvariant(),
            WGContractTheme.Display(10), WGContractTheme.Teal, 0.2f) { Mark = WGContractTheme.Teal });
        Gap(6);
        var row = new BoxContainer { Orientation = LayoutOrientation.Horizontal, SeparationOverride = 6 };
        foreach (var favour in options)
        {
            var armed = _armed == (contract.Id, favour);
            var key = favour.ToString().ToLowerInvariant();
            var button = new WGContractBigButton(false)
            {
                HorizontalExpand = true,
                Title = Loc.GetString(armed ? $"wg-contract-card-favour-{key}-confirm" : $"wg-contract-card-favour-{key}"),
                ToolTip = Loc.GetString($"wg-contract-card-favour-{key}-tip"),
            };
            button.OnPressed += _ =>
            {
                if (_armed != (contract.Id, favour))
                {
                    _armed = (contract.Id, favour);
                    Show(contract, mode, _blocked, _confirm);
                    return;
                }

                _armed = null;
                OnFavour?.Invoke(contract, favour);
            };
            row.AddChild(button);
        }

        _body.AddChild(row);
    }

    /// <summary>The key that hands a finished contract's pay back for repairs. It takes a second press.</summary>
    private void Repairs(WGContractView contract)
    {
        if (contract.RepairPay <= 0)
            return;

        var armed = _armed == (contract.Id, WGContractFavour.Repairs);
        var button = new WGContractBigButton(false)
        {
            Title = Loc.GetString(armed ? "wg-contract-card-repairs-confirm" : "wg-contract-card-repairs",
                ("pay", WGContractTheme.Number(contract.RepairPay)), ("value", WGContractTheme.Number(contract.RepairValue))),
            ToolTip = Loc.GetString("wg-contract-card-repairs-tip"),
        };
        button.OnPressed += _ =>
        {
            if (!armed)
            {
                _armed = (contract.Id, WGContractFavour.Repairs);
                Show(contract, Mode.View, _blocked, _confirm);
                return;
            }

            _armed = null;
            OnFavour?.Invoke(contract, WGContractFavour.Repairs);
        };
        Gap(14);
        _body.AddChild(button);
    }

    private string HeldText(TimeSpan until) =>
        Loc.GetString("wg-contract-card-held", ("time", WGContractStyle.Clock(until - _timing.CurTime)));

    /// <summary>What it pays, large: each one's share for the crew it is shown for, or the viewer's alone, with the pool and its hazard pay.</summary>
    private Control PayBox(WGContractView contract, WGContractMapWorld? world)
    {
        var box = new WGContractCard(Color.FromHex("#14161c"), Color.FromHex("#0e1014"), WGContractTheme.Line);
        var inner = new BoxContainer { Orientation = LayoutOrientation.Vertical, Margin = new Thickness(14, 13) };
        var crew = Math.Max(1, contract.PayCrew);
        var each = contract.PayEach > 0 ? contract.PayEach : contract.Reward;
        var pool = contract.PayPool > 0 ? contract.PayPool : contract.Reward;
        string label;
        string main;
        string note;
        if (contract.Goal != null)
        {
            label = Loc.GetString("wg-contract-card-pay-crate");
            main = WGContractTheme.Number(contract.Reward);
            note = Loc.GetString("wg-contract-card-pay-goal");
        }
        else
        {
            label = crew > 1 ? Loc.GetString("wg-contract-card-pay-each", ("crew", crew))
                : Loc.GetString("wg-contract-card-pay-solo");
            main = WGContractTheme.Number(each);
            note = Loc.GetString("wg-contract-card-pay-pool", ("pool", WGContractTheme.Number(pool)));
            if (contract.Hazard > 1.001f && world != null)
            {
                note = Loc.GetString("wg-contract-card-pay-pool-hazard", ("pool", WGContractTheme.Number(pool)), ("world", world.Name),
                    ("hazard", contract.Hazard.ToString("0.##", CultureInfo.InvariantCulture)));
            }
        }

        inner.AddChild(WGContractTheme.Heading(label, null, 10, 0.18f));
        var number = new WGContractLetters(main, WGContractTheme.Display(30), WGContractTheme.Amber, 0.02f)
        {
            Glow = WGContractTheme.Amber.WithAlpha(0.25f), Margin = new Thickness(0, 4, 0, 4),
        };
        inner.AddChild(number);
        inner.AddChild(WGContractTheme.Wrapped(note, WGContractTheme.Soft, 12));
        if (contract.CrewBonus is { } bonus)
            inner.AddChild(WGContractTheme.Wrapped(bonus, WGContractTheme.Faint, 11, margin: new Thickness(0, 3, 0, 0)));
        box.AddChild(inner);
        return box;
    }

    /// <summary>How far and on what bearing the contract's place lies from the viewer, or that they are on it.</summary>
    private string FromYou(WGContractView contract, bool onFoot)
    {
        if (onFoot)
            return Loc.GetString("wg-contract-card-from-here");

        var target = contract.Coordinates ?? contract.Map?.Centre ?? (contract.Map?.Route.Count > 0 ? contract.Map.Route[^1] : null);
        if (target is not { } to || _player.LocalEntity is not { } player || !_entManager.TryGetComponent(player, out TransformComponent? xform))
            return "—";

        // Off the sector's map (on a world, in a pocket, in FTL) there is no distance to give.
        if (Context?.Sector is { } sector && _entManager.GetEntity(sector) != xform.MapUid)
            return "—";

        var from = _entManager.System<SharedTransformSystem>().GetWorldPosition(xform);
        if (from.Length() > 150000f)
            return "—";

        var line = to - from;
        var bearing = (int) MathF.Round((MathF.Atan2(line.X, line.Y) * 180f / MathF.PI + 360f) % 360f) % 360;
        return Loc.GetString("wg-contract-card-from", ("km", (int) MathF.Round(line.Length() / 1000f)),
            ("bearing", bearing.ToString("000", CultureInfo.InvariantCulture)));
    }

    private string TimeText(WGContractView contract)
    {
        if (contract.Goal != null)
            return Loc.GetString("wg-contract-card-time-round");

        if (contract.Status == WGContractStatus.Active && contract.Deadline is { } deadline)
            return Loc.GetString("wg-contract-card-time-left", ("time", WGContractStyle.Clock(deadline - _timing.CurTime)));

        return Loc.GetString("wg-contract-card-time-minutes", ("minutes", (int) contract.Duration.TotalMinutes));
    }

    private static Control Fact(string name, string value)
    {
        return Fact(name, value, out _);
    }

    private static Control Fact(string name, string value, out Label text)
    {
        // A tile: the figure large, what it is beneath.
        var panel = new PanelContainer
        {
            PanelOverride = new WGContractFrameBox { Fill = WGContractTheme.Ink, Bar = WGContractTheme.LineStrong, BarWidth = 2f }, HorizontalExpand = true,
        };
        var column = new BoxContainer { Orientation = LayoutOrientation.Vertical, Margin = new Thickness(11, 7, 8, 7) };
        text = WGContractTheme.Text(value, WGContractTheme.White, value.Length > 14 ? WGContractTheme.Mono(11) : WGContractTheme.Display(14));
        column.AddChild(text);
        column.AddChild(new WGContractLetters(name.ToUpperInvariant(), WGContractTheme.Display(9), WGContractTheme.Muted, 0.16f) { Margin = new Thickness(0, 3, 0, 0) });
        panel.AddChild(column);
        return panel;
    }

    /// <summary>A staged contract's stages, numbered: done ones ticked in teal, the one under way in amber, each with its share of the pay.</summary>
    private static Control Stages(WGContractView contract)
    {
        var column = new BoxContainer { Orientation = LayoutOrientation.Vertical };
        column.AddChild(WGContractTheme.Section(Loc.GetString("wg-contract-card-stages")));
        var live = contract.Status == WGContractStatus.Active;
        var finished = contract.Status == WGContractStatus.Completed;
        for (var i = 0; i < contract.Stages.Count; i++)
        {
            var stage = contract.Stages[i];
            var done = finished || live && i < contract.Stage;
            var current = live && i == contract.Stage;
            var row = new BoxContainer { Orientation = LayoutOrientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
            row.AddChild(new WGContractKeyIcon(WGContractKeyIcon.Kind.Step, done ? WGContractTheme.Teal : current ? WGContractTheme.Amber : Color.FromHex("#454d5c"))
            {
                MinSize = new Vector2(18, 18), Ticked = done, Number = (i + 1).ToString(CultureInfo.InvariantCulture),
                Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VAlignment.Center,
            });
            var name = WGContractTheme.Wrapped(stage.Name, done ? WGContractTheme.Faint : current ? WGContractTheme.White : WGContractTheme.Soft, 13,
                current ? "DefaultBold" : "Default");
            // The name keeps clear of its share on the right, so a long one wraps rather than running under it.
            var line = new Control { HorizontalExpand = true, VerticalAlignment = VAlignment.Center };
            name.Margin = new Thickness(0, 0, 112, 0);
            line.AddChild(name);
            var share = WGContractTheme.Text(Loc.GetString("wg-contract-stage-share", ("percent", stage.Percent)).ToUpperInvariant(),
                WGContractTheme.Muted, WGContractTheme.Mono(10));
            share.HorizontalAlignment = HAlignment.Right;
            share.VerticalAlignment = VAlignment.Center;
            line.AddChild(share);
            row.AddChild(line);
            column.AddChild(row);
        }

        return column;
    }

    private static Control Bullet(string mark, Color markColor, string text, Color? textColor = null)
    {
        var row = new BoxContainer { Orientation = LayoutOrientation.Horizontal };
        // Wrapped text sets its first line a little lower than a plain label, so the mark is lowered to meet it.
        var sign = WGContractTheme.Text(mark, markColor, WGContractTheme.Sans(13));
        sign.MinWidth = 16;
        sign.Margin = new Thickness(0, 3, 0, 0);
        sign.VerticalAlignment = VAlignment.Top;
        row.AddChild(sign);
        var label = WGContractTheme.Wrapped(text, textColor ?? WGContractTheme.Light, 13);
        label.HorizontalExpand = true;
        row.AddChild(label);
        return row;
    }

    public void UpdateTime()
    {
        if (_clock != null && _contract?.Deadline is { } deadline)
            _clock.Text = Loc.GetString("wg-contract-card-time-left", ("time", WGContractStyle.Clock(deadline - _timing.CurTime)));

        if (_held != null && _contract?.HeldUntil is { } until)
            _held.SetMessage(FormattedMessage.FromMarkupPermissive($"[font=\"Default\" size={WGContractTheme.Pt(12)}]{FormattedMessage.EscapeText(HeldText(until))}[/font]"),
                WGContractTheme.Tags, WGContractTheme.Teal);
    }
}

/// <summary>A row of the list view's table: the offer and its contractor, band, tier, pay each, time and status.</summary>
public sealed class WGContractTableRow : ContainerButton
{
    public readonly WGContractView Contract;
    private readonly PanelContainer _panel;
    private bool _selected;

    /// <summary>The share of the row's width each column takes.</summary>
    public static readonly float[] Columns = { 0.40f, 0.15f, 0.09f, 0.13f, 0.10f, 0.13f };

    public WGContractTableRow(WGContractView contract, WGContractMapContext? context)
    {
        Contract = contract;
        HorizontalExpand = true;
        _panel = new PanelContainer();
        var row = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, Margin = new Thickness(12, 11) };

        var offer = Cell(0);
        offer.AddChild(WGContractTheme.Text(WGContractTheme.Title(contract, context), WGContractTheme.White, WGContractTheme.Sans(13, true), clip: true));
        var who = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, Margin = new Thickness(0, 3, 0, 0), HorizontalExpand = true };
        who.AddChild(new WGContractKeyIcon(WGContractKeyIcon.Kind.Glow, contract.ContractorColor) { MinSize = new Vector2(6, 6), Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VAlignment.Center });
        // A clipped label has no width of its own, so it must expand to show at all.
        var name = WGContractTheme.Text(contract.Contractor, WGContractTheme.Muted, WGContractTheme.Sans(12), clip: true);
        name.HorizontalExpand = true;
        who.AddChild(name);
        offer.AddChild(who);
        row.AddChild(offer);

        var onFoot = contract.Category == WGContractCategory.Errand;
        var bandCell = Cell(1);
        var band = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, VerticalAlignment = VAlignment.Center, HorizontalExpand = true };
        var bandName = onFoot ? Loc.GetString("wg-contract-chip-station-short") : contract.Map?.Band ?? "—";
        band.AddChild(new WGContractKeyIcon(WGContractKeyIcon.Kind.Glow, onFoot ? Color.FromHex("#dfe5ee") : WGContractTheme.BandColor(context, contract.Map?.Band))
        {
            MinSize = new Vector2(7, 7), Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VAlignment.Center,
        });
        var bandLabel = WGContractTheme.Text(bandName, WGContractTheme.Light, WGContractTheme.Sans(13), clip: true);
        bandLabel.HorizontalExpand = true;
        band.AddChild(bandLabel);
        bandCell.AddChild(band);
        row.AddChild(bandCell);

        var tierCell = Cell(2);
        var tier = WGContractTheme.Text(onFoot ? Loc.GetString("wg-contract-list-foot") : contract.Tier.ToString(CultureInfo.InvariantCulture),
            WGContractTheme.Light, WGContractTheme.Display(12));
        tier.Margin = new Thickness(7, 2);
        tier.HorizontalAlignment = HAlignment.Center;
        // Held so it asks for no width, as the clipped cells beside it, or a wide badge would shift every column of its row.
        tierCell.AddChild(new Unsized
        {
            Children =
            {
                new PanelContainer
                {
                    PanelOverride = new WGContractFrameBox { Fill = WGContractTheme.Ink, Line = WGContractTheme.LineStrong },
                    MinWidth = 26, HorizontalAlignment = HAlignment.Left, Children = { tier },
                },
            },
        });
        row.AddChild(tierCell);
        row.AddChild(TextCell(3, WGContractTheme.Number(contract.PayEach > 0 ? contract.PayEach : contract.Reward), WGContractTheme.Amber,
            WGContractTheme.Display(13)));
        row.AddChild(TextCell(4, Loc.GetString("wg-contract-list-minutes", ("minutes", (int) contract.Duration.TotalMinutes)), WGContractTheme.Soft,
            WGContractTheme.Mono(12)));
        var (status, color) = WGContractTableRow.Status(contract);
        row.AddChild(TextCell(5, status, color, WGContractTheme.Mono(11, true)));

        _panel.AddChild(row);
        AddChild(_panel);
        SetSelected(false);
    }

    /// <summary>A contract's state in capitals and its colour: open, locked or accepted, or how it ended.</summary>
    public static (string Text, Color Color) Status(WGContractView contract)
    {
        return contract.Status switch
        {
            WGContractStatus.Active => (Loc.GetString("wg-contract-list-accepted"), WGContractTheme.Amber),
            WGContractStatus.Offered when contract.Locked != null => (Loc.GetString("wg-contract-list-locked"), WGContractTheme.Faint),
            WGContractStatus.Offered => (Loc.GetString("wg-contract-list-open"), WGContractTheme.Teal),
            WGContractStatus.Completed => (Ended(contract), WGContractTheme.Teal),
            WGContractStatus.Void => (Ended(contract), WGContractTheme.Faint),
            _ => (Ended(contract), WGContractTheme.Bad),
        };
    }

    private static string Ended(WGContractView contract)
    {
        return Loc.GetString($"wg-contract-status-{contract.Status.ToString().ToLowerInvariant()}").ToUpperInvariant();
    }

    private static BoxContainer Cell(int column)
    {
        return new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            HorizontalExpand = true,
            SizeFlagsStretchRatio = Columns[column],
            VerticalAlignment = VAlignment.Center,
            Margin = new Thickness(0, 0, 8, 0),
        };
    }

    private static Control TextCell(int column, string text, Color color, Font font)
    {
        var cell = Cell(column);
        var label = WGContractTheme.Text(text, color, font, clip: true);
        label.VerticalAlignment = VAlignment.Center;
        cell.AddChild(label);
        return cell;
    }

    /// <summary>Holds what is in it at no width of its own, clipping what overflows, so a column keeps its share.</summary>
    private sealed class Unsized : Control
    {
        public Unsized()
        {
            RectClipContent = true;
        }

        protected override Vector2 MeasureOverride(Vector2 availableSize)
        {
            return new Vector2(0f, base.MeasureOverride(availableSize).Y);
        }
    }

    public void SetSelected(bool selected)
    {
        _selected = selected;
        Paint();
    }

    /// <summary>The picked row is washed in its contractor's colour from a bar down its left; a hovered one more faintly.</summary>
    private void Paint()
    {
        var hovered = DrawMode is DrawModeEnum.Hover or DrawModeEnum.Pressed;
        if (!_selected && !hovered)
        {
            _panel.PanelOverride = WGContractTheme.Box(Color.Transparent);
            return;
        }

        var color = Contract.ContractorColor;
        _panel.PanelOverride = new WGContractFrameBox
        {
            Fill = color.WithAlpha(_selected ? 0.3f : 0.12f), FillRight = color.WithAlpha(0f), Under = WGContractTheme.Ink,
            Bar = _selected ? color : null,
        };
    }

    protected override void DrawModeChanged()
    {
        base.DrawModeChanged();
        // The button's own constructor sets its draw mode before the row is built.
        if (_panel != null)
            Paint();
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);
        handle.DrawLine(new Vector2(0f, PixelSize.Y - 1f), new Vector2(PixelSize.X, PixelSize.Y - 1f), WGContractTheme.LineSoft);
    }
}

/// <summary>The list view's header row, its column names in mono capitals over a dial's ticks.</summary>
public sealed class WGContractTableHeader : PanelContainer
{
    public WGContractTableHeader()
    {
        PanelOverride = new WGContractFrameBox { Fill = Color.FromHex("#12141a"), Foot = WGContractTheme.LineStrong };
        var row = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, Margin = new Thickness(12, 11, 12, 15) };
        var keys = new[] { "offer", "band", "tier", "pay", "time", "status" };
        for (var i = 0; i < keys.Length; i++)
        {
            row.AddChild(new WGContractLetters(Loc.GetString($"wg-contract-list-column-{keys[i]}").ToUpperInvariant(), WGContractTheme.Mono(11, true),
                WGContractTheme.Muted, 0.08f)
            {
                HorizontalExpand = true, SizeFlagsStretchRatio = WGContractTableRow.Columns[i], Margin = new Thickness(0, 0, 8, 0),
            });
        }

        AddChild(row);
    }
}

/// <summary>A compact PDA list row: marker, title, poster, pay and time.</summary>
public sealed class WGContractPdaRow : ContainerButton
{
    public readonly WGContractView Contract;
    private readonly PanelContainer _panel;
    private readonly Label _time;
    private readonly IGameTiming _timing;

    public WGContractPdaRow(WGContractView contract, WGContractMapContext? context, IGameTiming timing)
    {
        Contract = contract;
        _timing = timing;
        HorizontalExpand = true;
        _panel = new PanelContainer();
        var row = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, Margin = new Thickness(12, 9) };
        row.AddChild(new WGContractMarkerIcon(contract) { Margin = new Thickness(0, 0, 12, 0), VerticalAlignment = VAlignment.Center });

        var locked = contract.Locked != null;
        var text = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, HorizontalExpand = true, VerticalAlignment = VAlignment.Center };
        var title = WGContractTheme.Text(WGContractTheme.Title(contract, context), locked ? WGContractTheme.Faint : WGContractTheme.White,
            WGContractTheme.Sans(13, true), clip: true);
        title.HorizontalExpand = true;
        text.AddChild(title);

        // Who posts it, its band, and what stands out: a story, the crew it needs, who holds it.
        var parts = new List<string> { contract.Contractor };
        if (contract.Category == WGContractCategory.Errand)
            parts.Add(Loc.GetString("wg-contract-chip-station-short"));
        else if (contract.Map?.Band is { } band)
            parts.Add(band);
        if (WGContractStyle.StoryLine(contract) is { } story)
            parts.Add(story);
        if (contract.MinCrew > 1)
            parts.Add(Loc.GetString("wg-contract-row-crew", ("crew", contract.MinCrew)));
        if (contract.Holder is { } holder)
            parts.Add(Loc.GetString("wg-contract-row-holder", ("holder", holder)));

        var sub = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, Margin = new Thickness(0, 3, 0, 0), HorizontalExpand = true };
        sub.AddChild(new WGContractKeyIcon(WGContractKeyIcon.Kind.Glow, contract.ContractorColor)
        {
            MinSize = new Vector2(6, 6), Margin = new Thickness(0, 0, 7, 0), VerticalAlignment = VAlignment.Center,
        });
        var who = WGContractTheme.Text(string.Join(" · ", parts), WGContractTheme.Muted, WGContractTheme.Sans(11), clip: true);
        who.HorizontalExpand = true;
        sub.AddChild(who);
        text.AddChild(sub);
        row.AddChild(text);

        var right = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, MinWidth = 96, Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VAlignment.Center };
        Label top;
        if (contract.Status is WGContractStatus.Offered or WGContractStatus.Active)
        {
            var pay = contract.Goal != null
                ? Loc.GetString("wg-contract-map-per-crate", ("pay", WGContractTheme.Number(contract.Reward)))
                : WGContractTheme.Number(contract.PayEach > 0 ? contract.PayEach : contract.Reward);
            top = WGContractTheme.Text(pay, locked ? WGContractTheme.Faint : WGContractTheme.Amber, WGContractTheme.Display(15));
        }
        else
        {
            var (status, color) = WGContractTableRow.Status(contract);
            top = WGContractTheme.Text(status, color, WGContractTheme.Mono(11, true));
        }

        top.HorizontalAlignment = HAlignment.Right;
        right.AddChild(top);
        _time = WGContractTheme.Text(string.Empty, WGContractTheme.Soft, WGContractTheme.Mono(11));
        _time.HorizontalAlignment = HAlignment.Right;
        right.AddChild(_time);
        row.AddChild(right);

        _panel.AddChild(row);
        AddChild(_panel);
        UpdateTime();
        Paint(false);
    }

    private void Paint(bool hovered)
    {
        // Washed in its contractor's colour from the left, more strongly under the pointer.
        var color = Contract.ContractorColor;
        _panel.PanelOverride = new WGContractFrameBox
        {
            Fill = WGContractTheme.Mix(WGContractTheme.Panel, color, hovered ? 0.26f : 0.08f), FillRight = WGContractTheme.Panel,
            Rule = WGContractTheme.LineSoft, Bar = hovered ? color : null,
        };
    }

    protected override void DrawModeChanged()
    {
        base.DrawModeChanged();
        // The button's own constructor sets its draw mode before the row is built.
        if (_panel != null)
            Paint(DrawMode is DrawModeEnum.Hover or DrawModeEnum.Pressed);
    }

    /// <summary>The time left on a live contract; the time allowed for an offer.</summary>
    public void UpdateTime()
    {
        _time.Text = Contract.Status switch
        {
            WGContractStatus.Active when Contract.Deadline is { } deadline =>
                Loc.GetString("wg-contract-time-left", ("time", WGContractStyle.Clock(deadline - _timing.CurTime))).ToUpperInvariant(),
            WGContractStatus.Offered when Contract.Goal != null => Loc.GetString("wg-contract-card-time-round"),
            WGContractStatus.Offered => Loc.GetString("wg-contract-list-minutes", ("minutes", (int) Contract.Duration.TotalMinutes)).ToUpperInvariant(),
            _ => string.Empty,
        };
    }
}
