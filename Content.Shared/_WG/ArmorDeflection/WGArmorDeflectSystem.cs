using Content.Shared._WG.EnergyShield;
using Content.Shared.Damage;
using Content.Shared.Examine;
using Content.Shared.Inventory;
using Content.Shared.Inventory.Events;
using Content.Shared.Popups;
using Content.Shared.Projectiles;
using Content.Shared.Weapons.Reflect;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Network;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Shared._WG.ArmorDeflection;

/// <summary>
/// Ricochets light projectiles off <see cref="WGArmorDeflectComponent"/> armour. The round turns back the way it
/// came within a spread and becomes the wearer's, so it can hit anyone but them.
/// </summary>
public sealed partial class WGArmorDeflectSystem : EntitySystem
{
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private WGEnergyShieldSystem _energyShield = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGArmorDeflectComponent, GotEquippedEvent>(OnEquipped);
        SubscribeLocalEvent<WGArmorDeflectComponent, GotUnequippedEvent>(OnUnequipped);
        SubscribeLocalEvent<WGArmorDeflectComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<WGArmorDeflectComponent, InventoryRelayedEvent<DamageModifyEvent>>(OnDamageModify);
        // After upstream reflection, so a round a reflective item already turned isn't bounced twice.
        SubscribeLocalEvent<WGArmorDeflectWearerComponent, ProjectileReflectAttemptEvent>(OnReflectAttempt,
            after: [typeof(ReflectSystem)]);
    }

    // The wearer marker is networked: a client replaying server state gets it from the server, and adding or removing
    // it there would change the body's components while the engine walks them.
    private void OnEquipped(Entity<WGArmorDeflectComponent> ent, ref GotEquippedEvent args)
    {
        if (_timing.ApplyingState)
            return;

        EnsureComp<WGArmorDeflectWearerComponent>(args.Equipee);
    }

    private void OnUnequipped(Entity<WGArmorDeflectComponent> ent, ref GotUnequippedEvent args)
    {
        if (_timing.ApplyingState)
            return;

        // Another deflecting piece may still be worn.
        if (!TryGetDeflector(args.Equipee, out _, except: ent.Owner))
            RemComp<WGArmorDeflectWearerComponent>(args.Equipee);
    }

    private void OnExamined(Entity<WGArmorDeflectComponent> ent, ref ExaminedEvent args)
    {
        args.PushMarkup(Loc.GetString("wg-armor-deflect-examine", ("threshold", ent.Comp.Threshold.Int())));
        if (ent.Comp.Grazing.Count > 0)
            args.PushMarkup(Loc.GetString("wg-armor-deflect-examine-grazing"));
    }

    /// <summary>
    /// Weakens a round that would have bounced but grazes through; the suit's armour then applies as usual. A gun that adds
    /// damage can make the same round too heavy to bounce, and that one keeps all of it.
    /// </summary>
    private void OnDamageModify(Entity<WGArmorDeflectComponent> ent, ref InventoryRelayedEvent<DamageModifyEvent> args)
    {
        if (args.Args.Tool is { } round && TryComp<ProjectileComponent>(round, out var projectile) &&
            Grazes(ent.Comp, Prototype(round)?.ID) && IsLightRound(ent.Comp, projectile))
            args.Args.Damage *= ent.Comp.GrazingDamage;
    }

    /// <summary>The first worn deflecting piece that would bounce this round, if any.</summary>
    private bool TryGetDeflector(EntityUid wearer, out WGArmorDeflectComponent deflector, EntityUid? except = null,
        Entity<ProjectileComponent>? round = null)
    {
        var slots = _inventory.GetSlotEnumerator(wearer);
        while (slots.NextItem(out var item))
        {
            if (item == except || !TryComp(item, out WGArmorDeflectComponent? found) ||
                round is { } shot && !Bounces(found, shot.Comp, Prototype(shot)?.ID))
                continue;

            deflector = found;
            return true;
        }

        deflector = default!;
        return false;
    }

    private void OnReflectAttempt(Entity<WGArmorDeflectWearerComponent> ent, ref ProjectileReflectAttemptEvent args)
    {
        var round = new Entity<ProjectileComponent>(args.ProjUid, args.Component);
        if (args.Cancelled || !TryGetDeflector(ent.Owner, out var armor, round: round) ||
            !TryComp<PhysicsComponent>(args.ProjUid, out var physics))
            return;

        // A running energy field meets the round before the plate does.
        if (_energyShield.MeetsShot(ent.Owner, args.Component.Shooter, args.ProjUid))
            return;

        var rotation = _random.NextAngle(-armor.Spread / 2, armor.Spread / 2).Opposite();
        var existing = _physics.GetMapLinearVelocity(args.ProjUid, component: physics);
        var relative = existing - _physics.GetMapLinearVelocity(ent.Owner);
        var bounced = rotation.RotateVec(relative);
        _physics.SetLinearVelocity(args.ProjUid, physics.LinearVelocity + (bounced - existing), body: physics);
        var rot = Transform(args.ProjUid).LocalRotation;
        _transform.SetLocalRotation(args.ProjUid, rotation.RotateVec(rot.ToVec()).ToAngle());

        args.Cancelled = true;

        if (!_net.IsServer)
            return;

        _audio.PlayPvs(armor.Sound, ent.Owner);
        _popup.PopupEntity(Loc.GetString("wg-armor-deflect-popup", ("target", ent.Owner)), ent.Owner);
    }

    /// <summary>Whether the plate turns this round: light enough, and not one that grazes through.</summary>
    public static bool Bounces(WGArmorDeflectComponent armor, ProjectileComponent projectile, EntProtoId? id)
    {
        return !Grazes(armor, id) && IsLightRound(armor, projectile);
    }

    private static bool Grazes(WGArmorDeflectComponent armor, EntProtoId? id)
    {
        return id is { } round && armor.Grazing.Contains(round);
    }

    /// <summary>
    /// Whether a round is light enough to bounce. One that pierces armour well never is; soft rounds (hollow points, RIP)
    /// carry negative armour penetration and count for that much less against the plate.
    /// </summary>
    public static bool IsLightRound(WGArmorDeflectComponent armor, ProjectileComponent projectile)
    {
        if (projectile.IgnoreResistances || projectile.ArmorPenetration >= armor.PenetratingArmorPenetration ||
            !projectile.Damage.DamageDict.TryGetValue(armor.DamageType, out var raw) || raw <= 0)
            return false;

        var effective = raw * (1f + MathF.Min(projectile.ArmorPenetration, 0f));
        return effective <= armor.Threshold;
    }
}
