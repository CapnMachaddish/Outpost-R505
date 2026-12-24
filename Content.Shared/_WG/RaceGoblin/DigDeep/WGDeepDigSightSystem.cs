using Content.Shared.Eye.Blinding.Systems;

namespace Content.Shared._WG.RaceGoblin.DigDeep;

/// <summary>Someone with their head in a bin can't see.</summary>
public sealed partial class WGDeepDigSightSystem : EntitySystem
{
    [Dependency] private BlindableSystem _blindable = default!;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGDeepDiggingComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<WGDeepDiggingComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<WGDeepDiggingComponent, CanSeeAttemptEvent>(OnTrySee);
    }

    private void OnStartup(Entity<WGDeepDiggingComponent> ent, ref ComponentStartup args)
    {
        _blindable.UpdateIsBlind(ent.Owner);
    }

    private void OnShutdown(Entity<WGDeepDiggingComponent> ent, ref ComponentShutdown args)
    {
        _blindable.UpdateIsBlind(ent.Owner);
    }

    /// <summary>On the way out the component still counts for a moment, and must not blind any more.</summary>
    private void OnTrySee(Entity<WGDeepDiggingComponent> ent, ref CanSeeAttemptEvent args)
    {
        if (ent.Comp.LifeStage <= ComponentLifeStage.Running)
            args.Cancel();
    }
}
