using Content.Shared._WG.Synthetics;
using Content.Shared._WG.Wolfmed.Consciousness;

namespace Content.Shared._WG.RaceShadekin.DarkHand;

/// <summary>Keeps someone who leads by the hand at a walk, whatever else makes them fast.</summary>
public sealed partial class WGDarkLeaderSystem : EntitySystem
{
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGDarkLeaderComponent, WolfmedSpeedFloorEvent>(OnSpeed,
            after: new[] { typeof(WolfmedCrawlSystem), typeof(WGServoSurgeSpeedSystem) });
    }

    /// <summary>Running is no faster than walking. This comes after every other modifier, so boots and drugs don't lift it.</summary>
    private void OnSpeed(Entity<WGDarkLeaderComponent> ent, ref WolfmedSpeedFloorEvent args)
    {
        // The speed is worked out once more as the hands part.
        if (ent.Comp.LifeStage <= ComponentLifeStage.Running && args.BaseSprint > 0f)
            args.Sprint = MathF.Min(args.Sprint, args.Walk * args.BaseWalk / args.BaseSprint);
    }
}
