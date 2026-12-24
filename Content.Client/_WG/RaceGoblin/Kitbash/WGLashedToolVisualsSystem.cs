using System.Numerics;
using Content.Shared._WG.RaceGoblin.Kitbash;
using Content.Shared.Hands;
using Content.Shared.Item;
using Robust.Client.GameObjects;
using Robust.Shared.Maths;

namespace Content.Client._WG.RaceGoblin.Kitbash;

/// <summary>
/// Draws a lashed tool out of the pictures of the two tools in it: the one in use on top, the other upside down behind it,
/// and what ties them over the middle.
/// </summary>
public sealed partial class WGLashedToolVisualsSystem : EntitySystem
{
    [Dependency] private SharedItemSystem _items = default!;
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private WGLashedToolSystem _lashed = default!;

    private static readonly Vector2 FrontOffset = new(0.06f, 0.14f);
    private static readonly Angle FrontTurn = Angle.FromDegrees(-15);
    private static readonly Angle BackTurn = Angle.FromDegrees(165);
    private const float ToolScale = 0.8f;
    private const float BindingScale = 0.4f;

    /// <summary>Drawn on the next tick, when the tools inside have the colours they came with.</summary>
    private readonly HashSet<EntityUid> _waiting = new();

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGLashedToolComponent, WGLashedToolChangedEvent>(OnChanged);
        SubscribeLocalEvent<WGLashedToolComponent, GetInhandVisualsEvent>(OnGetInhand);
    }

    private void OnChanged(Entity<WGLashedToolComponent> ent, ref WGLashedToolChangedEvent args)
    {
        _waiting.Add(ent);
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_waiting.Count == 0)
            return;

        foreach (var uid in _waiting)
        {
            if (TryComp<WGLashedToolComponent>(uid, out var lashed) && TryComp<SpriteComponent>(uid, out var sprite))
                Redraw((uid, lashed), sprite);
        }

        _waiting.Clear();
    }

    private void Redraw(Entity<WGLashedToolComponent> ent, SpriteComponent sprite)
    {
        if (_lashed.Pointing(ent) is not { } front || _lashed.Pointing(ent, true) is not { } back)
            return;

        Entity<SpriteComponent?> target = (ent.Owner, sprite);
        while (_sprite.RemoveLayer(target, 0, false))
        {
        }

        Draw(target, back, -FrontOffset, BackTurn, ToolScale);
        Draw(target, front, FrontOffset, FrontTurn, ToolScale);
        if (_lashed.Binding(ent) is { } binding)
            Draw(target, binding, Vector2.Zero, Angle.Zero, BindingScale);

        _items.VisualsChanged(ent);
    }

    /// <summary>Copies every visible layer of an item, moved, turned and scaled as one.</summary>
    private void Draw(Entity<SpriteComponent?> target, EntityUid item, Vector2 offset, Angle turn, float scale)
    {
        if (!TryComp<SpriteComponent>(item, out var from))
            return;

        for (var i = 0; _sprite.TryGetLayer((item, from), i, out var layer, false); i++)
        {
            if (!layer.Visible || layer.Blank)
                continue;

            int index;
            if (layer.State.IsValid && layer.ActualRsi is { } rsi)
                index = _sprite.AddRsiLayer(target, layer.State, rsi);
            else if (layer.Texture is { } texture)
                index = _sprite.AddTextureLayer(target, texture);
            else
                continue;

            _sprite.LayerSetColor(target, index, layer.Color * from.Color);
            _sprite.LayerSetScale(target, index, layer.Scale * from.Scale * scale);
            _sprite.LayerSetRotation(target, index, layer.Rotation + turn);
            _sprite.LayerSetOffset(target, index, offset + turn.RotateVec(layer.Offset * scale));
        }
    }

    /// <summary>In the hand it looks like the tool in use.</summary>
    private void OnGetInhand(Entity<WGLashedToolComponent> ent, ref GetInhandVisualsEvent args)
    {
        if (_lashed.Pointing(ent) is not { } half)
            return;

        var ev = new GetInhandVisualsEvent(args.User, args.Location);
        RaiseLocalEvent(half, ev);
        foreach (var (key, layer) in ev.Layers)
        {
            if (layer.RsiPath != null || layer.TexturePath != null)
            {
                args.Layers.Add((key, layer));
                continue;
            }

            // A layer with no picture of its own takes the item's.
            if (CompOrNull<SpriteComponent>(half)?.BaseRSI is { } rsi)
                args.Layers.Add((key, new PrototypeLayerData { RsiPath = rsi.Path.ToString(), State = layer.State, Color = layer.Color }));
        }
    }
}
