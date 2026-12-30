using System.Numerics;
using Content.Shared._WG.AiSight;
using Robust.Client.Graphics;
using Robust.Shared.Timing;

namespace Content.Client._WG.AiSight;

/// <summary>Holds what the server told this AI of its ship's sight. It is kept until the server says to forget it.</summary>
public sealed partial class WGAiSightSystem : SharedWGAiSightSystem
{
    /// <summary>How long a shape takes to its next place: the time between two looks of the server.</summary>
    private static readonly TimeSpan Step = TimeSpan.FromSeconds(0.25);

    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IOverlayManager _overlays = default!;

    private readonly Dictionary<NetEntity, WGAiMachine> _machines = new();
    private readonly Dictionary<Vector2i, WGAiSightChunk> _chunks = new();
    private readonly Dictionary<ushort, Shape> _shapes = new();

    /// <summary>The ship all of it is about.</summary>
    public NetEntity Ship { get; private set; }

    public IReadOnlyDictionary<NetEntity, WGAiMachine> Machines => _machines;

    /// <summary>By chunk of eight by eight tiles.</summary>
    public IReadOnlyDictionary<Vector2i, WGAiSightChunk> Chunks => _chunks;

    public IReadOnlyCollection<Shape> Shapes => _shapes.Values;

    /// <summary>Somebody a machine sees, on the way from one told place to the next.</summary>
    public sealed class Shape
    {
        public Vector2 From;
        public Vector2 To;
        public TimeSpan Start;
        public bool Small;
    }

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<WGAiSightEvent>(OnSight);
        _overlays.AddOverlay(new WGAiLabelOverlay(this));
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _overlays.RemoveOverlay<WGAiLabelOverlay>();
    }

    public override bool Reports(EntityUid machine)
    {
        const WGAiMachineState needed = WGAiMachineState.Answers | WGAiMachineState.Works;
        return TryGetNetEntity(machine, out var net)
            && _machines.TryGetValue(net.Value, out var known)
            && (known.State & needed) == needed;
    }

    /// <summary>Where a shape is drawn now, on the ship.</summary>
    public Vector2 PlaceOf(Shape shape)
    {
        var way = Math.Clamp((float) ((_timing.RealTime - shape.Start).TotalSeconds / Step.TotalSeconds), 0f, 1f);
        return Vector2.Lerp(shape.From, shape.To, way);
    }

    private void OnSight(WGAiSightEvent args)
    {
        if (args.Start)
        {
            _machines.Clear();
            _chunks.Clear();
            _shapes.Clear();
        }

        Ship = args.Ship;
        foreach (var machine in args.GoneMachines)
        {
            _machines.Remove(machine);
        }

        foreach (var machine in args.Machines)
        {
            _machines[machine.Machine] = machine;
        }

        foreach (var chunk in args.Chunks)
        {
            var at = new Vector2i(chunk.X, chunk.Y);
            if (chunk.Shape == 0 && chunk.Quiet == 0)
                _chunks.Remove(at);
            else
                _chunks[at] = chunk;
        }

        foreach (var gone in args.GoneShapes)
        {
            _shapes.Remove(gone);
        }

        foreach (var told in args.Shapes)
        {
            var to = new Vector2(WGAiSightUnits.Unpack(told.X), WGAiSightUnits.Unpack(told.Y));
            if (_shapes.TryGetValue(told.Id, out var shape))
                shape.From = PlaceOf(shape);
            else
                _shapes[told.Id] = shape = new Shape { From = to };

            shape.To = to;
            shape.Start = _timing.RealTime;
            shape.Small = told.Small;
        }
    }
}
