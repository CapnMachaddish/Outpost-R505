using Content.Shared._Shitmed.Body.Events;
using Content.Shared._WG.Augments;
using Content.Shared.Body.Part;

namespace Content.Server._WG.Augments;

/// <summary>
/// Gives a body its <see cref="WGMagSolesComponent"/> with the first magnetic sole fitted to it, and takes it away with
/// the last, so losing one of two feet changes nothing.
/// </summary>
public sealed partial class WGMagSoleFootSystem : EntitySystem
{
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGMagSoleFootComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<WGMagSoleFootComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<WGMagSoleFootComponent, BodyPartComponentsModifyEvent>(OnPartModify);
    }

    private void OnStartup(Entity<WGMagSoleFootComponent> ent, ref ComponentStartup args)
    {
        if (TryComp<BodyPartComponent>(ent, out var part) && part.Enabled)
            SetBody(ent, part.Body);
    }

    private void OnShutdown(Entity<WGMagSoleFootComponent> ent, ref ComponentShutdown args)
    {
        SetBody(ent, null);
    }

    // Raised on the foot as it joins or leaves a body, and as it is switched on or off.
    private void OnPartModify(Entity<WGMagSoleFootComponent> ent, ref BodyPartComponentsModifyEvent args)
    {
        SetBody(ent, args.Add ? args.Body : null);
    }

    private void SetBody(Entity<WGMagSoleFootComponent> ent, EntityUid? body)
    {
        var old = ent.Comp.Body;
        if (old == body)
            return;

        ent.Comp.Body = body;
        if (old is { } left && !TerminatingOrDeleted(left) && !HasSole(left))
            RemComp<WGMagSolesComponent>(left);

        if (body is { } joined && !TerminatingOrDeleted(joined))
            EnsureComp<WGMagSolesComponent>(joined);
    }

    /// <summary>Whether any working foot of a body has a magnetic sole.</summary>
    private bool HasSole(EntityUid body)
    {
        var query = EntityQueryEnumerator<WGMagSoleFootComponent>();
        while (query.MoveNext(out var foot))
        {
            if (foot.Body == body)
                return true;
        }

        return false;
    }
}
