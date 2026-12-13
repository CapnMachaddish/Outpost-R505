using Content.Shared._WG.Moyo;
using Content.Shared.Body.Components;
using Content.Shared.Body.Events;
using Content.Shared.Body.Organ;
using Content.Shared.Body.Systems;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;

namespace Content.Server._WG.Moyo;

/// <summary>
/// Switches a Moyo organ's art between living and inert: alight inside a living body, dead the moment it leaves one or
/// its owner dies, as the deep-core's own description has it. The macrochondria's light goes with it.
/// </summary>
public sealed partial class WGMoyoOrganVisualsSystem : EntitySystem
{
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedBodySystem _body = default!;
    [Dependency] private SharedPointLightSystem _light = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGMoyoLivingOrganComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<WGMoyoLivingOrganComponent, OrganAddedToBodyEvent>(OnAdded);
        SubscribeLocalEvent<WGMoyoLivingOrganComponent, OrganRemovedFromBodyEvent>(OnRemoved);
        // Broadcast: the body is whatever holds the organ, Moyo or not, and the body's own pair is spoken for.
        SubscribeLocalEvent<MobStateChangedEvent>(OnMobStateChanged);
    }

    private void OnMapInit(Entity<WGMoyoLivingOrganComponent> ent, ref MapInitEvent args) =>
        Set(ent, CompOrNull<OrganComponent>(ent)?.Body is { } body && !_mobState.IsDead(body));

    private void OnAdded(Entity<WGMoyoLivingOrganComponent> ent, ref OrganAddedToBodyEvent args) =>
        Set(ent, !_mobState.IsDead(args.Body));

    private void OnRemoved(Entity<WGMoyoLivingOrganComponent> ent, ref OrganRemovedFromBodyEvent args) =>
        Set(ent, false);

    private void OnMobStateChanged(MobStateChangedEvent args)
    {
        if (!TryComp(args.Target, out BodyComponent? body))
            return;

        var alive = args.NewMobState != MobState.Dead;
        foreach (var (organ, _) in _body.GetBodyOrgans(args.Target, body))
        {
            if (HasComp<WGMoyoLivingOrganComponent>(organ))
                Set(organ, alive);
        }
    }

    private void Set(EntityUid organ, bool alive)
    {
        if (TerminatingOrDeleted(organ))
            return;

        _appearance.SetData(organ, WGMoyoOrganVisuals.Alive, alive);
        _light.SetEnabled(organ, alive);
    }
}
