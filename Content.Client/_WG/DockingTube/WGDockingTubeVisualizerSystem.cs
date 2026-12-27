using Content.Shared._WG.DockingTube;
using Content.Shared.Doors.Components;
using Robust.Client.GameObjects;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client._WG.DockingTube;

/// <summary>Draws and lights the pieces of docking tubes as their style says, in their ship's colour.</summary>
public sealed partial class WGDockingTubeVisualizerSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private PointLightSystem _lights = default!;
    [Dependency] private SpriteSystem _sprites = default!;
    [Dependency] private WGDockingTubeStyleSystem _styles = default!;

    private const string LayerKey = "wg-docking-tube-";

    /// <summary>Time between two looks at whether a ship's colour has changed, in seconds.</summary>
    private const float ColorTime = 0.5f;

    /// <summary>How bright a flashing light stays between two flashes.</summary>
    private const float LeastFlash = 0.35f;

    /// <summary>How much of a ship's colour its lights take. Lit in its own full colour, a tinted sprite goes dark.</summary>
    private const float LightTint = 0.45f;

    private float _untilColor;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGDockingTubeVisualsComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<WGDockingTubeVisualsComponent, AfterAutoHandleStateEvent>(OnState);
        SubscribeLocalEvent<PrototypesReloadedEventArgs>(OnReloaded);
    }

    private void OnStartup(Entity<WGDockingTubeVisualsComponent> ent, ref ComponentStartup args)
    {
        Draw(ent);
    }

    private void OnState(Entity<WGDockingTubeVisualsComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        Draw(ent);
    }

    private void OnReloaded(PrototypesReloadedEventArgs args)
    {
        if (!args.WasModified<WGDockingTubeStylePrototype>())
            return;

        var query = AllEntityQuery<WGDockingTubeVisualsComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            // Built anew, but still knowing which layers to take down first.
            if (TryComp<WGDockingTubeDrawnComponent>(uid, out var drawn))
                drawn.Piece = null;

            Draw((uid, comp));
        }
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        _untilColor -= frameTime;
        var recolor = _untilColor <= 0f;
        if (recolor)
            _untilColor = ColorTime;

        var query = EntityQueryEnumerator<WGDockingTubeDrawnComponent, WGDockingTubeVisualsComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var drawn, out var visuals, out var xform))
        {
            if (recolor && _styles.GetShipColor(xform.GridUid, _styles.GetStyle(uid)) != drawn.Color)
                Draw((uid, visuals));

            if (drawn.Light is { } light && light.Blink > TimeSpan.Zero)
                _lights.SetEnergy(uid, light.Energy * Flash(light));
        }
    }

    /// <summary>
    /// How bright a flashing light is now: full for the first half of its time, then fading. It never goes out, as it may be
    /// the only light in the passage.
    /// </summary>
    private float Flash(WGDockingTubeLight light)
    {
        var time = _timing.RealTime.TotalSeconds / light.Blink.TotalSeconds % 1d;
        return time < 0.5d ? 1f : MathF.Max(LeastFlash, 1f - (float) (time - 0.5d) * 5f);
    }

    private void Draw(Entity<WGDockingTubeVisualsComponent> ent)
    {
        if (!TryComp<SpriteComponent>(ent, out var sprite))
            return;

        var style = _styles.GetStyle(ent);
        var piece = style.GetPiece(ent.Comp.Piece);
        var drawn = EnsureComp<WGDockingTubeDrawnComponent>(ent);
        drawn.Color = _styles.GetShipColor(Transform(ent).GridUid, style);
        if (drawn.Piece != piece)
            Build((ent, sprite), drawn, piece);

        for (var i = 0; i < piece.Layers.Count; i++)
        {
            var layer = piece.Layers[i];
            if (!_sprites.LayerMapTryGet((ent, sprite), LayerKey + i, out var index, false))
                continue;

            var color = layer.Layer.Color ?? Color.White;
            _sprites.LayerSetVisible((ent, sprite), index, Shows(layer.When, ent.Comp.Look));
            _sprites.LayerSetColor((ent, sprite), index, layer.ShipColor ? color * drawn.Color : color);
        }

        Light(ent, drawn, piece);
    }

    /// <summary>Puts down a piece's layers, over whatever its entity came with other than its maintenance panel.</summary>
    private void Build(Entity<SpriteComponent> ent, WGDockingTubeDrawnComponent drawn, WGDockingTubePieceStyle piece)
    {
        for (var i = 0; i < drawn.Count; i++)
        {
            if (i == drawn.Door)
                _sprites.LayerMapRemove(ent.AsNullable(), LayerKey + i);
            else
                _sprites.RemoveLayer(ent.AsNullable(), LayerKey + i, false);
        }

        drawn.Piece = piece;
        drawn.Count = piece.Layers.Count;
        drawn.Door = -1;
        for (var i = 0; i < piece.Layers.Count; i++)
        {
            var layer = piece.Layers[i];
            int index;
            if (layer.Door && _sprites.LayerMapTryGet(ent.AsNullable(), DoorVisualLayers.Base, out var door, false))
            {
                // The entity's own door layer, as the door system animates that one. Its state is left to it.
                index = door;
                drawn.Door = i;
                _sprites.LayerSetData(ent.AsNullable(), index, layer.Layer);
                if (TryComp<DoorComponent>(ent, out var comp) && comp.State == DoorState.Open)
                    _sprites.LayerSetRsiState(ent.AsNullable(), index, comp.OpenSpriteState);
            }
            else
            {
                index = _sprites.AddLayer(ent.AsNullable(), layer.Layer, i);
            }

            _sprites.LayerMapSet(ent.AsNullable(), LayerKey + i, index);
        }
    }

    private void Light(EntityUid uid, WGDockingTubeDrawnComponent drawn, WGDockingTubePieceStyle piece)
    {
        if (!_lights.TryGetLight(uid, out var point))
            return;

        drawn.Light = null;
        var look = Comp<WGDockingTubeVisualsComponent>(uid).Look;
        foreach (var light in piece.Lights)
        {
            if (!Shows(light.When, look))
                continue;

            drawn.Light = light;
            break;
        }

        _lights.SetEnabled(uid, drawn.Light != null, point);
        if (drawn.Light is not { } lit)
            return;

        _lights.SetColor(uid, lit.ShipColor ? lit.Color * Color.InterpolateBetween(Color.White, drawn.Color, LightTint) : lit.Color, point);
        _lights.SetRadius(uid, lit.Radius, point);
        _lights.SetEnergy(uid, lit.Energy, point);
    }

    private static bool Shows(List<WGDockingTubeLook> when, WGDockingTubeLook look)
    {
        return when.Count == 0 || when.Contains(look);
    }
}
