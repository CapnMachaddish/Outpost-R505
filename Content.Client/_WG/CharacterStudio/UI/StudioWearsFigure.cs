using System.Numerics;
using Content.Client.Clickable;
using Content.Shared._WG.BodyRig;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Shared.Graphics.RSI;
using Robust.Shared.Input;
using Robust.Shared.Utility;

namespace Content.Client._WG.CharacterStudio.UI;

/// <summary>
/// A human figure seen from the front, each part a garment covers in its own colour: clicking one picks whose share of
/// the garment a limb wears, and clicking it again picks none.
/// </summary>
public sealed partial class StudioWearsFigure : Control
{
    private const int Zoom = 6;

    private static readonly Color Uncovered = Color.FromHex("#3A3E46");

    /// <summary>The colour of each of <see cref="BodyRigWear"/>.</summary>
    private static readonly Color[] Colours =
    {
        Color.FromHex("#8A8F99"),
        Color.FromHex("#4FA3E3"),
        Color.FromHex("#C77DDB"),
        Color.FromHex("#E8793A"),
        Color.FromHex("#F2C14E"),
        Color.FromHex("#3DBE8B"),
        Color.FromHex("#9BD84A"),
        Color.FromHex("#E5588F"),
        Color.FromHex("#D94B4B"),
        Color.FromHex("#6EE0E6"),
        Color.FromHex("#6F7BE8"),
        Color.FromHex("#8A8F99"),
        Color.FromHex("#B98B5E"),
    };

    [Dependency] private IResourceCache _res = default!;
    [Dependency] private IClickMapManager _clickMap = default!;

    private readonly RSI? _rsi;
    private BodyRigWear _hover;

    /// <summary>The part picked now.</summary>
    public BodyRigWear Wears;

    /// <summary>The garment, an index in <see cref="BodyRigRules.WarpedSlots"/>, or -1 for all of them.</summary>
    public int Slot;

    /// <summary>No limb is picked to dress.</summary>
    public bool Locked;

    public event Action<BodyRigWear>? Picked;

    public StudioWearsFigure()
    {
        IoCManager.InjectDependencies(this);
        if (_res.TryGetResource<RSIResource>(new ResPath($"/Textures/{BodyRigHuman.Rsi}"), out var resource))
            _rsi = resource.RSI;

        MinSize = new Vector2(BodyRigRules.FrameSize * Zoom, BodyRigRules.FrameSize * Zoom);
        HorizontalAlignment = HAlignment.Center;
        MouseFilter = MouseFilterMode.Stop;
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        if (_rsi == null)
            return;

        for (var i = 0; i < BodyRigHuman.Parts; i++)
        {
            if (!_rsi.TryGetState(BodyRigHuman.States[i], out var state))
                continue;

            // Once a limb is picked, what it doesn't wear fades.
            var wear = (BodyRigWear) (i + 1);
            var colour = Uncovered;
            if (Covers(wear))
            {
                colour = ColourOf(wear);
                if (wear == _hover)
                    colour = Color.InterpolateBetween(colour, Color.White, 0.5f);
                else if (!Locked && wear != Wears)
                    colour = Color.InterpolateBetween(colour, Uncovered, 0.55f);
            }

            handle.DrawTextureRect(state.GetFrame(RsiDirection.South, 0), PixelSizeBox, colour);
        }
    }

    private bool Covers(BodyRigWear wear)
    {
        return Slot < 0 || BodyRigRules.Covers(Slot, wear);
    }

    /// <summary>The colour a human part is shown in, here and on the limbs that wear its clothing.</summary>
    public static Color ColourOf(BodyRigWear wear)
    {
        return Colours[(int) wear];
    }

    /// <summary>The human part drawn on top at a point of the figure, if the garment covers it.</summary>
    private BodyRigWear At(Vector2 position)
    {
        if (_rsi == null || Locked)
            return BodyRigWear.None;

        var pixel = new Vector2i((int) (position.X / Zoom), (int) (position.Y / Zoom));
        for (var i = BodyRigHuman.Parts - 1; i >= 0; i--)
        {
            if (Covers((BodyRigWear) (i + 1))
                && _clickMap.IsOpaque(_rsi, BodyRigHuman.States[i], RsiDirection.South, 0, pixel))
                return (BodyRigWear) (i + 1);
        }

        return BodyRigWear.None;
    }

    protected override void KeyBindDown(GUIBoundKeyEventArgs args)
    {
        base.KeyBindDown(args);
        if (args.Function != EngineKeyFunctions.UIClick || At(args.RelativePosition) is var wear && wear == BodyRigWear.None)
            return;

        Picked?.Invoke(wear == Wears ? BodyRigWear.None : wear);
        args.Handle();
    }

    protected override void MouseMove(GUIMouseMoveEventArgs args)
    {
        base.MouseMove(args);
        _hover = At(args.RelativePosition);
    }

    protected override void MouseExited()
    {
        base.MouseExited();
        _hover = BodyRigWear.None;
    }
}
