using Content.Server.Research.Systems;
using Content.Shared._WG.Prototypes;
using Content.Shared.Research.Components;
using Content.Shared.Research.TechnologyDisk.Components;

namespace Content.Server._WG.Prototypes;

/// <summary>Resolves removed technology and lathe recipe ids on research machines and disks loaded from a save.</summary>
public sealed partial class WGLegacyResearchSystem : EntitySystem
{
    [Dependency] private ResearchSystem _research = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<TechnologyDatabaseComponent, ComponentStartup>(OnDatabaseStartup);
        SubscribeLocalEvent<TechnologyDiskComponent, ComponentStartup>(OnDiskStartup);
    }

    private void OnDatabaseStartup(Entity<TechnologyDatabaseComponent> ent, ref ComponentStartup args)
    {
        _research.WGResolveLegacyIds(ent);
    }

    private void OnDiskStartup(Entity<TechnologyDiskComponent> ent, ref ComponentStartup args)
    {
        if (ent.Comp.Recipes is not { } recipes)
            return;

        for (var i = 0; i < recipes.Count; i++)
        {
            recipes[i] = WGLegacyPrototypeIds.Resolve(WGLegacyPrototypeIds.LatheRecipes, recipes[i].Id);
        }
    }
}
