namespace Content.Shared._WG.Wolfden;

/// <summary>Keeps people from building where something asks for respect.</summary>
public sealed partial class WGDenRespectSystem : EntitySystem
{
    [Dependency] private SharedTransformSystem _transform = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGBuildHereAttemptEvent>(OnBuildHere);
    }

    private void OnBuildHere(ref WGBuildHereAttemptEvent args)
    {
        var where = _transform.ToMapCoordinates(args.Where);
        var query = EntityQueryEnumerator<WGDenRespectComponent, TransformComponent>();
        while (query.MoveNext(out var respect, out var xform))
        {
            if (xform.MapID == where.MapId && (_transform.GetWorldPosition(xform) - where.Position).Length() <= respect.Radius)
                args.Refused = Loc.GetString("wg-den-respect");
        }
    }
}
