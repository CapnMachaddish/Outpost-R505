using System.Numerics;
using Content.Client._WG.CombatConsole;
using Content.Client.Resources;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Shared.Input;

namespace Content.Client._WG.Drydock;

/// <summary>
/// A row of refit-mark lamps, Mk II upward, lit up to the mark the ship owns. Lamps from <see cref="MinSelect"/> up can be
/// clicked to pick the mark to buy; those up to it glow dimly and the picked one is framed.
/// </summary>
public sealed class WGDrydockTierPips : Control
{
    /// <summary>Mark numerals by tier, where tier 0 is Mk I.</summary>
    private static readonly string[] Numerals = { "I", "II", "III", "IV", "V", "VI" };

    private Font? _font;
    private string? _fontSkin;

    /// <summary>Refit tiers on offer.</summary>
    public int MaxTier { get; set; }

    /// <summary>Tier the ship owns; 0 is none.</summary>
    public int Tier { get; set; }

    /// <summary>Text on the first lamp in place of its numeral, for a single-tier line.</summary>
    public string? Label { get; set; }

    /// <summary>Whether the refit applies to the ship; otherwise every lamp is dark.</summary>
    public bool Lit { get; set; }

    /// <summary>Tier picked to buy; 0 is none.</summary>
    public int Selected { get; set; }

    /// <summary>Lowest tier that can be picked; 0 when none can.</summary>
    public int MinSelect
    {
        get => _minSelect;
        set
        {
            _minSelect = value;
            DefaultCursorShape = value > 0 ? CursorShape.Hand : CursorShape.Arrow;
        }
    }

    private int _minSelect;

    /// <summary>Raised with the tier of a lamp clicked while lamps can be picked.</summary>
    public event Action<int>? OnTierPressed;

    /// <summary>Roman numeral for a tier, where tier 0 is Mk I.</summary>
    public static string Mark(int tier)
    {
        return tier >= 0 && tier < Numerals.Length ? Numerals[tier] : (tier + 1).ToString();
    }

    public WGDrydockTierPips()
    {
        SetHeight = 26;
        MinWidth = 96;
        MouseFilter = MouseFilterMode.Stop;
    }

    protected override void KeyBindDown(GUIBoundKeyEventArgs args)
    {
        base.KeyBindDown(args);
        if (args.Function != EngineKeyFunctions.UIClick || MinSelect == 0)
            return;

        var count = LampCount();
        if (count == 0)
            return;

        var gap = 3 * UIScale;
        var width = (PixelWidth - gap * (count - 1)) / count;
        var lamp = Math.Clamp((int) (args.RelativePixelPosition.X / (width + gap)), 0, count - 1);
        OnTierPressed?.Invoke(lamp + 1);
        args.Handle();
    }

    private int LampCount()
    {
        return Math.Clamp(MaxTier, 0, Numerals.Length - 1);
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);
        var count = LampCount();
        if (count == 0)
            return;

        var skin = WGInstrumentTheme.Skin;
        if (_fontSkin != skin.Id)
        {
            _font = IoCManager.Resolve<IResourceCache>().GetFont(skin.MenuFonts, 12);
            _fontSkin = skin.Id;
        }

        var gap = 3 * UIScale;
        var width = (PixelWidth - gap * (count - 1)) / count;
        for (var i = 0; i < count; i++)
        {
            var box = UIBox2.FromDimensions(new Vector2(i * (width + gap), 0), new Vector2(width, PixelHeight));
            var owned = Lit && i < Tier;
            var picked = MinSelect > 0 && i >= Tier && i < Selected;
            var lit = owned || picked;
            var color = i == count - 1 ? skin.Good : skin.Accent;
            var face = owned ? color : Color.InterpolateBetween(skin.Ink, color, 0.5f);
            var inner = WGConsoleAnnunciator.Face(handle, box, UIScale, face, lit);
            if (picked && i == Selected - 1)
                handle.DrawRect(box, color, filled: false);
            var text = lit ? WGInstrumentTheme.Digital ? color : skin.Ink : skin.TextMuted;
            var numeral = i == 0 && Label != null ? Label : Numerals[i + 1];
            var scale = WGInstrumentText.FitScale(handle, _font!, numeral, UIScale, inner.Width - 2 * UIScale, inner.Height);
            if (scale == 0)
                continue;
            var size = handle.GetDimensions(_font!, numeral, scale).X;
            handle.DrawString(_font!, inner.Center - new Vector2(size / 2, _font!.GetHeight(scale) / 2f), numeral, scale, text);
        }
    }
}
