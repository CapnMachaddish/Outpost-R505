using Content.Shared.Alert;
using Content.Shared.Damage;
using Content.Shared.Examine;
using Content.Shared.FixedPoint;
using Content.Shared.IdentityManagement;
using Content.Shared.IdentityManagement.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.RaceChitinid.Moult;

/// <summary>The time after a moult, when blows land harder and needles go in, until the new shell hardens.</summary>
public sealed partial class WGSoftShellSystem : EntitySystem
{
    [Dependency] private AlertsSystem _alerts = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private WGChitinidBodySystem _body = default!;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGSoftShellComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<WGSoftShellComponent, DamageModifyEvent>(OnDamageModify);
        SubscribeLocalEvent<WGSoftShellComponent, ExaminedEvent>(OnExamined);
    }

    /// <summary>Makes a body's shell soft for a while.</summary>
    public void Soften(EntityUid uid, TimeSpan time)
    {
        var now = _timing.CurTime;
        var soft = EnsureComp<WGSoftShellComponent>(uid);
        soft.EndsAt = now + time;
        _alerts.ShowAlert(uid, soft.Alert, cooldown: (now, soft.EndsAt), autoRemove: true);
    }

    private void OnShutdown(Entity<WGSoftShellComponent> ent, ref ComponentShutdown args)
    {
        if (!TerminatingOrDeleted(ent))
            _alerts.ClearAlert(ent, ent.Comp.Alert);
    }

    /// <summary>Undoes what the hard shell just took off a blow, if this body has one, and adds what the soft one costs.</summary>
    private void OnDamageModify(Entity<WGSoftShellComponent> ent, ref DamageModifyEvent args)
    {
        DamageModifierSet? shell = null;
        if (TryComp<DamageableComponent>(ent, out var damageable) && damageable.DamageModifierSetId == ent.Comp.Shell
            && _prototypes.TryIndex(ent.Comp.Shell, out var set))
            shell = DamageSpecifier.PenetrateArmor(set, args.ArmorPenetration);

        var damage = new DamageSpecifier(args.Damage);
        foreach (var type in ent.Comp.Types)
        {
            if (!damage.DamageDict.TryGetValue(type, out var amount) || amount <= FixedPoint2.Zero)
                continue;

            var share = shell != null && shell.Coefficients.TryGetValue(type, out var coefficient) && coefficient > 0f ? coefficient : 1f;
            damage.DamageDict[type] = amount * (ent.Comp.Multiplier / share);
        }

        args.Damage = damage;
    }

    /// <summary>Tells a medic up close that a needle goes in, unless the face is hidden and the race with it.</summary>
    private void OnExamined(Entity<WGSoftShellComponent> ent, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange)
            return;

        var see = new SeeIdentityAttemptEvent();
        RaiseLocalEvent(ent, see);
        if (!see.Cancelled)
            args.PushMarkup(Loc.GetString("wg-chitinid-moult-examine", ("target", Identity.Entity(ent, EntityManager))));
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var soft = EntityQueryEnumerator<WGSoftShellComponent>();
        while (soft.MoveNext(out var uid, out var comp))
        {
            if (_timing.CurTime < comp.EndsAt)
                continue;

            _body.Tell(uid, Loc.GetString("wg-chitinid-moult-hard"));
            RemCompDeferred(uid, comp);
        }
    }
}
