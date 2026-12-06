using Content.Shared._WG.Species;
using Content.Shared.IgnitionSource;

namespace Content.Server._WG.Species;

/// <summary>
/// Switches the server light of a <see cref="WGIgnitionLightComponent"/> on when it ignites and off when it goes out.
/// </summary>
public sealed partial class WGIgnitionLightSystem : EntitySystem
{
    [Dependency] private SharedPointLightSystem _light = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGIgnitionLightComponent, IgnitionEvent>(OnIgnition);
    }

    private void OnIgnition(Entity<WGIgnitionLightComponent> ent, ref IgnitionEvent args)
    {
        if (!_light.TryGetLight(ent, out var light))
            return;

        if (args.Ignite)
            _light.SetRadius(ent, ent.Comp.Radius, light);

        _light.SetEnabled(ent, args.Ignite, light);
    }
}
