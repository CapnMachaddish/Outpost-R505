using System.Linq;
using Content.Client._WG.EnergyShield;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared._Shitmed.Targeting;
using Content.Shared._WG.BodyRig;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.FixedPoint;
using Content.Shared.Humanoid;
using Content.Shared.Inventory;
using Content.Shared.Item.ItemToggle;
using Robust.Client.GameObjects;
using Robust.Shared.GameObjects;
using ClientBodyRigSystem = Content.Client._WG.BodyRig.BodyRigSystem;
using ServerBodyRigSystem = Content.Server._WG.BodyRig.BodyRigSystem;

namespace Content.IntegrationTests.Tests._WG.EnergyShield;

/// <summary>A shot stopped by the field of a custom body ripples on the part it would have struck: here, a tail.</summary>
[TestOf(typeof(WGEnergyShieldSkinSystem))]
public sealed class WGEnergyShieldCustomBodyTest : InteractionTest
{
    protected override string PlayerPrototype => "MobHuman";

    [Test]
    public async Task ARippleLandsOnTheStruckPart()
    {
        var client = CEntMan.System<ClientBodyRigSystem>();
        BodyRigData human = default!;
        await Client.WaitPost(() => human = client.Template("Human", Sex.Male)!);
        Assert.That(human, Is.Not.Null, "The client couldn't read the human art.");

        var rig = human.Clone();
        var tail = rig.Parts[4].Clone();
        tail.Kind = BodyRigKind.Tail;
        tail.Side = BodyRigSide.Middle;
        tail.Name = "tail";
        rig.Parts.Add(tail);
        var tailIndex = rig.Parts.Count - 1;
        Assert.That(BodyRigRules.Validate(rig, BodyRigRules.Limits.Default), Is.Null);

        var hash = ServerBodyRigSystem.Hash(rig);
        await Client.WaitPost(() => client.Remember(hash, rig));

        var emitter = EntityUid.Invalid;
        await Server.WaitAssertion(() =>
        {
            var humanoid = SEntMan.GetComponent<HumanoidAppearanceComponent>(SPlayer);
            humanoid.BodyRig = hash;
            SEntMan.Dirty(SPlayer, humanoid);
            SEntMan.System<ServerBodyRigSystem>().FitLimbs(SPlayer, hash, rig);

            var coords = SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates;
            emitter = SEntMan.SpawnAttachedTo("WGEnergyShieldCivilian", coords);
            Assert.That(SEntMan.System<InventorySystem>().TryEquip(SPlayer, emitter, "neck", silent: true, force: true));
            Assert.That(SEntMan.System<ItemToggleSystem>().TryActivate(emitter, SPlayer, predicted: false));
        });

        // Spin-up.
        await RunTicks(300);

        await Server.WaitAssertion(() =>
        {
            var coords = SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates;
            var shooter = SEntMan.SpawnAttachedTo("MobHuman", coords);
            var aim = SEntMan.GetComponent<TargetingComponent>(shooter);
            aim.Target = TargetBodyPart.Groin;
            aim.Limb = 1;

            var damage = new DamageSpecifier();
            damage.DamageDict["Piercing"] = FixedPoint2.New(10);
            var bullet = SEntMan.SpawnAttachedTo("Bullet45_ACPFMJ", coords);
            SEntMan.System<DamageableSystem>().TryChangeDamage(SPlayer, damage, origin: shooter, tool: bullet,
                targetPart: TargetBodyPart.Groin);
        });
        await RunTicks(12);

        await Client.WaitAssertion(() =>
        {
            Assert.That(client.IsWorn(CPlayer), "The client draws the custom body.");
            var hits = CEntMan.GetComponent<WGEnergyShieldSkinComponent>(CPlayer).Hits;
            Assert.That(hits, Has.Count.EqualTo(1), "The stopped shot ripples the field.");
            Assert.That(hits[0].Limb, Is.EqualTo(tailIndex), "...on the tail it was aimed at, not the human groin.");

            Assert.That(client.TryGetPartPlace(CPlayer, tailIndex, out var centre, out var pixels), "The tail is drawn.");
            Assert.That(pixels, Is.GreaterThan(0));
            var bounds = CEntMan.System<SpriteSystem>().GetLocalBounds((CPlayer, CEntMan.GetComponent<SpriteComponent>(CPlayer)));
            Assert.That(bounds.Contains(centre), $"The tail's place {centre} is off the sprite {bounds}.");
            Assert.That(client.TryGetPartPlace(CPlayer, rig.Parts.Count, out _, out _), Is.False, "A part the body lacks has no place.");
        });
    }
}
