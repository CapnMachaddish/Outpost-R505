using System.Numerics;
using Content.Client._WG.CharacterSize;
using Content.Client._WG.Wolfmed.Overlays;
using Content.Shared._WG.Wolfmed.Consciousness;
using Content.Shared.Damage;
using Content.Shared.StatusIcon.Components;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;

namespace Content.Client.Overlays;

public sealed partial class EntityHealthBarOverlay
{
    /// <summary>How many pixels the meter sits below the top of the body.</summary>
    private const float MeterDrop = 4f;

    /// <summary>Keep full health uncluttered and let the stock HUD handle bodies outside Wolfmed.</summary>
    internal bool HasWolfmedReading(EntityUid uid, out WolfmedReading reading)
    {
        reading = default;
        if (!_entManager.TryGetComponent<WolfmedConsciousnessComponent>(uid, out var vitals) ||
            !_entManager.System<SharedWolfmedConsciousnessSystem>().OwnsMobState(uid))
            return false;

        reading = vitals.Reading;
        return true;
    }

    /// <summary>
    /// How far above a body its health bar reaches, or null if it shows none, so other bars can go over it. The bar of a
    /// short character stays at its species' height.
    /// </summary>
    public float? BarTop(EntityUid uid, SpriteComponent sprite)
    {
        if (!_entManager.TryGetComponent<DamageableComponent>(uid, out var damageable)
            || damageable.DamageContainerID == null
            || !DamageContainers.Contains(damageable.DamageContainerID)
            || _prototype.TryIndex(StatusIcon, out var icon)
                && !_statusIconSystem.IsVisible((uid, _entManager.GetComponent<MetaDataComponent>(uid)), icon))
        {
            return null;
        }

        var top = CharacterSizeOverhead.Bounds(_entManager, uid, sprite,
            _entManager.GetComponentOrNull<StatusIconComponent>(uid)?.Bounds).Height / 2f;
        if (!HasWolfmedReading(uid, out var reading))
            return top;

        return reading.Reserve == 100 ? null : top + (WolfmedMeter.Height - MeterDrop) / EyeManager.PixelsPerMeter;
    }

    /// <summary>One badge and reserve meter, with no second critical icon.</summary>
    private bool DrawWolfmed(EntityUid uid, DrawingHandleWorld handle, Box2 bounds, Vector2 position, Matrix3x2 rotation)
    {
        if (!HasWolfmedReading(uid, out var reading))
            return false;

        if (reading.Reserve == 100)
            return true;

        var texture = _entManager.System<WolfmedMeterSystem>().Meter(reading, animate: true);
        handle.SetTransform(rotation * Matrix3x2.CreateTranslation(position));
        handle.DrawTexture(texture, new Vector2(-WolfmedMeter.Width / 2f / EyeManager.PixelsPerMeter,
            bounds.Height / 2 - MeterDrop / EyeManager.PixelsPerMeter));
        return true;
    }
}
