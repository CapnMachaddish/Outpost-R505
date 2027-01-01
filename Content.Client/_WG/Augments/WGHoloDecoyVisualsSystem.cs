using Content.Client._WG.BodyRig;
using Content.Shared._WG.Augments;
using Robust.Client.GameObjects;

namespace Content.Client._WG.Augments;

/// <summary>Dresses a holo projector's copy in its source's sprite, once the source is known to the client.</summary>
public sealed partial class WGHoloDecoyVisualsSystem : EntitySystem
{
    [Dependency] private BodyRigSystem _bodies = default!;
    [Dependency] private SpriteSystem _sprite = default!;

    /// <summary>Copies of those who wear a custom body: how they were drawn in every facing, and the one each copy shows.</summary>
    private readonly Dictionary<EntityUid, (BodyRigStill Still, int Facing)> _stills = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGHoloDecoyComponent, ComponentShutdown>((uid, _, _) => _stills.Remove(uid));
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        var query = EntityQueryEnumerator<WGHoloDecoyComponent, SpriteComponent>();
        while (query.MoveNext(out var uid, out var decoy, out var sprite))
        {
            if (_stills.TryGetValue(uid, out var still))
            {
                var facing = still.Facing;
                _bodies.ShowStill((uid, sprite), still.Still, ref facing);
                _stills[uid] = (still.Still, facing);
            }

            if (decoy.Copied || decoy.Source is not { } sourceUid || !TryComp<SpriteComponent>(sourceUid, out var source))
                continue;

            _sprite.CopySprite((sourceUid, source), (uid, sprite));
            // The source's hover outline comes along as a post-shader with no prototype.
            _sprite.ClearPostShaders(sprite);
            _sprite.SetVisible((uid, sprite), true);
            decoy.Copied = true;
            if (_bodies.StillOf((sourceUid, source)) is { } drawn)
                _stills[uid] = (drawn, -1);
        }
    }
}
