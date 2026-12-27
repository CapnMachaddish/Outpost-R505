using System.Globalization;
using System.Linq;
using System.Numerics;
using Content.Shared._WG.Contracts;
using Content.Shared._WG.Lattice;
using Content.Shared.CCVar;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Shared.Configuration;
using Robust.Shared.Input;
using Robust.Shared.Timing;
using static Content.Client._WG.Contracts.WGContractKeyIcon;

namespace Content.Client._WG.Contracts;

/// <summary>The sector chart: starfield, Lattice bands, Kyphrus, worlds, stations and contract markers. Right-drag pans, wheel zooms, click picks.</summary>
public sealed partial class WGContractMapControl : Control
{
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IEntityManager _entManager = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IConfigurationManager _cfg = default!;

    /// <summary>The reach the zoom buttons step through, in metres from the middle to the chart's ring of bearings.</summary>
    private static readonly float[] Stops = { 2000f, 3000f, 6000f, 12000f, 24000f, 60000f, 140000f };

    /// <summary>The wheel's limits, the buttons' first and last stops, so both reach as far.</summary>
    private static readonly float MinReach = Stops[0];
    private static readonly float MaxReach = Stops[^1];
    private const float ZoomStep = 1.2f;

    /// <summary>The share of the chart's shorter side, from its middle, that the reach spans.</summary>
    private const float ReachShare = 0.47f;

    /// <summary>The Coda's sites' nearest and furthest reach, and where its name is set, in metres.</summary>
    private const float CodaSitesNear = 92000f;
    private const float CodaSitesFar = 130000f;
    private const float CodaLabelAt = 88000f;

    private const float PulseSeconds = 1.8f;
    private const float SpinSeconds = 36f;

    /// <summary>Seconds each garbling of a title in the Coda holds before it flickers to another.</summary>
    private const float GarbleSeconds = 0.6f;

    /// <summary>Bearings each band edge is traced along, round Kyphrus.</summary>
    private const int ContourSamples = 360;

    /// <summary>The unit direction on screen of each traced bearing, counted anticlockwise from east as the sector is.</summary>
    private static readonly Vector2[] Bearings = MakeBearings();

    private const string ArtPath = "/Textures/_WG/Contracts/Map/";

    private static readonly Color Peach = Color.FromHex("#ffbe8c");
    private static readonly Color PlanetName = Color.FromHex("#e9dccf");
    private static readonly Color KyphrusLabel = Color.FromHex("#ffc89a");
    private static readonly Color StationRing = Color.FromHex("#dfe5ee");
    private static readonly Color Footnote = Color.FromHex("#a7afbd");
    private static readonly Color PillBack = Color.FromHex("#090a0e").WithAlpha(0.94f);
    private static readonly Color CodaSub = Color.FromHex("#d99aa6");
    private static readonly Color CodaRing = Color.FromHex("#e8546e").WithAlpha(0.5f);

    /// <summary>How much bigger than the planet itself a world's art is drawn, for one whose rings reach past it.</summary>
    private static readonly Dictionary<string, float> WorldFrames = new() { ["Thrascias"] = 2.05f };

    public event Action<int>? OnSelect;

    private readonly Texture? _starfield;
    private readonly Texture? _kyphrus;
    private readonly Texture? _static;
    private readonly Dictionary<string, Texture> _worldArt = new();
    private readonly List<WGContractView> _offers = new();
    private readonly List<WGContractView> _taken = new();
    private readonly List<Marker> _markers = new();
    private WGContractMapContext? _context;

    /// <summary>Each band edge past the first, traced from the field: its distance from Kyphrus in metres along every bearing.</summary>
    private readonly List<float[]> _contours = new();
    private WGContractMapContext? _contoursFor;

    /// <summary>Where the Coda's edge comes nearest, in metres, worked out once per traced field.</summary>
    private float _codaNearest = 66000f;

    /// <summary>Radius arrays reused from frame to frame, so drawing the bands allocates nothing.</summary>
    private readonly List<float[]> _ringPool = new();
    private int _ringsUsed;

    /// <summary>Every contract the chart draws, filled again each frame.</summary>
    private readonly List<WGContractView> _all = new();

    /// <summary>Vertices reused by every strip and fan the chart draws; the engine copies them as each is drawn.</summary>
    private static DrawVertexUV2DColor[] _scratch = new DrawVertexUV2DColor[1024];

    private static readonly List<Vector2> NoStops = new();
    private string[]? _footnote;
    private int? _selected;
    private int _central;

    private Vector2 _centre;
    private float _reach = 24000f;
    private bool _panning;
    private Vector2 _lastPointer;
    private Vector2? _hover;

    /// <summary>A marker on screen: one contract, or the gathering in the middle when zoomed out.</summary>
    private sealed class Marker
    {
        public Vector2 At;
        public WGContractView? Contract;
        public float Radius;
    }

    public WGContractMapControl()
    {
        IoCManager.InjectDependencies(this);
        RectClipContent = true;
        MouseFilter = MouseFilterMode.Stop;
        var cache = IoCManager.Resolve<IResourceCache>();
        _starfield = Art(cache, "starfield");
        _kyphrus = Art(cache, "kyphrus");
        _static = Art(cache, "coda_static");
        foreach (var world in new[] { "Fervidus", "Merak", "Verda", "Aerumna", "Thrascias", "Carcinoma" })
        {
            if (Art(cache, world.ToLowerInvariant()) is { } texture)
                _worldArt[world] = texture;
        }
    }

    private static Texture? Art(IResourceCache cache, string name)
    {
        return cache.TryGetResource<TextureResource>(ArtPath + name + ".png", out var resource) ? resource.Texture : null;
    }

    /// <summary>Shows offers and the viewer's own contracts over the chart, with one picked out.</summary>
    public void Update(IEnumerable<WGContractView> offers, IEnumerable<WGContractView> taken, WGContractMapContext? context, int? selected)
    {
        _offers.Clear();
        _offers.AddRange(offers);
        _taken.Clear();
        _taken.AddRange(taken);
        _context = context;
        _selected = selected;
        // Each state brings a new context, so the field is compared rather than the object.
        if (!SameField(_contoursFor, context))
            TraceEdges();
    }

    /// <summary>Whether two contexts trace the same band edges, so the last tracing still holds.</summary>
    private static bool SameField(WGContractMapContext? a, WGContractMapContext? b)
    {
        if (a == null || b == null)
            return a == b;

        return a.Reach.Equals(b.Reach)
               && a.Bands.Select(band => band.Inner).SequenceEqual(b.Bands.Select(band => band.Inner))
               && a.Thresholds.SequenceEqual(b.Thresholds)
               && a.FieldAnchors.SequenceEqual(b.FieldAnchors)
               && a.FieldStrengths.SequenceEqual(b.FieldStrengths);
    }

    /// <summary>Picks out a contract. A newly picked one folded into the gathering in the middle zooms the chart in to show it.</summary>
    public void SetSelected(int? selected)
    {
        if (selected == _selected)
            return;

        _selected = selected;
        if (selected is { } id && Find(id) is { } contract && Gathered(contract))
            Look(Vector2.Zero, 24000f);
    }

    /// <summary>A contract the chart shows, by id.</summary>
    private WGContractView? Find(int id)
    {
        foreach (var contract in _offers)
        {
            if (contract.Id == id)
                return contract;
        }

        foreach (var contract in _taken)
        {
            if (contract.Id == id)
                return contract;
        }

        return null;
    }

    /// <summary>Points the view at a spot, reaching a distance in metres from it to the ring of bearings.</summary>
    public void Look(Vector2 centre, float reach)
    {
        _reach = Math.Clamp(reach, MinReach, MaxReach);
        SetCentre(centre);
    }

    #region View

    /// <summary>Pixels per metre at the current zoom.</summary>
    private float Scale => PixelSize.X > 0 ? MathF.Min(PixelSize.X, PixelSize.Y) * ReachShare / _reach : 0f;

    /// <summary>How the chart's sizes grow as it zooms in, against the 24 km zoom.</summary>
    private float Growth => 24000f / _reach;

    /// <summary>Zoom levels: 0 close in, 1 the Unison, 2 the bands, 3 out to the Coda's sites.</summary>
    private int Level => _reach <= 16000f ? 0 : _reach <= 40000f ? 1 : _reach <= 100000f ? 2 : 3;

    private Vector2 ToView(Vector2 world)
    {
        return (Vector2) PixelSize / 2f + new Vector2(world.X - _centre.X, _centre.Y - world.Y) * Scale;
    }

    private Vector2 ToWorld(Vector2 pixel)
    {
        var scale = Scale;
        if (scale <= 0f)
            return _centre;

        var offset = (pixel - (Vector2) PixelSize / 2f) / scale;
        return _centre + new Vector2(offset.X, -offset.Y);
    }

    private void ZoomAt(Vector2 pixel, float reach)
    {
        if (PixelSize.X <= 0)
            return;

        var anchor = ToWorld(pixel);
        _reach = Math.Clamp(reach, MinReach, MaxReach);
        var offset = (pixel - (Vector2) PixelSize / 2f) / Scale;
        SetCentre(anchor - new Vector2(offset.X, -offset.Y));
    }

    private void SetCentre(Vector2 centre)
    {
        _centre = Vector2.Clamp(centre, new Vector2(-MaxReach), new Vector2(MaxReach));
    }

    /// <summary>The next zoom stop in or out from the current reach, or the current reach past the last stop that way.</summary>
    private float Step(bool zoomIn)
    {
        return zoomIn
            ? Stops.Where(s => s < _reach * 0.99f).DefaultIfEmpty(_reach).Max()
            : Stops.Where(s => s > _reach * 1.01f).DefaultIfEmpty(_reach).Min();
    }

    #endregion

    #region Input

    private (UIBox2 In, UIBox2 Out) ZoomButtons()
    {
        var size = 36f * UIScale;
        var right = PixelSize.X - 26f * UIScale;
        var top = 22f * UIScale;
        return (new UIBox2(right - size * 2f - 6f * UIScale, top, right - size - 6f * UIScale, top + size),
            new UIBox2(right - size, top, right, top + size));
    }

    protected override void KeyBindDown(GUIBoundKeyEventArgs args)
    {
        base.KeyBindDown(args);
        var position = args.RelativePixelPosition;
        if (args.Function == EngineKeyFunctions.UIRightClick)
        {
            _panning = true;
            _lastPointer = position;
            args.Handle();
            return;
        }

        if (args.Function != EngineKeyFunctions.UIClick)
            return;

        args.Handle();
        var (zoomIn, zoomOut) = ZoomButtons();
        if (zoomIn.Contains(position))
        {
            ZoomAt((Vector2) PixelSize / 2f, Step(true));
            return;
        }

        if (zoomOut.Contains(position))
        {
            ZoomAt((Vector2) PixelSize / 2f, Step(false));
            return;
        }

        if (MarkerAt(position) is not { } marker)
            return;

        if (marker.Contract is { } contract)
        {
            _selected = contract.Id;
            OnSelect?.Invoke(contract.Id);
            return;
        }

        // The gathering in the middle: in a step, on Kyphrus.
        ZoomAt(marker.At, Step(true));
    }

    protected override void KeyBindUp(GUIBoundKeyEventArgs args)
    {
        base.KeyBindUp(args);
        if (args.Function != EngineKeyFunctions.UIRightClick)
            return;

        _panning = false;
        args.Handle();
    }

    protected override void MouseMove(GUIMouseMoveEventArgs args)
    {
        base.MouseMove(args);
        var position = args.RelativePixelPosition;
        _hover = position;
        if (!_panning)
            return;

        var delta = position - _lastPointer;
        _lastPointer = position;
        var scale = Scale;
        if (scale > 0f)
            SetCentre(_centre - new Vector2(delta.X, -delta.Y) / scale);
    }

    protected override void MouseExited()
    {
        base.MouseExited();
        _hover = null;
        _panning = false;
    }

    protected override void MouseWheel(GUIMouseWheelEventArgs args)
    {
        base.MouseWheel(args);
        if (args.Delta.Y == 0f)
            return;

        ZoomAt(args.RelativePixelPosition, _reach * MathF.Pow(ZoomStep, -args.Delta.Y));
        args.Handle();
    }

    private Marker? MarkerAt(Vector2 pixel)
    {
        Marker? best = null;
        var nearest = float.MaxValue;
        foreach (var marker in _markers)
        {
            var distance = (marker.At - pixel).Length();
            if (distance > marker.Radius + 3f * UIScale || distance >= nearest)
                continue;

            nearest = distance;
            best = marker;
        }

        return best;
    }

    #endregion

    #region Layout

    /// <summary>A world's planet, across, in pixels: larger as the chart zooms in, within bounds.</summary>
    private float PlanetSize()
    {
        return Math.Clamp(40f * MathF.Pow(Growth, 0.6f), 12f, 72f) * UIScale;
    }

    /// <summary>The side of its world a planet's name is set on: away from Kyphrus along its stronger axis.</summary>
    private static Vector2 Side(Vector2 position)
    {
        return MathF.Abs(position.X) > MathF.Abs(position.Y)
            ? new Vector2(MathF.Sign(position.X), 0f)
            : new Vector2(0f, -MathF.Sign(position.Y));
    }

    /// <summary>Where a contract's marker sits on screen: its exact spot, its site's middle, beside its world, by its station or along its route.</summary>
    private Vector2? MarkerPoint(WGContractView contract, int onFoot)
    {
        if (contract.Coordinates is { } exact)
            return ToView(exact);

        if (contract.Map is not { } map)
            return null;

        if (map.World != null && map.Centre is { } world)
        {
            var at = ToView(world);
            var size = PlanetSize();
            return Side(world).X != 0f
                ? at - new Vector2(0f, size / 2f + 15f * UIScale)
                : at + new Vector2(size / 2f + 15f * UIScale, 0f);
        }

        if (map.Centre is { } centre)
            return ToView(centre);

        switch (map.Route.Count)
        {
            case 0:
                return null;
            case 1:
            {
                // Work on foot sits below its station, side by side.
                var x = (onFoot % 2 == 0 ? 1f : -1f) * (26f + onFoot / 2 * 26f);
                return ToView(map.Route[0]) + new Vector2(x, 48f) * UIScale;
            }
            default:
                return ToView(Vector2.Lerp(map.Route[^2], map.Route[^1], 0.6f));
        }
    }

    private static Vector2? WorldPoint(WGContractView contract)
    {
        if (contract.Coordinates is { } exact)
            return exact;

        if (contract.Map is not { } map)
            return null;

        return map.Centre ?? (map.Route.Count > 0 ? map.Route[^1] : null);
    }

    /// <summary>Whether a contract's marker joins the gathering in the middle at this zoom.</summary>
    private bool Gathered(WGContractView contract)
    {
        var reach = Level switch { 2 => 16000f, 3 => 22000f, _ => -1f };
        return reach > 0f && WorldPoint(contract) is { } world && world.Length() < reach;
    }

    private void BuildMarkers()
    {
        _markers.Clear();
        _central = 0;
        var onFoot = new Dictionary<Vector2, int>();
        foreach (var contract in _offers.Concat(_taken))
        {
            if (WorldPoint(contract) == null)
                continue;

            if (Gathered(contract))
            {
                _central++;
                continue;
            }

            var count = 0;
            if (contract.Map is { Route.Count: 1, Centre: null } map)
            {
                count = onFoot.GetValueOrDefault(map.Route[0]);
                onFoot[map.Route[0]] = count + 1;
            }

            if (MarkerPoint(contract, count) is not { } at)
                continue;

            var radius = (contract.Goal != null ? 15f : contract.Story != null ? 10.5f : 12f) * UIScale;
            _markers.Add(new Marker { At = at, Contract = contract, Radius = radius });
        }

        if (_central > 0)
            _markers.Add(new Marker { At = ToView(Vector2.Zero), Radius = 20f * UIScale });
    }

    private static bool Taken(WGContractView contract) => contract.Status == WGContractStatus.Active;

    private static bool Locked(WGContractView contract) => contract.Locked != null;

    #endregion

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);
        var size = (Vector2) PixelSize;
        handle.DrawRect(new UIBox2(Vector2.Zero, size), WGContractTheme.Sky);
        if (size.X <= 0f || size.Y <= 0f)
            return;

        var time = (float) _timing.RealTime.TotalSeconds;
        _ringsUsed = 0;
        BuildMarkers();
        DrawSky(handle, size);
        DrawCoda(handle);
        DrawBands(handle);
        DrawCodaRings(handle);
        DrawWarmth(handle);
        DrawKyphrus(handle);
        DrawOrbits(handle);
        DrawKyphrusName(handle);
        DrawBearings(handle, size);
        DrawBandNames(handle);
        DrawCodaName(handle, time);
        _all.Clear();
        _all.AddRange(_offers);
        _all.AddRange(_taken);
        foreach (var contract in _all)
        {
            DrawRoute(handle, contract);
        }

        foreach (var contract in _all)
        {
            DrawArea(handle, contract, time);
        }

        DrawWorlds(handle);
        foreach (var contract in _all)
        {
            DrawWorldRing(handle, contract);
        }

        DrawAnchors(handle);
        DrawStations(handle);
        DrawWaypoints(handle, time);
        DrawShip(handle);
        foreach (var marker in _markers)
        {
            DrawMarker(handle, marker, time);
        }

        DrawScanlines(handle, size);
        DrawVignette(handle, size);
        DrawFrame(handle, size);
        DrawPills(handle);
    }

    #region Backdrop

    /// <summary>The starfield, covering the chart.</summary>
    private void DrawSky(DrawingHandleScreen handle, Vector2 size)
    {
        if (_starfield == null)
            return;

        var aspect = (float) _starfield.Width / _starfield.Height;
        var width = MathF.Max(size.X, size.Y * aspect);
        var box = new Vector2(width, width / aspect);
        var corner = (size - box) / 2f;
        handle.DrawTextureRect(_starfield, new UIBox2(corner, corner + box));
    }

    /// <summary>Past the Coda's edge, its static, fading in over the edge, and a red stain deepening outward.</summary>
    private void DrawCoda(DrawingHandleScreen handle)
    {
        if (_context == null || _context.Bands.Count < 2)
            return;

        var origin = ToView(Vector2.Zero);
        var last = _context.Bands.Count - 1;
        var edge = Ring(last);
        var lip = Ring(last, 40f * UIScale);
        var deep = Ring(last, 80f * UIScale);
        var far = Flat((PixelSize.X + PixelSize.Y) * 2f + deep.Max());
        if (_static != null)
        {
            var tile = 210f * UIScale;
            Between(handle, origin, edge, lip, Color.White.WithAlpha(0f), Color.White.WithAlpha(0.6f), _static, tile);
            Between(handle, origin, lip, far, Color.White.WithAlpha(0.6f), Color.White.WithAlpha(0.6f), _static, tile);
        }

        var stain = Color.FromHex("#5a0a28");
        Between(handle, origin, edge, deep, stain.WithAlpha(0f), stain.WithAlpha(0.45f));
        Between(handle, origin, deep, far, stain.WithAlpha(0.45f), stain.WithAlpha(0.45f));
    }

    /// <summary>The Lattice bands as glowing rings that follow the live field.</summary>
    private void DrawBands(DrawingHandleScreen handle)
    {
        if (_context == null || _context.Bands.Count < 2)
            return;

        var origin = ToView(Vector2.Zero);
        var middle = Flat(0f);
        for (var i = _context.Bands.Count - 1; i >= 1; i--)
        {
            var color = WGContractTheme.BandColor(i - 1);
            var ring = Ring(i);
            Between(handle, origin, middle, ring, color.WithAlpha(0.04f), color.WithAlpha(0.04f));
            Between(handle, origin, Ring(i, -22f * UIScale), ring, color.WithAlpha(0f), color.WithAlpha(0.13f));
            Between(handle, origin, ring, Ring(i, 14f * UIScale), color.WithAlpha(0.33f), color.WithAlpha(0f));
            Between(handle, origin, Ring(i, -0.5f * UIScale), Ring(i, 0.5f * UIScale), color.WithAlpha(0.67f), color.WithAlpha(0.67f));
        }
    }

    /// <summary>Traces each band edge along every bearing from the field; plain circles without one.</summary>
    private void TraceEdges()
    {
        _contoursFor = _context;
        _contours.Clear();
        if (_context is not { Bands.Count: > 1 } context)
            return;

        var anchors = WGContractTheme.Anchors(context);
        var field = context.Reach > 0f && anchors.Count > 0 && context.Thresholds.Count >= context.Bands.Count - 1;
        for (var ring = 1; ring < context.Bands.Count; ring++)
        {
            var edge = context.Bands[ring].Inner;
            var radii = new float[ContourSamples];
            for (var k = 0; k < ContourSamples; k++)
            {
                radii[k] = field ? EdgeAlong(k, edge, context.Thresholds[ring - 1], anchors, context.Reach) : edge;
            }

            _contours.Add(radii);
        }

        _codaNearest = float.MaxValue;
        for (var k = 0; k < ContourSamples; k++)
        {
            _codaNearest = MathF.Min(_codaNearest, EdgeAt(context.Bands.Count - 1, k));
        }
    }

    /// <summary>How far out along a bearing the field falls to a threshold: where that band edge lies that way.</summary>
    private static float EdgeAlong(int sample, float edge, float threshold, List<(Vector2 Position, float Strength)> anchors, float reach)
    {
        var angle = MathF.Tau * sample / ContourSamples;
        var direction = new Vector2(MathF.Cos(angle), MathF.Sin(angle));
        var near = edge;
        var far = edge;
        if (WGLatticeMath.Field(direction * edge, anchors, reach) >= threshold)
        {
            // Still held at the usual edge: the edge lies further out.
            for (var i = 0; i < 12 && WGLatticeMath.Field(direction * far, anchors, reach) >= threshold; i++)
            {
                near = far;
                far *= 1.25f;
            }
        }
        else
        {
            for (var i = 0; i < 12 && WGLatticeMath.Field(direction * near, anchors, reach) < threshold; i++)
            {
                far = near;
                near *= 0.8f;
            }
        }

        for (var i = 0; i < 16; i++)
        {
            var mid = (near + far) / 2f;
            if (WGLatticeMath.Field(direction * mid, anchors, reach) >= threshold)
                near = mid;
            else
                far = mid;
        }

        return (near + far) / 2f;
    }

    /// <summary>A band edge's distance from Kyphrus along one traced bearing, in metres.</summary>
    private float EdgeAt(int ring, int sample)
    {
        return ring - 1 < _contours.Count ? _contours[ring - 1][sample] : _context?.Bands[ring].Inner ?? 0f;
    }

    /// <summary>A band edge on screen: its radius in pixels along every traced bearing, moved out by <paramref name="add"/> pixels.</summary>
    private float[] Ring(int ring, float add = 0f)
    {
        var scale = Scale;
        var radii = Radii();
        for (var k = 0; k < ContourSamples; k++)
        {
            radii[k] = MathF.Max(0f, EdgeAt(ring, k) * scale + add);
        }

        return radii;
    }

    private float[] Flat(float radius)
    {
        var radii = Radii();
        for (var k = 0; k < ContourSamples; k++)
        {
            radii[k] = radius;
        }

        return radii;
    }

    /// <summary>A radius array for this frame, from the pool.</summary>
    private float[] Radii()
    {
        if (_ringsUsed == _ringPool.Count)
            _ringPool.Add(new float[ContourSamples]);

        return _ringPool[_ringsUsed++];
    }

    /// <summary>The shared vertex buffer, at least <paramref name="count"/> long.</summary>
    private static DrawVertexUV2DColor[] Scratch(int count)
    {
        if (_scratch.Length < count)
            _scratch = new DrawVertexUV2DColor[count];

        return _scratch;
    }

    private static Vector2[] MakeBearings()
    {
        var bearings = new Vector2[ContourSamples];
        for (var k = 0; k < ContourSamples; k++)
        {
            var angle = MathF.Tau * k / ContourSamples;
            // The sector's north is up the screen, so its y runs the other way.
            bearings[k] = new Vector2(MathF.Cos(angle), -MathF.Sin(angle));
        }

        return bearings;
    }

    /// <summary>A shaded band between two traced curves, optionally textured.</summary>
    private static void Between(DrawingHandleScreen handle, Vector2 centre, float[] inner, float[] outer, Color innerColor, Color outerColor,
        Texture? texture = null, float tile = 1f)
    {
        var steps = innerColor == outerColor ? 1 : WGContractTheme.GradientSteps;
        var count = (ContourSamples + 1) * 2;
        var strip = Scratch(count);
        for (var step = 0; step < steps; step++)
        {
            var near = (float) step / steps;
            var far = (float) (step + 1) / steps;
            var nearColor = WGContractTheme.Lit(Color.InterpolateBetween(innerColor, outerColor, near));
            var farColor = WGContractTheme.Lit(Color.InterpolateBetween(innerColor, outerColor, far));
            for (var i = 0; i <= ContourSamples; i++)
            {
                var k = i % ContourSamples;
                var a = centre + Bearings[k] * (inner[k] + (outer[k] - inner[k]) * near);
                var b = centre + Bearings[k] * (inner[k] + (outer[k] - inner[k]) * far);
                strip[i * 2] = new DrawVertexUV2DColor(a, a / tile, nearColor);
                strip[i * 2 + 1] = new DrawVertexUV2DColor(b, b / tile, farColor);
            }

            handle.DrawPrimitives(DrawPrimitiveTopology.TriangleStrip, texture ?? Texture.White, strip.AsSpan(0, count));
        }
    }

    /// <summary>The Coda's sites, between two dashed red rings, once the chart is zoomed out to the bands.</summary>
    private void DrawCodaRings(DrawingHandleScreen handle)
    {
        if (Level < 2)
            return;

        var origin = ToView(Vector2.Zero);
        foreach (var reach in new[] { CodaSitesNear, CodaSitesFar })
        {
            DashedCircle(handle, origin, reach * Scale, CodaRing, 1f * UIScale, 4f, 4f, 0f);
        }

        if (Level != 3)
            return;

        var text = Loc.GetString("wg-contract-map-coda-sites", ("near", (int) (CodaSitesNear / 1000f)), ("far", (int) (CodaSitesFar / 1000f)));
        var font = WGContractTheme.Display(10);
        var dims = WGContractTheme.MeasureSpaced(font, text, UIScale, 0.22f);
        var at = ToView(new Vector2(0f, CodaSitesNear)) + new Vector2(-dims.X / 2f, 8f * UIScale);
        GlowText(handle, font, at, text, WGContractTheme.Coda, 0.22f);
    }

    /// <summary>A warm glow round Kyphrus, wider than it is tall.</summary>
    private void DrawWarmth(DrawingHandleScreen handle)
    {
        var width = KyphrusWidth();
        var warm = Color.FromHex("#ff9650");
        Fan(handle, ToView(Vector2.Zero), width * 0.9f * 0.7f, width * 0.55f * 0.7f, warm.WithAlpha(0.16f), warm.WithAlpha(0f));
    }

    private float KyphrusWidth()
    {
        // Closer in than 8 km it grows no more, or it would cover the stations round Central.
        return 520f / 808f * MathF.Min(PixelSize.X, PixelSize.Y) * MathF.Pow(MathF.Min(Growth, 3f), 0.45f);
    }

    private void DrawKyphrus(DrawingHandleScreen handle)
    {
        if (_kyphrus == null)
            return;

        var at = ToView(Vector2.Zero);
        var width = KyphrusWidth();
        var height = width * _kyphrus.Height / _kyphrus.Width;
        handle.DrawTextureRect(_kyphrus, new UIBox2(at - new Vector2(width, height) / 2f, at + new Vector2(width, height) / 2f));
    }

    /// <summary>Each world's orbit round Kyphrus, dashed in a faint peach.</summary>
    private void DrawOrbits(DrawingHandleScreen handle)
    {
        if (_context == null)
            return;

        var origin = ToView(Vector2.Zero);
        foreach (var world in _context.Worlds)
        {
            DashedCircle(handle, origin, world.Position.Length() * Scale, Peach.WithAlpha(0.22f), 1f * UIScale, 4f, 4f, 0f);
        }
    }

    /// <summary>KYPHRUS, spaced wide and glowing, under the black hole while zoomed in.</summary>
    private void DrawKyphrusName(DrawingHandleScreen handle)
    {
        if (Level >= 2 || _kyphrus == null)
            return;

        var text = Loc.GetString("wg-contract-map-kyphrus");
        var font = WGContractTheme.Display(12);
        var dims = WGContractTheme.MeasureSpaced(font, text, UIScale, 0.5f);
        var height = KyphrusWidth() * _kyphrus.Height / _kyphrus.Width;
        var at = ToView(Vector2.Zero) + new Vector2(-dims.X / 2f, height * 0.36f);
        GlowText(handle, font, at, text, KyphrusLabel, 0.5f, Color.FromHex("#ffa05a").WithAlpha(0.6f));
    }

    /// <summary>Ticks every ten degrees round the chart, longer every thirty, with the bearings set along them.</summary>
    private void DrawBearings(DrawingHandleScreen handle, Vector2 size)
    {
        var middle = size / 2f;
        var ring = MathF.Min(size.X, size.Y) * (388f / 808f);
        var font = WGContractTheme.Mono(9);
        for (var bearing = 0; bearing < 360; bearing += 10)
        {
            var major = bearing % 30 == 0;
            var angle = bearing * MathF.PI / 180f;
            var direction = new Vector2(MathF.Sin(angle), -MathF.Cos(angle));
            var length = (major ? 11f : 5f) * UIScale;
            handle.DrawLine(middle + direction * ring, middle + direction * (ring - length),
                WGContractTheme.Lit(WGContractTheme.Amber.WithAlpha(major ? 0.75f : 0.35f)));
            if (!major)
                continue;

            // Set along the ring, its top facing out, as a bezel's numbers are.
            var text = bearing.ToString("000", CultureInfo.InvariantCulture);
            var dims = handle.GetDimensions(font, text, UIScale);
            var old = handle.GetTransform();
            var centre = middle + direction * (ring - 13f * UIScale - dims.Y / 2f);
            handle.SetTransform(Matrix3x2.CreateRotation(angle) * Matrix3x2.CreateTranslation(centre) * old);
            handle.DrawString(font, -dims / 2f, text, UIScale, WGContractTheme.Lit(WGContractTheme.Amber.WithAlpha(0.7f)));
            handle.SetTransform(old);
        }
    }

    /// <summary>Each band's name and edge, up and to the right of Kyphrus on its ring, glowing in its colour.</summary>
    private void DrawBandNames(DrawingHandleScreen handle)
    {
        if (_context == null || _context.Bands.Count < 2)
            return;

        var font = WGContractTheme.Display(10);
        var bands = _context.Bands;
        for (var i = 1; i < bands.Count; i++)
        {
            // Zoomed right out, the two inner rings are too close in to name.
            if (Level == 3 && i < 3)
                continue;

            var color = WGContractTheme.BandColor(i - 1);
            // The edge as it lies along the label's bearing, so a ring a lost anchor has pulled in says how far.
            var edge = EdgeAt(i, ContourSamples / 8);
            var text = Loc.GetString("wg-contract-map-band", ("band", bands[i - 1].Name.ToUpperInvariant()), ("km", (int) MathF.Round(edge / 1000f)));
            var point = ToView(Vector2.Zero) + Bearings[ContourSamples / 8] * edge * Scale;
            if (point.X < 40f * UIScale || point.X > PixelSize.X - 40f * UIScale || point.Y < 40f * UIScale || point.Y > PixelSize.Y - 40f * UIScale)
                continue;

            var dims = WGContractTheme.MeasureSpaced(font, text, UIScale, 0.22f);
            var left = point.X + 8f * UIScale + dims.X > PixelSize.X - 18f * UIScale ? point.X - 8f * UIScale - dims.X : point.X + 8f * UIScale;
            GlowText(handle, font, new Vector2(left, point.Y - 16f * UIScale), text, color, 0.22f);
        }
    }

    /// <summary>The Coda's name, garbled and split in red and cyan, below and left of Kyphrus past its edge, with what it means.</summary>
    private void DrawCodaName(DrawingHandleScreen handle, float time)
    {
        var point = ToView(Vector2.Zero) + new Vector2(-0.707f, 0.707f) * CodaLabelAt * Scale;
        if (point.X < 30f * UIScale || point.X > PixelSize.X - 30f * UIScale || point.Y < 30f * UIScale || point.Y > PixelSize.Y - 30f * UIScale)
            return;

        var text = Loc.GetString("wg-contract-map-coda");
        var font = WGContractTheme.Display(16);
        var at = point + new Vector2(-30f, -24f) * UIScale;
        WGContractTheme.DrawSpacedRaw(handle, font, at + new Vector2(2f * UIScale, 0f), text, Color.FromHex("#ff3c5a").WithAlpha(0.75f), UIScale, 0.4f);
        WGContractTheme.DrawSpacedRaw(handle, font, at - new Vector2(2f * UIScale, 0f), text, Color.FromHex("#5ac8ff").WithAlpha(0.55f), UIScale, 0.4f);
        WGContractTheme.DrawSpacedRaw(handle, font, at, text, WGContractTheme.Coda, UIScale, 0.4f);

        // Two of its letters lost to static, as names garble out there.
        if (_static != null)
        {
            var extra = font.GetHeight(UIScale) * 0.4f;
            var x = at.X;
            var index = 0;
            foreach (var rune in text.EnumerateRunes())
            {
                var advance = (font.GetCharMetrics(rune, UIScale)?.Advance ?? 0) + extra;
                if (index == 2 || index == 5)
                {
                    var box = new UIBox2(x, at.Y + 2f * UIScale, x + advance - extra, at.Y + font.GetHeight(UIScale));
                    var shift = (int) (time * 8f) % 4 * 40f;
                    handle.DrawRect(box, WGContractTheme.Lit(WGContractTheme.Sky.WithAlpha(0.6f)));
                    handle.DrawTextureRectRegion(_static, box, new UIBox2(shift, 0f, shift + 40f, 40f), WGContractTheme.Coda);
                }

                x += advance;
                index++;
            }
        }

        // Where the Coda comes nearest, since FTL fails from there.
        var nearest = _context is { Bands.Count: > 1 } ? _codaNearest : 66000f;
        var sub = Loc.GetString("wg-contract-map-coda-sub", ("km", (int) MathF.Round(nearest / 1000f)));
        handle.DrawString(WGContractTheme.Mono(11), at + new Vector2(0f, 24f * UIScale), sub, UIScale, CodaSub);
    }

    #endregion

    #region Contracts

    /// <summary>A run's route, dashed in its contractor's colour with a soft glow.</summary>
    private void DrawRoute(DrawingHandleScreen handle, WGContractView contract)
    {
        if (contract.Map is not { Route.Count: > 1 } map || Gathered(contract))
            return;

        var color = contract.ContractorColor;
        var alpha = Locked(contract) ? 0.35f : contract.Id == _selected ? 1f : 0.75f;
        for (var i = 0; i + 1 < map.Route.Count; i++)
        {
            var from = ToView(map.Route[i]);
            var to = ToView(map.Route[i + 1]);
            DashedLine(handle, from, to, color.WithAlpha(alpha * 0.25f), 6f * UIScale, 8f, 5f);
            DashedLine(handle, from, to, color.WithAlpha(alpha), 2f * UIScale, 8f, 5f);
        }
    }

    /// <summary>A site's circle, dashed in its contractor's colour over a soft fill, turning slowly while picked.</summary>
    private void DrawArea(DrawingHandleScreen handle, WGContractView contract, float time)
    {
        // Work set at a point, such as a sector goal, has no circle of its own.
        if (contract.Map is not { Centre: { } centre, World: null, Radius: > 0f } map || Gathered(contract))
            return;

        var radius = MathF.Max(10f * UIScale, map.Radius * Scale);
        var at = ToView(centre);
        // Close in, most circles lie wholly off the chart, and each costs a dozen strips.
        if (at.X + radius < 0f || at.Y + radius < 0f || at.X - radius > PixelSize.X || at.Y - radius > PixelSize.Y)
            return;

        var selected = contract.Id == _selected;
        var color = contract.ContractorColor;
        var alpha = Locked(contract) ? 0.45f : 1f;
        Fan(handle, at, radius * 0.7f, radius * 0.7f, color.WithAlpha((selected ? 0.33f : 0.16f) * alpha), color.WithAlpha(0.03f * alpha));
        Annulus(handle, at, radius * 0.7f, radius * 0.72f, color.WithAlpha(0.03f * alpha), color.WithAlpha(0f));
        var phase = selected ? time / SpinSeconds * MathF.Tau : 0f;
        DashedCircle(handle, at, radius, color.WithAlpha(alpha), 1.5f * UIScale, 6f, 4f, phase);
    }

    /// <summary>A ring round a world for the work on it: dashed, or dotted for its caverns.</summary>
    private void DrawWorldRing(DrawingHandleScreen handle, WGContractView contract)
    {
        if (contract.Map is not { Centre: { } centre, World: not null } || Gathered(contract))
            return;

        var radius = PlanetSize() / 2f + 7f * UIScale;
        var cave = contract.Map.Cavern;
        DashedCircle(handle, ToView(centre), radius, contract.ContractorColor.WithAlpha(Locked(contract) ? 0.45f : 0.9f), 1.5f * UIScale,
            cave ? 1.5f : 5f, cave ? 3f : 4f, 0f);
    }

    private void DrawWorlds(DrawingHandleScreen handle)
    {
        if (_context == null)
            return;

        foreach (var world in _context.Worlds)
        {
            var at = ToView(world.Position);
            var planet = PlanetSize();
            var side = planet * WorldFrames.GetValueOrDefault(world.Name, 1f);
            if (at.X < -side || at.Y < -side || at.X > PixelSize.X + side || at.Y > PixelSize.Y + side)
                continue;

            // A soft warm light round each world, as Kyphrus lights it.
            var light = Color.FromHex("#ffaa6e");
            Fan(handle, at, planet * 0.5f + 6f * UIScale, planet * 0.5f + 6f * UIScale, light.WithAlpha(0.3f), light.WithAlpha(0f));
            if (_worldArt.TryGetValue(world.Name, out var art))
                handle.DrawTextureRect(art, new UIBox2(at - new Vector2(side / 2f), at + new Vector2(side / 2f)));
            else
                handle.DrawCircle(at, planet / 2f, WGContractTheme.Shape(WGContractTheme.Muted));

            var hovered = _hover is { } hover && (hover - at).Length() <= planet / 2f + 4f * UIScale;
            if (Level <= 1 || hovered)
                DrawWorldName(handle, world, at, planet);
        }
    }

    /// <summary>A world's name in spaced capitals and its hazard pay, or QUARANTINED, on the side away from Kyphrus.</summary>
    private void DrawWorldName(DrawingHandleScreen handle, WGContractMapWorld world, Vector2 at, float planet)
    {
        var name = world.Name.ToUpperInvariant();
        var sub = world.Quarantined
            ? Loc.GetString("wg-contract-map-quarantined")
            : Loc.GetString("wg-contract-map-hazard", ("hazard", world.Hazard.ToString("0.##", CultureInfo.InvariantCulture)));
        var nameFont = WGContractTheme.Display(11);
        var subFont = WGContractTheme.Mono(10);
        var nameSize = WGContractTheme.MeasureSpaced(nameFont, name, UIScale, 0.18f);
        var subSize = handle.GetDimensions(subFont, sub, UIScale);
        var gap = planet / 2f + 8f * UIScale;
        var side = Side(world.Position);
        Vector2 nameAt;
        Vector2 subAt;
        if (side.X > 0f)
        {
            nameAt = at + new Vector2(gap, -15f * UIScale);
            subAt = nameAt + new Vector2(0f, nameSize.Y + 1f);
        }
        else if (side.X < 0f)
        {
            nameAt = at + new Vector2(-gap - nameSize.X, -15f * UIScale);
            subAt = new Vector2(at.X - gap - subSize.X, nameAt.Y + nameSize.Y + 1f);
        }
        else if (side.Y < 0f)
        {
            nameAt = at + new Vector2(-nameSize.X / 2f, -(planet / 2f + 32f * UIScale));
            subAt = new Vector2(at.X - subSize.X / 2f, nameAt.Y + nameSize.Y + 1f);
        }
        else
        {
            nameAt = at + new Vector2(-nameSize.X / 2f, planet / 2f + 5f * UIScale);
            subAt = new Vector2(at.X - subSize.X / 2f, nameAt.Y + nameSize.Y + 1f);
        }

        Shadowed(handle, nameFont, nameAt, name, PlanetName, 0.18f);
        handle.DrawString(subFont, subAt + new Vector2(0f, 1f), sub, UIScale, WGContractTheme.Lit(Color.Black.WithAlpha(0.8f)));
        handle.DrawString(subFont, subAt, sub, UIScale, world.Quarantined ? WGContractTheme.Coda : WGContractTheme.Amber);
    }

    /// <summary>The Lattice's primary anchors as glowing violet diamonds, close in; a fallen one dimmed.</summary>
    private void DrawAnchors(DrawingHandleScreen handle)
    {
        if (Level != 0 || _context == null)
            return;

        for (var i = 0; i < _context.AnchorPoints.Count; i++)
        {
            var at = ToView(_context.AnchorPoints[i]);
            var alive = i >= _context.AnchorAlive.Count || _context.AnchorAlive[i];
            var color = alive ? WGContractTheme.Lattice : WGContractTheme.Faint.WithAlpha(0.5f);
            if (alive)
                Fan(handle, at, 10f * UIScale, 10f * UIScale, color.WithAlpha(0.45f), color.WithAlpha(0f));

            var r = 5.6f * UIScale;
            color = WGContractTheme.Lit(color);
            var diamond = new[]
            {
                new DrawVertexUV2DColor(at + new Vector2(0, -r), Vector2.Zero, color), new DrawVertexUV2DColor(at + new Vector2(r, 0), Vector2.Zero, color),
                new DrawVertexUV2DColor(at + new Vector2(-r, 0), Vector2.Zero, color), new DrawVertexUV2DColor(at + new Vector2(0, r), Vector2.Zero, color),
            };
            handle.DrawPrimitives(DrawPrimitiveTopology.TriangleStrip, Texture.White, diamond);
        }
    }

    /// <summary>Pins for the contractors' stations: a white ring, the public board's larger in a violet halo, named in a tag.</summary>
    private void DrawStations(DrawingHandleScreen handle)
    {
        if (_context == null)
            return;

        var selectedStops = (_selected is { } picked ? Find(picked)?.Map?.Route : null) ?? NoStops;
        foreach (var station in _context.Stations.OrderBy(s => s.Board))
        {
            var at = ToView(station.Position);
            if (at.X < -10f || at.Y < -10f || at.X > PixelSize.X + 10f || at.Y > PixelSize.Y + 10f)
                continue;

            var size = (station.Board ? 14f : 9f) * UIScale;
            if (station.Board)
            {
                Fan(handle, at, size / 2f + 14f * UIScale, size / 2f + 14f * UIScale, WGContractTheme.Lattice.WithAlpha(0.6f), WGContractTheme.Lattice.WithAlpha(0f));
                handle.DrawCircle(at, size / 2f + 4f * UIScale, WGContractTheme.Shape(WGContractTheme.Lattice.WithAlpha(0.35f)));
            }
            else
            {
                Fan(handle, at, size / 2f + 8f * UIScale, size / 2f + 8f * UIScale, StationRing.WithAlpha(0.35f), StationRing.WithAlpha(0f));
            }

            handle.DrawCircle(at, size / 2f, WGContractTheme.Shape(WGContractTheme.Sky));
            Circle(handle, at, size / 2f - 1f * UIScale, StationRing, 2f * UIScale);

            var hovered = _hover is { } hover && (hover - at).Length() <= size / 2f + 3f * UIScale;
            var named = Level == 0 || station.Board && Level <= 1 || hovered || selectedStops.Any(s => (s - station.Position).Length() < 50f);
            if (named)
                StationTag(handle, station, at, size);
        }
    }

    private void StationTag(DrawingHandleScreen handle, WGContractMapStation station, Vector2 at, float size)
    {
        var font = WGContractTheme.Sans(10, true);
        var dims = handle.GetDimensions(font, station.Name, UIScale);
        var padding = new Vector2(6f, 1f) * UIScale;
        var corner = station.Board
            ? at + new Vector2(-dims.X / 2f - padding.X, size / 2f + 4f * UIScale)
            : at + new Vector2(size / 2f + 6f * UIScale, -dims.Y / 2f - padding.Y);
        var box = new UIBox2(corner, corner + dims + padding * 2f);
        handle.DrawRect(box, WGContractTheme.Lit(WGContractTheme.Sky.WithAlpha(0.82f)));
        Box(handle, box, WGContractTheme.Line);
        handle.DrawString(font, corner + padding, station.Name, UIScale, Color.FromHex("#eef1f5"));
    }

    /// <summary>A pulsing amber ring and dot where each of the viewer's own contracts leads.</summary>
    private void DrawWaypoints(DrawingHandleScreen handle, float time)
    {
        // The viewer's own come as taken on the Offers chart and as the list itself on the Accepted one.
        foreach (var contract in _all)
        {
            if (!contract.Mine || contract.Status != WGContractStatus.Active || contract.Coordinates is not { } exact)
                continue;

            // Beside the contract's own marker, as the waypoint set at the exact spot.
            var at = ToView(exact) + new Vector2(20f, -14f) * UIScale;
            var pulse = time % PulseSeconds / PulseSeconds;
            Circle(handle, at, 10f * UIScale * (0.85f + 1.15f * pulse), WGContractTheme.Amber.WithAlpha(0.95f * (1f - pulse)), 2f * UIScale);
            Fan(handle, at, 10f * UIScale, 10f * UIScale, WGContractTheme.Amber.WithAlpha(0.5f), WGContractTheme.Amber.WithAlpha(0f));
            handle.DrawCircle(at, 5f * UIScale, WGContractTheme.Shape(WGContractTheme.Amber));
        }
    }

    /// <summary>Where the viewer is, while out in the sector and zoomed in: an amber arrow tagged YOU.</summary>
    private void DrawShip(DrawingHandleScreen handle)
    {
        if (Level >= 2 || _player.LocalEntity is not { } player || !_entManager.TryGetComponent(player, out TransformComponent? xform)
            || _context == null || _context.Stations.Count == 0)
            return;

        // Off the sector's map (on a world, in a pocket, in FTL) a position means nothing on this chart.
        if (_context.Sector is { } sector && _entManager.GetEntity(sector) != xform.MapUid)
            return;

        var world = _entManager.System<SharedTransformSystem>().GetWorldPosition(xform);
        if (world.Length() > MaxReach)
            return;

        DrawYou(handle, ToView(world));
    }

    private void DrawYou(DrawingHandleScreen handle, Vector2 at)
    {
        var tip = at + new Vector2(0f, -9f) * UIScale;
        Fan(handle, at, 10f * UIScale, 10f * UIScale, WGContractTheme.Amber.WithAlpha(0.4f), WGContractTheme.Amber.WithAlpha(0f));
        var arrow = new[]
        {
            new DrawVertexUV2DColor(tip, Vector2.Zero, WGContractTheme.Amber),
            new DrawVertexUV2DColor(at + new Vector2(-7f, 5f) * UIScale, Vector2.Zero, WGContractTheme.Amber),
            new DrawVertexUV2DColor(at + new Vector2(7f, 5f) * UIScale, Vector2.Zero, WGContractTheme.Amber),
        };
        handle.DrawPrimitives(DrawPrimitiveTopology.TriangleList, Texture.White, arrow);

        var text = Loc.GetString("wg-contract-map-you");
        var font = WGContractTheme.Display(10);
        var dims = WGContractTheme.MeasureSpaced(font, text, UIScale, 0.14f);
        var corner = at + new Vector2(-17f, -29f) * UIScale;
        var box = new UIBox2(corner, corner + dims + new Vector2(8f, 2f) * UIScale);
        handle.DrawRect(box, WGContractTheme.Lit(WGContractTheme.Sky.WithAlpha(0.85f)));
        Box(handle, box, WGContractTheme.Amber.WithAlpha(0.5f));
        WGContractTheme.DrawSpaced(handle, font, corner + new Vector2(4f, 1f) * UIScale, text, WGContractTheme.Amber, UIScale, 0.14f);
    }

    private static readonly Vector2[] Cardinals = { new(0f, -1f), new(1f, 0f), new(0f, 1f), new(-1f, 0f) };

    /// <summary>A marker: ticked tier ring, story diamond, goal hexagon or the central gathering; dashed when locked, bracketed when picked.</summary>
    private void DrawMarker(DrawingHandleScreen handle, Marker marker, float time)
    {
        var at = marker.At;
        // Past the chart's edge by more than its ring, glow and brackets, nothing of it would show.
        var reach = marker.Radius + 40f * UIScale;
        if (at.X < -reach || at.Y < -reach || at.X > PixelSize.X + reach || at.Y > PixelSize.Y + reach)
            return;

        if (marker.Contract is not { } contract)
        {
            var r = 20f * UIScale;
            Fan(handle, at, r + 16f * UIScale, r + 16f * UIScale, WGContractTheme.Amber.WithAlpha(0.45f), WGContractTheme.Amber.WithAlpha(0f));
            handle.DrawCircle(at, r, WGContractTheme.Shape(WGContractTheme.Sky.WithAlpha(0.9f)));
            Circle(handle, at, r - 1f * UIScale, WGContractTheme.Amber, 2f * UIScale);
            // A dial's ticks all round, every third one longer.
            for (var i = 0; i < 12; i++)
            {
                var angle = MathF.Tau * i / 12f;
                var spoke = new Vector2(MathF.Cos(angle), MathF.Sin(angle));
                WGContractKeyIcon.Thick(handle, at + spoke * (r + 3f * UIScale), at + spoke * (r + (i % 3 == 0 ? 8f : 5.5f) * UIScale),
                    WGContractTheme.Amber, 1.5f * UIScale);
            }

            Centred(handle, WGContractTheme.Display(14), at, _central.ToString(CultureInfo.InvariantCulture), WGContractTheme.White);
            return;
        }

        var locked = Locked(contract);
        var taken = Taken(contract);
        var selected = contract.Id == _selected;
        var color = taken ? WGContractTheme.Amber : contract.ContractorColor;
        var fade = locked ? 0.5f : 1f;
        if (selected)
        {
            var pulse = time % PulseSeconds / PulseSeconds;
            Circle(handle, at, (marker.Radius + 5f * UIScale) * (0.85f + 1.15f * pulse), WGContractTheme.Amber.WithAlpha(0.95f * (1f - pulse)), 2f * UIScale);
            // Brackets round the picked marker, breathing with the pulse unless motion is reduced.
            var breath = _cfg.GetCVar(CCVars.ReducedMotion) ? 0f : 2f * MathF.Sin(pulse * MathF.Tau);
            var hold = marker.Radius + (9f + breath) * UIScale;
            WGContractOrnament.Brackets(handle, new UIBox2(at - new Vector2(hold), at + new Vector2(hold)), WGContractTheme.Amber, 6f * UIScale,
                MathF.Max(1f, MathF.Round(2f * UIScale)));
        }

        if (contract.Goal is { } goal)
        {
            Hexagon(handle, at, marker.Radius, WGContractTheme.Goal);
            Centred(handle, WGContractTheme.Display(9), at, Loc.GetString("wg-contract-map-goal-percent", ("goal", goal)), Color.FromHex("#160c05"));
            return;
        }

        if (!locked)
            Fan(handle, at, marker.Radius + 10f * UIScale, marker.Radius + 10f * UIScale, color.WithAlpha(0.6f), color.WithAlpha(0f));

        if (contract.Story != null)
        {
            var r = marker.Radius;
            var points = new[] { at + new Vector2(0, -r), at + new Vector2(r, 0), at + new Vector2(0, r), at + new Vector2(-r, 0) };
            var fill = taken ? WGContractTheme.Amber : Color.FromHex("#12151b");
            var diamond = new[]
            {
                new DrawVertexUV2DColor(points[0], Vector2.Zero, WGContractTheme.Lit((taken ? fill : Color.FromHex("#1d2129")).WithAlpha(fade))),
                new DrawVertexUV2DColor(points[1], Vector2.Zero, WGContractTheme.Lit(fill.WithAlpha(fade))),
                new DrawVertexUV2DColor(points[3], Vector2.Zero, WGContractTheme.Lit(fill.WithAlpha(fade))),
                new DrawVertexUV2DColor(points[2], Vector2.Zero, WGContractTheme.Lit((taken ? fill : WGContractTheme.Sky).WithAlpha(fade))),
            };
            handle.DrawPrimitives(DrawPrimitiveTopology.TriangleStrip, Texture.White, diamond);
            var outer = r + 4f * UIScale;
            var outline = new[] { at + new Vector2(0, -outer), at + new Vector2(outer, 0), at + new Vector2(0, outer), at + new Vector2(-outer, 0) };
            for (var i = 0; i < 4; i++)
            {
                if (locked)
                    DashedLine(handle, points[i], points[(i + 1) % 4], color.WithAlpha(fade), 2f * UIScale, 3f, 3f);
                else
                    Thick(handle, points[i], points[(i + 1) % 4], color, 2f * UIScale);

                handle.DrawLine(outline[i], outline[(i + 1) % 4], WGContractTheme.Lit(color.WithAlpha(0.4f * fade)));
            }
        }
        else
        {
            // A dark sphere, lit from its upper left, in its ring.
            if (taken)
                handle.DrawCircle(at, marker.Radius, WGContractTheme.Shape(WGContractTheme.Amber));
            else
                Sphere(handle, at, marker.Radius, Color.FromHex("#1d2129").WithAlpha(fade), WGContractTheme.Sky.WithAlpha(fade));

            if (locked)
                DashedCircle(handle, at, marker.Radius - 1f * UIScale, color.WithAlpha(fade), 2f * UIScale, 3f, 3f, 0f);
            else
                Circle(handle, at, marker.Radius - 1f * UIScale, color, 2f * UIScale);

            // Drawn as rectangles, which the engine batches, since each tick lies along an axis.
            var tick = WGContractTheme.Lit(color.WithAlpha(fade));
            foreach (var spoke in Cardinals)
            {
                var inner = at + spoke * (marker.Radius + 2f * UIScale);
                var outer = at + spoke * (marker.Radius + 5.5f * UIScale);
                var side = new Vector2(MathF.Abs(spoke.Y), MathF.Abs(spoke.X)) * UIScale;
                handle.DrawRect(new UIBox2(Vector2.Min(inner, outer) - side, Vector2.Max(inner, outer) + side), tick);
            }
        }

        var number = contract.Category == WGContractCategory.Errand ? "0" : contract.Tier.ToString(CultureInfo.InvariantCulture);
        Centred(handle, WGContractTheme.Display(11), at, number, WGContractTheme.Lit((taken ? Color.FromHex("#160c05") : WGContractTheme.White).WithAlpha(fade)));
    }

    /// <summary>The picked marker's pill and the hovered one's: its title and pay, or how many are gathered there.</summary>
    private void DrawPills(DrawingHandleScreen handle)
    {
        var hovered = _hover is { } hover && !_panning ? MarkerAt(hover) : null;
        foreach (var marker in _markers)
        {
            if (marker.Contract == null)
            {
                Pill(handle, marker, Loc.GetString("wg-contract-map-cluster", ("count", _central)), null);
                continue;
            }

            if (marker != hovered && marker.Contract.Id != _selected)
                continue;

            var contract = marker.Contract;
            var pay = contract.Goal != null
                ? Loc.GetString("wg-contract-map-per-crate", ("pay", WGContractTheme.Number(contract.Reward)))
                : WGContractTheme.Short(contract.PayEach > 0 ? contract.PayEach : contract.Reward);
            // Out where names garble, the title flickers between garblings, as the Coda's own name does.
            var flicker = _cfg.GetCVar(CCVars.ReducedMotion) ? 0 : (int) (_timing.RealTime.TotalSeconds / GarbleSeconds);
            var title = WGContractTheme.Title(contract, _context, flicker);
            Pill(handle, marker, title, pay, title != contract.Title);
        }
    }

    private void Pill(DrawingHandleScreen handle, Marker marker, string text, string? pay, bool garbled = false)
    {
        var font = WGContractTheme.Sans(11, true);
        var payFont = WGContractTheme.Display(12);
        var padding = new Vector2(9f, 5f) * UIScale;
        var textSize = handle.GetDimensions(font, text, UIScale);
        var paySize = pay != null ? handle.GetDimensions(payFont, pay, UIScale) : Vector2.Zero;
        var size = new Vector2(textSize.X + (pay != null ? paySize.X + 6f * UIScale : 0f), MathF.Max(textSize.Y, paySize.Y)) + padding * 2f;
        var gap = marker.Radius + 9f * UIScale;
        var left = marker.At.X + gap + size.X > PixelSize.X - 10f * UIScale ? marker.At.X - gap - size.X : marker.At.X + gap;
        var corner = new Vector2(left, marker.At.Y - 14f * UIScale);
        var box = new UIBox2(corner, corner + size);
        WGContractTheme.Glow(handle, new UIBox2(box.Left, box.Top + 4f * UIScale, box.Right, box.Bottom + 4f * UIScale), Color.Black.WithAlpha(0.45f), 10f * UIScale);
        // A tag as the board's chips are, its top right corner cut, with its contractor's colour down its left.
        var cut = 6f * UIScale;
        WGContractOrnament.CutFill(handle, box, cut, WGContractCorner.TopRight, WGContractTheme.Lit(PillBack));
        WGContractOrnament.CutLine(handle, box, cut, WGContractCorner.TopRight, WGContractTheme.LineStrong, MathF.Max(1f, MathF.Round(UIScale)));
        handle.DrawRect(new UIBox2(box.Left, box.Top, box.Left + 3f * UIScale, box.Bottom), marker.Contract?.ContractorColor ?? WGContractTheme.Amber);
        if (garbled)
        {
            // Split in red and cyan, as the Coda's name is.
            handle.DrawString(font, corner + padding + new Vector2(1.5f * UIScale, 0f), text, UIScale,
                WGContractTheme.Lit(Color.FromHex("#ff3c5a").WithAlpha(0.6f)));
            handle.DrawString(font, corner + padding - new Vector2(1.5f * UIScale, 0f), text, UIScale,
                WGContractTheme.Lit(Color.FromHex("#5ac8ff").WithAlpha(0.45f)));
        }

        handle.DrawString(font, corner + padding, text, UIScale, WGContractTheme.White);
        if (pay != null)
            handle.DrawString(payFont, corner + padding + new Vector2(textSize.X + 6f * UIScale, 0f), pay, UIScale, WGContractTheme.Amber);
    }

    #endregion

    #region Frame

    /// <summary>Faint scanlines across the chart, every third pixel.</summary>
    private static void DrawScanlines(DrawingHandleScreen handle, Vector2 size)
    {
        var line = Color.White.WithAlpha(0.03f);
        for (var y = 0f; y < size.Y; y += 3f)
        {
            handle.DrawLine(new Vector2(0f, y), new Vector2(size.X, y), WGContractTheme.Lit(line));
        }
    }

    /// <summary>The chart darkening towards its corners, clear for the middle half.</summary>
    private static void DrawVignette(DrawingHandleScreen handle, Vector2 size)
    {
        var middle = size / 2f;
        // The ellipse through the corners, reaching the farthest corner.
        var rx = size.X / 2f * 1.4143f;
        var ry = size.Y / 2f * 1.4143f;
        EllipseAnnulus(handle, middle, rx * 0.55f, ry * 0.55f, rx, ry, Color.Black.WithAlpha(0f), Color.Black.WithAlpha(0.6f));
    }

    /// <summary>Corner brackets, the chart's title and reach, the zoom buttons, the scale bar and the footnote.</summary>
    private void DrawFrame(DrawingHandleScreen handle, Vector2 size)
    {
        var inset = 12f * UIScale;
        var arm = 22f * UIScale;
        var width = 2f * UIScale;
        foreach (var (corner, dx, dy) in new[]
                 {
                     (new Vector2(inset, inset), 1f, 1f), (new Vector2(size.X - inset, inset), -1f, 1f),
                     (new Vector2(inset, size.Y - inset), 1f, -1f), (new Vector2(size.X - inset, size.Y - inset), -1f, -1f),
                 })
        {
            Thick(handle, corner + new Vector2(0f, dy * width / 2f), corner + new Vector2(arm * dx, dy * width / 2f), WGContractTheme.Amber, width);
            Thick(handle, corner + new Vector2(dx * width / 2f, 0f), corner + new Vector2(dx * width / 2f, arm * dy), WGContractTheme.Amber, width);
        }

        Shadowed(handle, WGContractTheme.Display(13), new Vector2(26f, 24f) * UIScale, Loc.GetString("wg-contract-map-title"), WGContractTheme.White, 0.3f);
        Shadowed(handle, WGContractTheme.Mono(10), new Vector2(26f, 44f) * UIScale,
            Loc.GetString("wg-contract-map-reach", ("km", Math.Round(_reach / 1000.0, _reach < 10000f ? 1 : 0))), WGContractTheme.Soft, 0.08f);

        var (zoomIn, zoomOut) = ZoomButtons();
        ZoomButton(handle, zoomIn, true, _reach > Stops[0] * 1.01f);
        ZoomButton(handle, zoomOut, false, _reach < Stops[^1] * 0.99f);
        DrawZoomDial(handle, new UIBox2(zoomIn.Left, zoomOut.Bottom + 7f * UIScale, zoomOut.Right, zoomOut.Bottom + 14f * UIScale));

        DrawScaleBar(handle, size);

        // A chart as small as the PDA's has no room for the footnote.
        if (size.X < 640f * UIScale)
            return;

        var noteFont = WGContractTheme.Sans(10);
        var lines = _footnote ??= Loc.GetString("wg-contract-map-footnote").Split('\n');
        var y = size.Y - 24f * UIScale - lines.Length * noteFont.GetLineHeight(UIScale);
        foreach (var line in lines)
        {
            var dims = handle.GetDimensions(noteFont, line, UIScale);
            var at = new Vector2(size.X - 28f * UIScale - dims.X, y);
            handle.DrawString(noteFont, at + new Vector2(0f, 1f), line, UIScale, WGContractTheme.Lit(Color.Black.WithAlpha(0.8f)));
            handle.DrawString(noteFont, at, line, UIScale, Footnote);
            y += noteFont.GetLineHeight(UIScale);
        }
    }

    /// <summary>A zoom button, cut as the chart and list switch is: the first at its top left, the second at its bottom right.</summary>
    private void ZoomButton(DrawingHandleScreen handle, UIBox2 box, bool zoomIn, bool enabled)
    {
        var hovered = enabled && _hover is { } hover && box.Contains(hover);
        var fade = enabled ? 1f : 0.4f;
        var corner = zoomIn ? WGContractCorner.TopLeft : WGContractCorner.BottomRight;
        var cut = 8f * UIScale;
        var pixel = MathF.Max(1f, MathF.Round(UIScale));
        WGContractOrnament.CutFill(handle, box, cut, corner, WGContractTheme.Lit((hovered ? Color.FromHex("#1c212a") : Color.FromHex("#0c0e12")).WithAlpha(0.9f)));
        WGContractOrnament.CutLine(handle, box, cut, corner, (hovered ? WGContractTheme.Amber : WGContractTheme.LineStrong).WithAlpha(fade), pixel);
        var ink = WGContractTheme.Lit((hovered ? WGContractTheme.Amber : WGContractTheme.White).WithAlpha(fade));
        var arm = MathF.Round(6f * UIScale);
        var middle = new Vector2(MathF.Round(box.Center.X), MathF.Round(box.Center.Y));
        handle.DrawRect(new UIBox2(middle.X - arm, middle.Y - pixel, middle.X + arm, middle.Y + pixel), ink);
        if (zoomIn)
            handle.DrawRect(new UIBox2(middle.X - pixel, middle.Y - arm, middle.X + pixel, middle.Y + arm), ink);
    }

    /// <summary>A dial under the zoom buttons: ticks from close in at its left to far out at its right, with a pointer at the reach shown.</summary>
    private void DrawZoomDial(DrawingHandleScreen handle, UIBox2 box)
    {
        WGContractOrnament.Dial(handle, box, WGContractTheme.Lit(WGContractTheme.Soft.WithAlpha(0.55f)), UIScale);
        var share = Math.Clamp(MathF.Log(_reach / MinReach) / MathF.Log(MaxReach / MinReach), 0f, 1f);
        var x = MathF.Round(box.Left + (box.Width - UIScale) * share);
        WGContractOrnament.Pointer(handle, new Vector2(x, box.Top + 2f * UIScale), 4f * UIScale, WGContractTheme.Amber);
    }

    /// <summary>A bar a round number of kilometres long, about a seventh of the chart's width, open at the top.</summary>
    private void DrawScaleBar(DrawingHandleScreen handle, Vector2 size)
    {
        var scale = Scale;
        if (scale <= 0f)
            return;

        var target = size.X / 7f / scale / 1000f;
        var km = new[] { 1f, 2f, 5f, 10f, 20f, 50f }.LastOrDefault(k => k <= target, 1f);
        var length = km * 1000f * scale;
        var left = new Vector2(28f * UIScale, size.Y - 48f * UIScale);
        handle.DrawLine(left + new Vector2(0f, 6f * UIScale), left + new Vector2(length, 6f * UIScale), WGContractTheme.Amber);
        handle.DrawLine(left, left + new Vector2(0f, 6f * UIScale), WGContractTheme.Amber);
        handle.DrawLine(left + new Vector2(length, 0f), left + new Vector2(length, 6f * UIScale), WGContractTheme.Amber);
        handle.DrawString(WGContractTheme.Mono(11), left + new Vector2(0f, 10f * UIScale),
            Loc.GetString("wg-contract-map-scale", ("km", (int) km)), UIScale, WGContractTheme.Amber);
    }

    #endregion

    #region Drawing

    private void Centred(DrawingHandleScreen handle, Font font, Vector2 at, string text, Color color)
    {
        var dims = handle.GetDimensions(font, text, UIScale);
        handle.DrawString(font, at - dims / 2f, text, UIScale, color);
    }

    private void Shadowed(DrawingHandleScreen handle, Font font, Vector2 at, string text, Color color, float spacing)
    {
        WGContractTheme.DrawSpaced(handle, font, at + new Vector2(0f, 1f) * UIScale, text, Color.Black.WithAlpha(0.85f), UIScale, spacing, split: false);
        WGContractTheme.DrawSpaced(handle, font, at, text, color, UIScale, spacing);
    }

    /// <summary>Spaced text over a soft glow of its own colour, as the band names and Kyphrus's are set.</summary>
    private void GlowText(DrawingHandleScreen handle, Font font, Vector2 at, string text, Color color, float spacing, Color? glow = null)
    {
        var haze = glow ?? color.WithAlpha(0.53f);
        foreach (var offset in new[] { new Vector2(-1.5f, 0f), new Vector2(1.5f, 0f), new Vector2(0f, -1.5f), new Vector2(0f, 1.5f) })
        {
            WGContractTheme.DrawSpaced(handle, font, at + offset * UIScale, text, haze.WithAlpha(haze.A * 0.4f), UIScale, spacing, split: false);
        }

        WGContractTheme.DrawSpaced(handle, font, at + new Vector2(0f, 1f) * UIScale, text, Color.Black.WithAlpha(0.8f), UIScale, spacing, split: false);
        WGContractTheme.DrawSpaced(handle, font, at, text, color, UIScale, spacing);
    }

    private static void Box(DrawingHandleScreen handle, UIBox2 box, Color color)
    {
        color = WGContractTheme.Lit(color);
        handle.DrawLine(box.TopLeft, box.TopRight, color);
        handle.DrawLine(box.TopRight, box.BottomRight, color);
        handle.DrawLine(box.BottomRight, box.BottomLeft, color);
        handle.DrawLine(box.BottomLeft, box.TopLeft, color);
    }

    private static int Segments(float radius) => Math.Clamp((int) (radius / 3f), 32, 720);

    /// <summary>A ring of a width, round enough for its size.</summary>
    private static void Circle(DrawingHandleScreen handle, Vector2 centre, float radius, Color color, float width)
    {
        if (radius <= 0.5f)
            return;

        var segments = Segments(radius);
        color = WGContractTheme.Lit(color);
        var count = (segments + 1) * 2;
        var strip = Scratch(count);
        for (var i = 0; i <= segments; i++)
        {
            var direction = new Vector2(MathF.Cos(MathF.Tau * i / segments), MathF.Sin(MathF.Tau * i / segments));
            strip[i * 2] = new DrawVertexUV2DColor(centre + direction * (radius - width / 2f), Vector2.Zero, color);
            strip[i * 2 + 1] = new DrawVertexUV2DColor(centre + direction * (radius + width / 2f), Vector2.Zero, color);
        }

        handle.DrawPrimitives(DrawPrimitiveTopology.TriangleStrip, Texture.White, strip.AsSpan(0, count));
    }

    /// <summary>A dashed ring, its dashes and gaps a set length in UI pixels, turned by <paramref name="phase"/> radians.</summary>
    private void DashedCircle(DrawingHandleScreen handle, Vector2 centre, float radius, Color color, float width, float dash, float gap, float phase)
    {
        if (radius <= 1f)
            return;

        var count = Math.Clamp((int) (MathF.Tau * radius / ((dash + gap) * UIScale)), 6, 3000);
        var share = dash / (dash + gap);
        for (var i = 0; i < count; i++)
        {
            var start = phase + MathF.Tau * i / count;
            var end = start + MathF.Tau * share / count;
            var a = centre + new Vector2(MathF.Cos(start), MathF.Sin(start)) * radius;
            var b = centre + new Vector2(MathF.Cos(end), MathF.Sin(end)) * radius;
            // Dashes wholly off the chart are skipped, so the huge outer rings cost little.
            if (MathF.Max(a.X, b.X) < 0f || MathF.Min(a.X, b.X) > PixelSize.X || MathF.Max(a.Y, b.Y) < 0f || MathF.Min(a.Y, b.Y) > PixelSize.Y)
                continue;

            Thick(handle, a, b, color, width);
        }
    }

    private void DashedLine(DrawingHandleScreen handle, Vector2 from, Vector2 to, Color color, float width, float dash, float gap)
    {
        var line = to - from;
        var length = line.Length();
        if (length < 1f)
            return;

        // Only the stretch over the chart is dashed, starting on a whole step so the dashes keep their places as it pans.
        if (!OnChart(from, line, width, out var enter, out var leave))
            return;

        var step = (dash + gap) * UIScale;
        var direction = line / length;
        for (var at = MathF.Floor(enter * length / step) * step; at < leave * length; at += step)
        {
            Thick(handle, from + direction * at, from + direction * Math.Min(at + dash * UIScale, length), color, width);
        }
    }

    /// <summary>The shares of a line, from its start, where it enters and leaves the chart widened by a margin; false if it misses.</summary>
    private bool OnChart(Vector2 from, Vector2 line, float margin, out float enter, out float leave)
    {
        enter = 0f;
        leave = 1f;
        for (var axis = 0; axis < 2; axis++)
        {
            var start = axis == 0 ? from.X : from.Y;
            var delta = axis == 0 ? line.X : line.Y;
            var high = (axis == 0 ? PixelSize.X : PixelSize.Y) + margin;
            if (MathF.Abs(delta) < 0.0001f)
            {
                if (start < -margin || start > high)
                    return false;

                continue;
            }

            var a = (-margin - start) / delta;
            var b = (high - start) / delta;
            enter = MathF.Max(enter, MathF.Min(a, b));
            leave = MathF.Min(leave, MathF.Max(a, b));
        }

        return enter < leave;
    }

    /// <summary>An ellipse shading from one colour at its middle to another at its rim.</summary>
    private static void Fan(DrawingHandleScreen handle, Vector2 centre, float rx, float ry, Color inner, Color outer)
    {
        if (MathF.Max(rx, ry) <= 0.5f)
            return;

        EllipseAnnulus(handle, centre, 0f, 0f, rx, ry, inner, outer);
    }

    /// <summary>A disc lit from its upper left: a gradient from <paramref name="light"/> there to <paramref name="dark"/> at its rim.</summary>
    private static void Sphere(DrawingHandleScreen handle, Vector2 centre, float radius, Color light, Color dark)
    {
        var segments = Segments(radius);
        var focus = centre + new Vector2(-0.3f, -0.4f) * radius;
        light = WGContractTheme.Lit(light);
        dark = WGContractTheme.Lit(dark);
        var count = segments + 2;
        var fan = Scratch(count);
        fan[0] = new DrawVertexUV2DColor(focus, Vector2.Zero, light);
        for (var i = 0; i <= segments; i++)
        {
            var angle = MathF.Tau * i / segments;
            fan[i + 1] = new DrawVertexUV2DColor(centre + new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * radius, Vector2.Zero, dark);
        }

        handle.DrawPrimitives(DrawPrimitiveTopology.TriangleFan, Texture.White, fan.AsSpan(0, count));
    }

    /// <summary>A band between two radii shading from one colour at the inner edge to another at the outer, textured if given one that repeats every <paramref name="tile"/> pixels.</summary>
    private static void Annulus(DrawingHandleScreen handle, Vector2 centre, float inner, float outer, Color innerColor, Color outerColor,
        Texture? texture = null, float tile = 1f)
    {
        EllipseAnnulus(handle, centre, inner, inner, outer, outer, innerColor, outerColor, texture, tile);
    }

    /// <summary>A band between two ellipses, stepped so each step's alpha can be remapped for linear blending.</summary>
    private static void EllipseAnnulus(DrawingHandleScreen handle, Vector2 centre, float innerX, float innerY, float outerX, float outerY,
        Color innerColor, Color outerColor, Texture? texture = null, float tile = 1f)
    {
        if (outerX <= innerX && outerY <= innerY)
            return;

        var segments = Segments(MathF.Min(MathF.Max(outerX, outerY), 2400f));
        var steps = innerColor == outerColor ? 1 : WGContractTheme.GradientSteps;
        var count = (segments + 1) * 2;
        var strip = Scratch(count);
        for (var step = 0; step < steps; step++)
        {
            var near = (float) step / steps;
            var far = (float) (step + 1) / steps;
            var nearColor = WGContractTheme.Lit(Color.InterpolateBetween(innerColor, outerColor, near));
            var farColor = WGContractTheme.Lit(Color.InterpolateBetween(innerColor, outerColor, far));
            var nearX = innerX + (outerX - innerX) * near;
            var nearY = innerY + (outerY - innerY) * near;
            var farX = innerX + (outerX - innerX) * far;
            var farY = innerY + (outerY - innerY) * far;
            for (var i = 0; i <= segments; i++)
            {
                var direction = new Vector2(MathF.Cos(MathF.Tau * i / segments), MathF.Sin(MathF.Tau * i / segments));
                var a = centre + new Vector2(direction.X * nearX, direction.Y * nearY);
                var b = centre + new Vector2(direction.X * farX, direction.Y * farY);
                strip[i * 2] = new DrawVertexUV2DColor(a, a / tile, nearColor);
                strip[i * 2 + 1] = new DrawVertexUV2DColor(b, b / tile, farColor);
            }

            handle.DrawPrimitives(DrawPrimitiveTopology.TriangleStrip, texture ?? Texture.White, strip.AsSpan(0, count));
        }
    }

    #endregion
}
