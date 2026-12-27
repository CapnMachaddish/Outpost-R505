using Content.Shared.Movement.Systems;

namespace Content.Shared._WG.RaceDiona;

/// <summary>A summer body is quicker in the sun, and a winter one is slow.</summary>
public sealed partial class WGSeasonSpeedSystem : EntitySystem
{
    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGSeasonsComponent, RefreshMovementSpeedModifiersEvent>(OnRefreshSpeed);
    }

    private void OnRefreshSpeed(Entity<WGSeasonsComponent> ent, ref RefreshMovementSpeedModifiersEvent args)
    {
        var speed = ent.Comp.Season switch
        {
            WGSeason.Summer when ent.Comp.Sunlit => ent.Comp.SummerSpeed,
            WGSeason.Winter => ent.Comp.WinterSpeed,
            _ => 1f,
        };
        args.ModifySpeed(speed, speed);
    }
}
