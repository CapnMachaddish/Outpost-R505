using System.Numerics;
using Content.Server._WG.GroundCover;
using Content.Server.Decals;
using Content.Shared.Decals;
using Robust.Shared.Timing;

namespace Content.Server._WG.BloodTrail;

/// <summary>Age recent blood in place. Never scan a grid or schedule a timer for each decal.</summary>
public sealed partial class WGBloodDecalSystem : EntitySystem
{
    [Dependency] private DecalSystem _decals = default!;
    [Dependency] private IGameTiming _time = default!;
    [Dependency] private WGGroundCoverSystem _weather = default!;

    private readonly record struct Mark(EntityUid Grid, uint Id, Vector2i Tile, Color Tint, TimeSpan Born,
        TimeSpan Checked, float Rain = 0, int Stage = 0, int Wash = 0);

    private readonly Queue<Mark> _marks = new();
    private readonly Dictionary<EntityUid, float> _rain = new();
    private TimeSpan _next;

    /// <summary>Register a live splat or blood print by its existing decal ID.</summary>
    public void Track(EntityUid grid, uint id, Vector2 centre, Color tint)
    {
        if (_marks.Count >= 4096)
            _marks.Dequeue();
        _marks.Enqueue(new Mark(grid, id, centre.Floored(), tint, _time.CurTime, _time.CurTime));
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _time.CurTime;
        if (_marks.Count == 0 || now < _next)
            return;
        _next = now + TimeSpan.FromSeconds(1);
        _rain.Clear();
        var budget = Math.Min(256, _marks.Count);
        for (var i = 0; i < budget; i++)
        {
            var mark = _marks.Dequeue();
            if (!TryComp<DecalGridComponent>(mark.Grid, out var grid) ||
                !TryComp(mark.Grid, out TransformComponent? xf) || xf.MapUid is not { } map)
                continue;

            if (!_rain.TryGetValue(map, out var rain))
                _rain[map] = rain = _weather.GetPrecipitation(map).Rain;
            var exposure = mark.Rain;
            if (rain > 0 && _weather.IsOpen(mark.Grid, mark.Tile))
                exposure += rain * (float) (now - mark.Checked).TotalSeconds;
            if (exposure >= 30)
            {
                _decals.RemoveDecal(mark.Grid, mark.Id, grid);
                continue;
            }

            // Only dirty a decal chunk at visible changes. Preserve original alpha and alien blood hues.
            var elapsed = now - mark.Born;
            var stage = elapsed >= FootPrintsSystem.WGStainLifetime ? 2 : elapsed.TotalSeconds >= 10 ? 1 : 0;
            var wash = (int) (exposure / 10);
            if (stage != mark.Stage || wash != mark.Wash)
            {
                var shade = stage == 2 ? new Color(0.64f, 0.50f, 0.42f) :
                    stage == 1 ? new Color(0.85f, 0.78f, 0.73f) : Color.White;
                var tint = (mark.Tint * shade).WithAlpha(mark.Tint.A * (1f - wash / 3f));
                if (!_decals.SetDecalColor(mark.Grid, mark.Id, tint, grid))
                    continue;
            }
            _marks.Enqueue(mark with { Checked = now, Rain = exposure, Stage = stage, Wash = wash });
        }
    }
}
