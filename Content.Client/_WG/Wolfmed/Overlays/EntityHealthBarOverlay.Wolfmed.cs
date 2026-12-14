using System.Numerics;
using Content.Client._WG.Wolfmed.Overlays;
using Content.Shared._WG.Wolfmed.Consciousness;
using Robust.Client.Graphics;

namespace Content.Client.Overlays;

public sealed partial class EntityHealthBarOverlay
{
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
            bounds.Height / 2 - 4f / EyeManager.PixelsPerMeter));
        return true;
    }
}
