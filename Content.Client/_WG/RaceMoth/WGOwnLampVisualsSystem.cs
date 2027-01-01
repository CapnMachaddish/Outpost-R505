using Content.Shared._WG.RaceMoth;

namespace Content.Client._WG.RaceMoth;

/// <summary>Colors the light of a lamp that is someone's own, and gives it its old color back when it no longer is.</summary>
public sealed partial class WGOwnLampVisualsSystem : EntitySystem
{
    [Dependency] private SharedPointLightSystem _lights = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGOwnLampComponent, AfterAutoHandleStateEvent>(OnState);
        SubscribeLocalEvent<WGOwnLampComponent, ComponentShutdown>(OnShutdown);
    }

    private void OnState(Entity<WGOwnLampComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        if (!_lights.TryGetLight(ent, out var light))
            return;

        ent.Comp.Original ??= light.Color;
        _lights.SetColor(ent, ent.Comp.Color, light);
    }

    private void OnShutdown(Entity<WGOwnLampComponent> ent, ref ComponentShutdown args)
    {
        if (!TerminatingOrDeleted(ent) && ent.Comp.Original is { } original && _lights.TryGetLight(ent, out var light))
            _lights.SetColor(ent, original, light);
    }
}
