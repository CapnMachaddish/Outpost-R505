using Content.Shared.Shuttles.Components;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.DockingTube;

/// <summary>Looks up docking tubes' styles, dresses their pieces in them and works out the colour a ship gives them.</summary>
public sealed partial class WGDockingTubeStyleSystem : EntitySystem
{
    [Dependency] private IPrototypeManager _protos = default!;
    [Dependency] private ITileDefinitionManager _tiles = default!;

    /// <summary>Least brightness of a ship's colour on a tube. A darker one would leave the sprites black.</summary>
    private const float LeastValue = 0.75f;

    /// <summary>Most saturation. Purer blues and reds than this look black against space.</summary>
    private const float MostSaturation = 0.8f;

    /// <summary>Colours with less than this of their own are greys and whites, which would show the bare sprites.</summary>
    private const float LeastSaturation = 0.25f;

    private readonly HashSet<int> _floors = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<PrototypesReloadedEventArgs>(OnReloaded);
    }

    private void OnReloaded(PrototypesReloadedEventArgs args)
    {
        if (args.WasModified<WGDockingTubeStylePrototype>())
            _floors.Clear();
    }

    /// <summary>The style a housing or a piece has.</summary>
    public WGDockingTubeStylePrototype GetStyle(EntityUid uid)
    {
        return _protos.Index(Comp<WGDockingTubeVisualsComponent>(uid).Style);
    }

    /// <summary>The tile a style's passage is laid with.</summary>
    public int GetFloor(WGDockingTubeStylePrototype style)
    {
        return _tiles[style.Floor.Id].TileId;
    }

    /// <summary>Whether a tile is the floor of an extended docking tube, of any style.</summary>
    public bool IsFloor(Tile tile)
    {
        if (_floors.Count == 0)
        {
            foreach (var style in _protos.EnumeratePrototypes<WGDockingTubeStylePrototype>())
            {
                _floors.Add(GetFloor(style));
            }
        }

        return _floors.Contains(tile.TypeId);
    }

    /// <summary>Gives a new piece the style of its housing.</summary>
    public void Fit(EntityUid piece, EntityUid housing, WGDockingTubePiece kind)
    {
        var visuals = EnsureComp<WGDockingTubeVisualsComponent>(piece);
        var from = Comp<WGDockingTubeVisualsComponent>(housing);
        visuals.Style = from.Style;
        visuals.Look = from.Look;
        visuals.Piece = kind;
        Dirty(piece, visuals);
    }

    /// <summary>Changes what a passage tile is to its style, as the last one is another each step.</summary>
    public void SetPiece(EntityUid piece, WGDockingTubePiece kind)
    {
        if (!TryComp<WGDockingTubeVisualsComponent>(piece, out var visuals) || visuals.Piece == kind)
            return;

        visuals.Piece = kind;
        Dirty(piece, visuals);
    }

    public void SetLook(EntityUid piece, WGDockingTubeLook look)
    {
        if (!TryComp<WGDockingTubeVisualsComponent>(piece, out var visuals) || visuals.Look == look)
            return;

        visuals.Look = look;
        Dirty(piece, visuals);
    }

    /// <summary>
    /// The colour a ship gives its docking tubes: its radar colour, made readable. A ship that hides its name on radar
    /// hides its colour there too, so its tubes keep the style's own.
    /// </summary>
    public Color GetShipColor(EntityUid? grid, WGDockingTubeStylePrototype style)
    {
        if (!TryComp<IFFComponent>(grid, out var iff)
            || (iff.Flags & (IFFFlags.Hide | IFFFlags.HideLabel)) != 0 && (iff.Flags & IFFFlags.AlwaysShowColor) == 0)
            return style.FallbackColor;

        return Readable(iff.Color, style.FallbackColor);
    }

    /// <summary>
    /// Makes a colour fit to tint sprites with: dark and very pure ones are lightened, and whites and greys, which would leave the
    /// sprites as they are, lean towards the fallback.
    /// </summary>
    public static Color Readable(Color color, Color fallback)
    {
        var hsv = Color.ToHsv(color);
        if (hsv.Y < LeastSaturation)
            hsv = Color.ToHsv(Color.InterpolateBetween(color, fallback, 0.75f));

        hsv.Y = MathF.Min(hsv.Y, MostSaturation);
        hsv.Z = MathF.Max(hsv.Z, LeastValue);
        hsv.W = 1f;
        return Color.FromHsv(hsv);
    }
}
