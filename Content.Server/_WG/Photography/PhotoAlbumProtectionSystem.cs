using Content.Server.Atmos.EntitySystems;
using Content.Shared._WG.Photography;
using Content.Shared.Atmos.Components;
using Content.Shared.Damage;
using Robust.Shared.Containers;

namespace Content.Server._WG.Photography;

/// <summary>Keeps photos in an album from taking damage or catching fire, and puts out one slipped in burning.</summary>
public sealed partial class PhotoAlbumProtectionSystem : EntitySystem
{
    [Dependency] private FlammableSystem _flammable = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<PhotoAlbumComponent, EntInsertedIntoContainerMessage>(OnInserted);
        SubscribeLocalEvent<PhotoComponent, BeforeDamageChangedEvent>(OnBeforeDamage);
        SubscribeLocalEvent<PhotoComponent, TryIgniteEvent>(OnTryIgnite);
    }

    private void OnInserted(Entity<PhotoAlbumComponent> ent, ref EntInsertedIntoContainerMessage args)
    {
        if (TryComp<FlammableComponent>(args.Entity, out var flammable) && flammable.OnFire)
            _flammable.Extinguish(args.Entity, flammable);
    }

    private void OnBeforeDamage(Entity<PhotoComponent> ent, ref BeforeDamageChangedEvent args)
    {
        args.Cancelled |= InAlbum(ent);
    }

    private void OnTryIgnite(Entity<PhotoComponent> ent, ref TryIgniteEvent args)
    {
        args.Cancelled |= InAlbum(ent);
    }

    private bool InAlbum(EntityUid photo)
    {
        return HasComp<PhotoAlbumComponent>(Transform(photo).ParentUid);
    }
}
