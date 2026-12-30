using Content.Shared._WG.Modsuits.Components;
using Content.Shared._WG.Modsuits.Systems;
using Content.Shared.Gravity;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;

namespace Content.Shared._WG.Modsuits.Modules;

public sealed partial class ModJetpackModuleSystem : EntitySystem
{
    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ModJetpackModuleComponent, ModModuleActivateAttemptEvent>(OnActivateAttempt);
        SubscribeLocalEvent<ModJetpackModuleComponent, ModModuleActivatedEvent>(OnActivated);
        SubscribeLocalEvent<ModJetpackModuleComponent, ModModuleDeactivatedEvent>(OnDeactivated);
    }

    [Dependency] private ModSuitSystem _modSuit = default!;
    [Dependency] private SharedJetpackSystem _jetpack = default!;

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var query = EntityQueryEnumerator<ModJetpackModuleComponent, ModModuleComponent>();
        while (query.MoveNext(out var uid, out _, out var module))
        {
            if (!module.Active)
                continue;

            // As for gas packs, a wearer carried below orbit on a hull never changes parent, so the module is cut here.
            if (HasComp<ActiveJetpackComponent>(uid)
                && !(TryComp<JetpackComponent>(uid, out var jetpack) && _jetpack.WgFlyingInAtmosphere((uid, jetpack))))
                continue;

            if (_modSuit.TryGetModuleSuit(uid, out var suit))
                _modSuit.SetModuleActive(suit, (uid, module), false);
        }
    }
    private void OnActivateAttempt(Entity<ModJetpackModuleComponent> ent, ref ModModuleActivateAttemptEvent args)
    {
        if (args.User is not { } user)
            return;

        if (Transform(user).GridUid is { } grid && HasComp<GravityComponent>(grid))
        {
            args.Cancelled = true;
            args.Reason = "jetpack-no-station";
        }
    }
    private void OnActivated(Entity<ModJetpackModuleComponent> ent, ref ModModuleActivatedEvent args)
    {
        if (args.Wearer is { } wearer && TryComp<JetpackComponent>(ent, out var jetpack))
            _jetpack.SetEnabled(ent, jetpack, true, wearer);
    }
    private void OnDeactivated(Entity<ModJetpackModuleComponent> ent, ref ModModuleDeactivatedEvent args)
    {
        if (TryComp<JetpackComponent>(ent, out var jetpack) && jetpack.JetpackUser is { } user)
            _jetpack.SetEnabled(ent, jetpack, false, user);
    }
}
