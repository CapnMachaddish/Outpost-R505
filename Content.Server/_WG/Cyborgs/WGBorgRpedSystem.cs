using Content.Server._NF.Construction.Components;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Storage;
using Content.Shared.Verbs;
using Robust.Shared.Containers;
using Robust.Shared.Utility;

namespace Content.Server._WG.Cyborgs;

/// <summary>
/// Lets a cyborg empty a part exchanger onto the floor. It has no free hand to take the parts out with.
/// </summary>
public sealed partial class WGBorgRpedSystem : EntitySystem
{
    [Dependency] private SharedContainerSystem _container = default!;

    private static readonly SpriteSpecifier Icon =
        new SpriteSpecifier.Texture(new ResPath("/Textures/Interface/VerbIcons/drop.svg.192dpi.png"));

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<PartExchangerComponent, GetVerbsEvent<AlternativeVerb>>(OnGetVerbs);
    }

    private void OnGetVerbs(Entity<PartExchangerComponent> ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract || !HasComp<BorgChassisComponent>(args.User) ||
            !TryComp<StorageComponent>(ent, out var storage) || storage.Container.ContainedEntities.Count == 0)
            return;

        var floor = Transform(args.User).Coordinates;
        args.Verbs.Add(new AlternativeVerb
        {
            Act = () => _container.EmptyContainer(storage.Container, destination: floor),
            Text = Loc.GetString("dump-verb-name"),
            Icon = Icon,
        });
    }
}
