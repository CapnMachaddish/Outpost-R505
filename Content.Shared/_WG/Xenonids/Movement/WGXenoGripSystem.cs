using Content.Shared.Gravity;

namespace Content.Shared._WG.Xenonids.Movement;

/// <summary>Keeps a gripping xeno weightless only off a grid, as active magboots do.</summary>
public sealed partial class WGXenoGripSystem : EntitySystem
{
    [Dependency] private SharedGravitySystem _gravity = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<WGXenoGripComponent, IsWeightlessEvent>(OnIsWeightless);
        SubscribeLocalEvent<WGXenoGripComponent, ComponentStartup>(OnStartup);
    }

    private void OnStartup(Entity<WGXenoGripComponent> ent, ref ComponentStartup args)
    {
        _gravity.RefreshWeightless(ent.Owner);
    }

    private void OnIsWeightless(Entity<WGXenoGripComponent> ent, ref IsWeightlessEvent args)
    {
        if (args.Handled || !_gravity.EntityOnGravitySupportingGridOrMap(ent.Owner))
            return;

        args.IsWeightless = false;
        args.Handled = true;
    }
}
