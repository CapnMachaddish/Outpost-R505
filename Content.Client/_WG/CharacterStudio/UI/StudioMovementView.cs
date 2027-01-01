using System.Numerics;
using Content.Client._WG.BodyRig;
using Content.Shared._WG.BodyRig;
using Content.Shared.Maps;
using Content.Shared.Movement.Components;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Shared.Graphics.RSI;
using Robust.Shared.Map;
using Robust.Shared.Timing;

namespace Content.Client._WG.CharacterStudio.UI;

/// <summary>Where the body goes in the studio's view of it moving.</summary>
public enum StudioPath : byte
{
    North,
    South,
    East,
    West,
    Circle,
}

/// <summary>What is chosen for that view. The studio's controller keeps it for as long as the game runs.</summary>
public sealed class StudioMovement
{
    public const float SlowestSpeed = 0.5f;
    public const float FastestSpeed = 8;
    public const float WalkSpeed = MovementSpeedModifierComponent.DefaultBaseWalkSpeed;
    public const float RunSpeed = MovementSpeedModifierComponent.DefaultBaseSprintSpeed;

    /// <summary>The floors there are to choose from, with the names of their strings.</summary>
    public static readonly (string Tile, string Name)[] Floors =
    {
        ("FloorSteel", "steel"), ("FloorDark", "dark"), ("FloorWhite", "white"), ("FloorWood", "wood"), ("Plating", "plating"),
        ("FloorGrass", "grass"), ("FloorConcrete", "concrete"), ("FloorAsteroidSand", "sand"),
    };

    public StudioPath Path = StudioPath.East;

    /// <summary>Tiles a second.</summary>
    public float Speed = RunSpeed;

    /// <summary>The pose it moves in, or -1 for none.</summary>
    public int Pose = -1;

    public string Floor = Floors[0].Tile;

    /// <summary>How fast time goes.</summary>
    public float Rate = 1;

    public bool Plays = true;
    public bool Marks = true;
}

/// <summary>
/// A doll that walks or runs over three by three tiles, as its wearer would: straight on, with the floor going by under it, or
/// round in a circle. It only says how far the doll goes. Which frame shows is up to <see cref="BodyRigSystem.WalkDoll"/>.
/// </summary>
public sealed class StudioMovementView : Control
{
    /// <summary>Tiles from side to side.</summary>
    private const int Tiles = 3;

    private const int TileSize = EyeManager.PixelsPerMeter;

    /// <summary>The largest circle, and the smallest one a body with feet far apart goes in, in tiles.</summary>
    private const float WidestCircle = 1;

    private const float TightestCircle = 0.35f;

    /// <summary>How much farther a foot reaches out in a step than it stands, in tiles.</summary>
    private const float Reach = 0.2f;

    /// <summary>The rounds of a walk after which a mark is gone.</summary>
    private const float MarkRounds = 2;

    /// <summary>The most marks there are, for a walk whose frames are as short as they can be.</summary>
    private const int MaxMarks = 256;

    /// <summary>The most the time since the screen was last drawn counts for, in seconds.</summary>
    private const float LongestStep = 0.1f;

    private static readonly Color MarkColour = Color.FromHex("#FFC53D");
    private static readonly Color MarkEdge = Color.Black.WithAlpha(0.6f);

    private readonly StudioMovement _choices;
    private readonly IEntityManager _entMan;
    private readonly IResourceCache _cache;
    private readonly ITileDefinitionManager _tiles;
    private readonly BodyRigSystem _bodies;
    private readonly SpriteSystem _sprites;
    private readonly TileSystem _tileSystem;

    private readonly List<StudioFootMark> _marks = new();

    private EntityUid? _doll;
    private BodyRigData? _body;

    /// <summary>The feet in each walk of the body, as they are asked for.</summary>
    private readonly Dictionary<int, StudioSteps> _steps = new();

    /// <summary>The middle of where the feet stand from the doll's own place, in tiles, and how far they are apart from there.</summary>
    private Vector2 _middle;

    private Vector2 _apart;

    /// <summary>How far the dolls before this one went.</summary>
    private double _before;

    private double _last;

    /// <summary>What the doll was in when it was last looked at, and how often each foot was put down.</summary>
    private (int Walk, int Frame)? _shown;

    private int[] _stands = Array.Empty<int>();
    private bool[] _stood = Array.Empty<bool>();
    private double _rounds;
    private double _round;

    /// <summary>The scale of the doll's sprite, across and up.</summary>
    private Vector2 _scale = Vector2.One;

    /// <summary>The marks its feet have left, the newest last.</summary>
    public IReadOnlyList<StudioFootMark> Marks => _marks;

    /// <summary>The side the doll shows.</summary>
    public Direction Facing { get; private set; } = Direction.South;

    /// <summary>How far the doll has gone, in tiles.</summary>
    public double Gone => _before + _last;

    /// <summary>Where the doll is on the floor, in tiles from the middle of it, right and down.</summary>
    public Vector2 Place => At(Gone).Place;

    /// <summary>How far the floor has gone by under the doll, right and down, in tiles.</summary>
    public (double X, double Y) Floor => Passed(Gone);

    /// <summary>The middle of where the feet stand, in tiles from the middle of the floor.</summary>
    public Vector2 Feet => Place + _middle * _scale;

    /// <summary>The walk or the run the doll shows, or null while it has none.</summary>
    public int? Walk { get; private set; }

    /// <summary>Raised when it goes over to another walk.</summary>
    public event Action? WalkChanged;

    public StudioMovementView(StudioMovement choices, IEntityManager entMan, IResourceCache cache, ITileDefinitionManager tiles)
    {
        _choices = choices;
        _entMan = entMan;
        _cache = cache;
        _tiles = tiles;
        _bodies = entMan.System<BodyRigSystem>();
        _sprites = entMan.System<SpriteSystem>();
        _tileSystem = entMan.System<TileSystem>();
        MinSize = new Vector2(Tiles * TileSize, Tiles * TileSize) * 2;
        RectClipContent = true;
        MouseFilter = MouseFilterMode.Pass;
    }

    /// <summary>Shows a doll, which goes on where the one before was, and the body it wears.</summary>
    public void Show(EntityUid? doll, BodyRigData? body)
    {
        if (doll != _doll)
        {
            (_before, _last) = (Gone, 0);
            _doll = doll;
        }

        if (ReferenceEquals(body, _body))
            return;

        _body = body;
        _steps.Clear();
        _shown = null;
        Fit();
    }

    /// <summary>Starts over, for a path that has nothing to do with the last one.</summary>
    public void Restart()
    {
        _before = -_last;
        _marks.Clear();
        _shown = null;
        Fit();
    }

    /// <summary>Finds where the feet are and how much room the body takes.</summary>
    private void Fit()
    {
        if (_body is not { } body)
            return;

        var pose = body.Animation(BodyRigTrigger.Pose, _choices.Pose);
        var stance = pose is { Frames.Count: > 0 } ? BodyRigPose.Apply(body, pose.Frames[^1]) : body;
        var feet = StudioBody.Footing(stance) ?? Box2.CenteredAround(Origin(body) + new Vector2(0, BodyRigRules.FrameSize / 2f), Vector2.One);
        _middle = (feet.Center - Origin(body)) / TileSize;
        _apart = feet.Size / 2 / TileSize;
    }

    /// <summary>The place on a body's canvas that is where its wearer is.</summary>
    private static Vector2 Origin(BodyRigData body)
    {
        return new Vector2(body.FrameX, body.FrameY) + new Vector2(BodyRigRules.FrameSize) / 2;
    }

    /// <summary>How far the body goes from the middle in a circle, in tiles, so that its feet stay on the floor.</summary>
    private float Radius
    {
        get
        {
            var apart = Math.Max(_apart.X * _scale.X, _apart.Y * _scale.Y) + Reach;
            return Math.Clamp(Tiles / 2f - apart, TightestCircle, WidestCircle);
        }
    }

    /// <summary>How far it reaches from the middle of the floor: up, down, and to either side.</summary>
    private (float Up, float Down, float Side) Around(BodyRigData body)
    {
        var floor = Tiles * TileSize / 2f;
        var origin = Origin(body);
        var circle = _choices.Path == StudioPath.Circle ? Radius * TileSize : 0;
        var middle = _middle * _scale * TileSize;
        return (Math.Max(floor, circle + middle.Y + origin.Y * _scale.Y),
            Math.Max(floor, circle - middle.Y + (body.Canvas - origin.Y) * _scale.Y),
            Math.Max(floor, circle + Math.Abs(middle.X) + Math.Max(origin.X, body.Canvas - origin.X) * _scale.X));
    }

    /// <summary>Where the doll is after so many tiles, from the middle of the floor, and which way it goes, right and down.</summary>
    private (Vector2 Place, Vector2 Towards) At(double gone)
    {
        var feet = _middle * _scale;
        switch (_choices.Path)
        {
            case StudioPath.North:
                return (-feet, new Vector2(0, -1));
            case StudioPath.South:
                return (-feet, new Vector2(0, 1));
            case StudioPath.West:
                return (-feet, new Vector2(-1, 0));
            case StudioPath.Circle:
                // From the top, clockwise.
                var (sin, cos) = Math.SinCos(gone / Radius);
                return (new Vector2((float) sin, (float) -cos) * Radius - feet, new Vector2((float) cos, (float) sin));
            default:
                return (-feet, new Vector2(1, 0));
        }
    }

    /// <summary>How far the floor has gone by once the doll went so many tiles.</summary>
    private (double X, double Y) Passed(double gone)
    {
        if (_choices.Path == StudioPath.Circle)
            return (0, 0);

        var towards = At(gone).Towards;
        return (-towards.X * gone, -towards.Y * gone);
    }

    /// <summary>The side a body shows that goes some way, as the game picks it.</summary>
    public static Direction FacingOf(Vector2 towards)
    {
        var angle = new Vector2(towards.X, -towards.Y).ToWorldAngle().Reduced().FlipPositive();
        return SpriteComponent.Layer.GetDirection(RsiDirectionType.Dir4, angle) switch
        {
            RsiDirection.North => Direction.North,
            RsiDirection.East => Direction.East,
            RsiDirection.West => Direction.West,
            _ => Direction.South,
        };
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        if (VisibleInTree)
            Go(_choices.Plays ? Math.Min(args.DeltaSeconds, LongestStep) * _choices.Rate : 0);
    }

    /// <summary>Has the doll go on for some seconds.</summary>
    public void Go(float seconds)
    {
        if (_doll is not { } doll || !_entMan.TryGetComponent<SpriteComponent>(doll, out var sprite))
            return;

        _scale = Vector2.Max(sprite.Scale, new Vector2(0.1f));

        // What it was told before is done now, and only that is drawn.
        if (_bodies.WalkOf(doll) is { } walk)
            Follow(walk);

        _bodies.WalkDoll(doll, _choices.Pose, seconds * _choices.Speed, _choices.Speed, seconds);
        var facing = FacingOf(At(Gone).Towards);
        if (facing != Facing || !sprite.EnableDirectionOverride)
            _bodies.SetFacing(doll, facing);

        Facing = facing;
    }

    /// <summary>Takes note of where the doll is, and marks where its feet were put.</summary>
    private void Follow(BodyRigDollWalk walk)
    {
        _last = walk.Gone;
        if (walk.Walk != Walk)
        {
            Walk = walk.Walk;
            WalkChanged?.Invoke();
        }

        if (walk.Walk is not { } number || _body?.Animation(BodyRigTrigger.Walk, number) is not { Length: > 0 } animation)
        {
            _shown = null;
            _marks.Clear();
            return;
        }

        var on = walk.Round - _round;
        _rounds += on < 0 ? on + 1 : on;
        _round = walk.Round;
        _marks.RemoveAll(mark => _rounds - mark.Round > MarkRounds);

        var frame = animation.FrameAt(walk.Round * animation.Length);
        if (_shown == (number, frame) || StepsOf(number) is not { } steps)
            return;

        _shown = (number, frame);
        if (_stands.Length != steps.Feet)
            (_stands, _stood) = (new int[steps.Feet], new bool[steps.Feet]);

        // A foot stands where it is as the frame begins, which was a moment ago.
        var began = 0;
        for (var i = 0; i < frame; i++)
        {
            began += animation.Frames[i].Time;
        }

        var since = Math.Max(0, walk.Round - (double) began / animation.Length);
        var back = animation.Stride > 0
            ? since * animation.Stride * _scale.X / TileSize
            : since * animation.Length / 1000 / BodyRigSystem.PaceAt(_choices.Speed) * _choices.Speed;
        var gone = Gone - back;
        var (place, towards) = At(gone);
        var passed = Passed(gone);
        var facing = Array.IndexOf(Facings, FacingOf(towards));
        for (var foot = 0; foot < steps.Feet; foot++)
        {
            var at = steps.StandsAt(foot, frame, facing);
            if (at != null && !_stood[foot])
                _stands[foot]++;

            _stood[foot] = at != null;
            if (at is not { } sole)
                continue;

            var spot = place + (sole - Origin(_body)) * _scale / TileSize;
            _marks.Add(new StudioFootMark(foot, _stands[foot], spot.X - passed.X, spot.Y - passed.Y, _rounds));
        }

        if (_marks.Count > MaxMarks)
            _marks.RemoveRange(0, _marks.Count - MaxMarks);
    }

    /// <summary>The feet in a walk of the body shown, or null when it has no such walk.</summary>
    public StudioSteps? StepsOf(int walk)
    {
        if (_steps.TryGetValue(walk, out var known))
            return known;

        return _body?.Animation(BodyRigTrigger.Walk, walk) is { Frames.Count: > 0 } animation ? _steps[walk] = StudioBody.StepsOf(_body, animation) : null;
    }

    /// <summary>The facings in the order that art has them.</summary>
    private static readonly Direction[] Facings = { Direction.South, Direction.North, Direction.East, Direction.West };

    protected override void Draw(DrawingHandleScreen handle)
    {
        if (_doll is not { } doll || _body is not { } body || !_entMan.EntityExists(doll))
            return;

        var (up, down, side) = Around(body);
        var zoom = MathF.Max(1, MathF.Floor(Math.Min(PixelSize.X / (side * 2), PixelSize.Y / (up + down))));
        var middle = new Vector2(PixelSize.X / 2f, (PixelSize.Y - (up + down) * zoom) / 2 + up * zoom).Floored();
        var tile = TileSize * zoom;
        var passed = Floor;
        DrawFloor(handle, middle, tile, passed);
        if (_choices.Marks)
            DrawMarks(handle, middle, tile, zoom, passed);

        // Nothing else draws a doll, so its layers would otherwise wait to be updated.
        _sprites.ForceUpdate(doll);
        handle.DrawEntity(doll, middle + Place * tile, new Vector2(zoom, zoom), Angle.Zero, Angle.Zero, Facing);
    }

    /// <summary>The floor in tiles that is cut where it ends, as it goes by without an end.</summary>
    private void DrawFloor(DrawingHandleScreen handle, Vector2 middle, float tile, (double X, double Y) passed)
    {
        if (!_tiles.TryGetDefinition(_choices.Floor, out var found) || found is not ContentTileDefinition { Sprite: { } sprite } floor)
            return;

        var texture = _cache.GetResource<TextureResource>(sprite).Texture;
        var half = Tiles / 2f;
        var (left, top) = ((int) Math.Floor(-half - passed.X), (int) Math.Floor(-half - passed.Y));
        for (var y = top; y <= top + Tiles; y++)
        {
            for (var x = left; x <= left + Tiles; x++)
            {
                var from = new Vector2((float) (x + passed.X), (float) (y + passed.Y));
                var shows = new UIBox2(Vector2.Max(from, new Vector2(-half)), Vector2.Min(from + Vector2.One, new Vector2(half)));
                if (shows.Width <= 0 || shows.Height <= 0)
                    continue;

                // The same tile looks the same for as long as it is seen.
                var variant = _tileSystem.PickVariant(floor, Seed(x, y)) % Math.Max(1, texture.Width / TileSize);
                var region = new UIBox2((shows.TopLeft - from) * TileSize, (shows.BottomRight - from) * TileSize).Translated(new Vector2(variant * TileSize, 0));
                handle.DrawTextureRectRegion(texture, new UIBox2(middle + shows.TopLeft * tile, middle + shows.BottomRight * tile), region);
            }
        }
    }

    private static int Seed(int x, int y)
    {
        return x * 73856093 ^ y * 19349663;
    }

    private void DrawMarks(DrawingHandleScreen handle, Vector2 middle, float tile, float zoom, (double X, double Y) passed)
    {
        const float half = Tiles / 2f;
        foreach (var mark in _marks)
        {
            var at = new Vector2((float) (mark.X + passed.X), (float) (mark.Y + passed.Y));
            if (Math.Abs(at.X) > half || Math.Abs(at.Y) > half)
                continue;

            var alpha = (float) Math.Clamp(1 - (_rounds - mark.Round) / MarkRounds, 0, 1);
            var spot = (middle + at * tile).Floored();
            handle.DrawRect(Dot(spot, zoom * 1.5f), MarkEdge.WithAlpha(MarkEdge.A * alpha));
            handle.DrawRect(Dot(spot, zoom), MarkColour.WithAlpha(alpha));
        }

        static UIBox2 Dot(Vector2 spot, float by) => new(spot - new Vector2(by), spot + new Vector2(by));
    }
}

/// <summary>Where a foot was put on the floor.</summary>
/// <param name="Stand">How often the foot was put down by then: marks with the same are of one step.</param>
/// <param name="X">Where on the floor, right and down in tiles.</param>
/// <param name="Round">When, in rounds of the walk.</param>
public readonly record struct StudioFootMark(int Foot, int Stand, double X, double Y, double Round);
