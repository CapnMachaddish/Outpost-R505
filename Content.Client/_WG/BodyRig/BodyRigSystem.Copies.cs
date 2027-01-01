using System.Linq;
using System.Numerics;
using Content.Shared._WG.BodyRig;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Utility;
using Robust.Shared.Graphics.RSI;

namespace Content.Client._WG.BodyRig;

// Sprites that other systems copy off a wearer. A copy isn't the wearer, so nothing places what is at anchors on it: it is
// copied while the wearer is turned the way the copy will be (Turn), or with how each layer is in every facing.
public sealed partial class BodyRigSystem
{
    /// <summary>Copies a humanoid's sprite as it is drawn facing one way.</summary>
    public void CopyFacing(Entity<SpriteComponent?> from, Entity<SpriteComponent?> to, Direction direction)
    {
        var facing = Turn(from, direction.Convert(RsiDirectionType.Dir4));
        try
        {
            _sprite.CopySprite(from, to);
        }
        finally
        {
            Turn(from, facing);
        }
    }

    /// <summary>The way a sprite is drawn facing.</summary>
    public Direction FacingOf(EntityUid uid, SpriteComponent sprite)
    {
        return ((RsiDirection) Facing(uid, sprite)).Convert();
    }

    /// <summary>Gives the flames of a copy the shader that fits them to the body again, for what set all layers to another.</summary>
    public void KeepFire(Entity<SpriteComponent?> copy)
    {
        if (!Resolve(copy, ref copy.Comp, false))
            return;

        foreach (var (key, mapKey) in FireLayers)
        {
            if (_sprite.LayerMapTryGet(copy, mapKey, out _, false) && _sprite.LayerMapTryGet(copy, key, out var index, false))
                copy.Comp!.LayerSetShader(index, FireShader);
        }
    }

    /// <summary>How each layer of a humanoid is drawn in every facing now; null for one that wears no custom body.</summary>
    public BodyRigStill? StillOf(Entity<SpriteComponent?> ent)
    {
        if (!_worn.TryGetValue(ent, out var worn) || !Resolve(ent, ref ent.Comp, false))
            return null;

        var still = new BodyRigStill();
        var before = worn.Facing;
        for (var f = 0; f < BodyRigRules.Facings; f++)
        {
            Show(ent, worn, f);
            still.Facings[f] = ent.Comp!.AllLayers
                .Select(layer => layer is SpriteComponent.Layer own
                    ? new BodyRigStill.Layer(own.Offset, own.Rotation, own.Scale, own.Visible, own.CopyToShaderParameters, own.ActualRsi, own.State)
                    : default)
                .ToArray();
        }

        Show(ent, worn, before);
        return still;
    }

    /// <summary>Has a copy show how the humanoid was drawn facing the way the copy does now.</summary>
    /// <param name="facing">The facing it shows, which is kept for the next time.</param>
    public void ShowStill(Entity<SpriteComponent?> copy, BodyRigStill still, ref int facing)
    {
        if (!Resolve(copy, ref copy.Comp, false))
            return;

        var now = Facing(copy, copy.Comp!);
        if (now == facing)
            return;

        facing = now;
        for (var i = 0; i < still.Facings[now].Length; i++)
        {
            if (!copy.Comp!.TryGetLayer(i, out var layer))
                return;

            var look = still.Facings[now][i];
            _sprite.LayerSetOffset(copy, i, look.Offset);
            _sprite.LayerSetRotation(copy, i, look.Rotation);
            _sprite.LayerSetScale(copy, i, look.Scale);
            layer.CopyToShaderParameters = look.Copy;
            if (look.Rsi != null && (layer.ActualRsi != look.Rsi || layer.State != look.State))
                _sprite.LayerSetRsi(copy, i, look.Rsi, look.State);

            _sprite.LayerSetVisible(copy, i, look.Visible);
        }
    }
}

/// <summary>How every layer of a custom body's wearer was drawn in each facing.</summary>
public sealed class BodyRigStill
{
    public readonly Layer[][] Facings = new Layer[BodyRigRules.Facings][];

    public readonly record struct Layer(
        Vector2 Offset,
        Angle Rotation,
        Vector2 Scale,
        bool Visible,
        SpriteComponent.CopyToShaderParameters? Copy,
        RSI? Rsi,
        RSI.StateId State);
}
