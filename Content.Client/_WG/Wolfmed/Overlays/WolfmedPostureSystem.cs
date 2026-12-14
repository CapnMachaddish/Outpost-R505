using Content.Shared._WG.Wolfmed.Consciousness;
using Content.Shared.Buckle;
using Content.Shared.Standing;
using Robust.Client.GameObjects;

namespace Content.Client._WG.Wolfmed.Overlays;

/// <summary>Small posture changes and chassis power pulses visible without medical equipment.</summary>
public sealed partial class WolfmedPostureSystem : EntitySystem
{
    [Dependency] private SpriteSystem _sprites = default!;
    [Dependency] private StandingStateSystem _standing = default!;
    [Dependency] private SharedBuckleSystem _buckle = default!;

    private readonly List<(EntityUid Uid, Angle Base, Angle Pose, Color Original, Color Tint)> _last = new();
    private float _time;

    public override void Initialize()
    {
        base.Initialize();
        UpdatesAfter.Add(typeof(AnimationPlayerSystem));
        UpdatesAfter.Add(typeof(AppearanceSystem));
    }

    public override void FrameUpdate(float frameTime)
    {
        // Preserve changes made by standing, damage flashes and other animations.
        foreach (var (uid, originalRotation, pose, originalColor, tint) in _last)
        {
            if (!TryComp(uid, out SpriteComponent? sprite))
                continue;
            if (sprite.Rotation == pose && pose != originalRotation)
                _sprites.SetRotation((uid, sprite), originalRotation);
            if (sprite.Color == tint && originalColor != tint)
                _sprites.SetColor((uid, sprite), originalColor);
        }
        _last.Clear();
        _time = (_time + frameTime) % 60f;
        var wave = MathF.Sin(_time * MathF.Tau);

        var query = EntityQueryEnumerator<WolfmedConsciousnessComponent, SpriteComponent>();
        while (query.MoveNext(out var uid, out var vitals, out var sprite))
        {
            var (tilt, tint) = vitals.Reading switch
            {
                { Condition: WolfmedCondition.Downed } => (12f + 2f * wave, Color.White),
                { Condition: WolfmedCondition.KnockedOut } => (4f * MathF.Max(0, wave), Color.White),
                { Condition: WolfmedCondition.Rebooting } => (0f, new Color(0.65f + wave * 0.3f, 0.9f, 1f)),
                { Condition: WolfmedCondition.Offline } or
                { Condition: WolfmedCondition.Dying, Mechanical: true } => (0f, new Color(0.62f, 0.62f, 0.66f)),
                _ => (0f, Color.White),
            };
            if (tilt == 0f && tint == Color.White || !sprite.Visible ||
                HasComp<WolfmedPlayingDeadComponent>(uid) || !_standing.IsDown(uid) || _buckle.IsBuckled(uid))
                continue;

            var rotation = sprite.Rotation + Angle.FromDegrees(tilt);
            var color = sprite.Color * tint;
            _last.Add((uid, sprite.Rotation, rotation, sprite.Color, color));
            if (rotation != sprite.Rotation)
                _sprites.SetRotation((uid, sprite), rotation);
            if (color != sprite.Color)
                _sprites.SetColor((uid, sprite), color);
        }
    }
}
