using System.Numerics;
using Content.Shared._WG.RaceTajaran;
using Content.Shared.Doors.Components;
using Robust.Client.GameObjects;

namespace Content.Client._WG.RaceTajaran;

/// <summary>
/// Draws the same three claw strokes over every wall, rock or door with a sign in it, and hides them while the door is
/// open. The client doesn't know which sign it is.
/// </summary>
public sealed partial class WGCaravanSignVisualsSystem : EntitySystem
{
    [Dependency] private AppearanceSystem _appearance = default!;
    [Dependency] private SpriteSystem _sprite = default!;

    private const string Sprite = "Effects/crayondecals.rsi";
    private const string Stroke = "slash";
    private static readonly Color Scratches = Color.FromHex("#CFC8B8D0");
    private static readonly Vector2 Size = new(0.8f, 0.8f);

    private static readonly (WGCaravanSignLayers Key, float Offset)[] Strokes =
    {
        (WGCaravanSignLayers.Left, -0.14f),
        (WGCaravanSignLayers.Middle, 0f),
        (WGCaravanSignLayers.Right, 0.14f),
    };

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGScratchedSurfaceComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<WGScratchedSurfaceComponent, AppearanceChangeEvent>(OnAppearance);
        SubscribeLocalEvent<WGScratchedSurfaceComponent, ComponentShutdown>(OnShutdown);
    }

    private void OnStartup(Entity<WGScratchedSurfaceComponent> ent, ref ComponentStartup args)
    {
        if (!TryComp<SpriteComponent>(ent, out var sprite))
            return;

        foreach (var (key, offset) in Strokes)
        {
            var layer = _sprite.AddLayer((ent.Owner, sprite), new PrototypeLayerData
            {
                RsiPath = Sprite,
                State = Stroke,
                Color = Scratches,
                Scale = Size,
                Offset = new Vector2(offset, 0f),
            }, null);
            _sprite.LayerMapSet((ent.Owner, sprite), key, layer);
        }

        SetShown((ent.Owner, sprite));
    }

    private void OnAppearance(Entity<WGScratchedSurfaceComponent> ent, ref AppearanceChangeEvent args)
    {
        if (args.Sprite != null)
            SetShown((ent.Owner, args.Sprite));
    }

    private void OnShutdown(Entity<WGScratchedSurfaceComponent> ent, ref ComponentShutdown args)
    {
        if (TerminatingOrDeleted(ent) || !TryComp<SpriteComponent>(ent, out var sprite))
            return;

        foreach (var (key, _) in Strokes)
            _sprite.RemoveLayer((ent.Owner, sprite), key, false);
    }

    private void SetShown(Entity<SpriteComponent> ent)
    {
        // A plain wall has no appearance.
        var open = TryComp<AppearanceComponent>(ent, out var appearance)
                   && _appearance.TryGetData<DoorState>(ent, DoorVisuals.State, out var state, appearance)
                   && state is DoorState.Open or DoorState.Opening or DoorState.Closing;
        foreach (var (key, _) in Strokes)
        {
            if (_sprite.LayerMapTryGet((ent.Owner, ent.Comp), key, out var layer, false))
                _sprite.LayerSetVisible((ent.Owner, ent.Comp), layer, !open);
        }
    }

    private enum WGCaravanSignLayers : byte
    {
        Left,
        Middle,
        Right,
    }
}