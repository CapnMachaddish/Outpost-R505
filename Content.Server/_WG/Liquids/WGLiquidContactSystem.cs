using Content.Server.Atmos.EntitySystems;
using Content.Shared._WG.Liquids;
using Content.Shared.Atmos.Components;

namespace Content.Server._WG.Liquids;

/// <summary>Handles contact with liquid terrain without static trigger fixtures.</summary>
public sealed partial class WGLiquidContactSystem : EntitySystem
{
    [Dependency] private WGSeaSpillSystem _sea = default!;
    [Dependency] private FlammableSystem _flammable = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<FlammableComponent, WGLiquidContactEvent>(OnContact);
        InitializeFires();
    }

    private void OnContact(Entity<FlammableComponent> ent, ref WGLiquidContactEvent args)
    {
        if (ent.Comp.OnFire && _sea.Sample(ent, args.Column).Clean)
            _flammable.Extinguish(ent, ent.Comp);
    }
}
