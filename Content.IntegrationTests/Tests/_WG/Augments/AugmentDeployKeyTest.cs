#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Server._WG.Augments;
using Content.Shared._Goobstation.Autosurgeon;
using Content.Shared._WG.Augments;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Emp;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Humanoid;
using Content.Shared.Preferences;
using Content.Shared.Vehicle.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Augments;

/// <summary>The use key deploys the implant on the active hand's side, only while that hand is empty, and is off by default.</summary>
[TestFixture]
[TestOf(typeof(WGAugmentDeployKeySystem))]
public sealed class AugmentDeployKeyTest
{
    [Test]
    public async Task DeploysIntoTheEmptyActiveHand()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = false, Dirty = true });
        var server = pair.Server;
        var entities = server.EntMan;
        var hands = server.System<SharedHandsSystem>();
        var keys = server.System<WGAugmentDeployKeySystem>();
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            Assert.That(WGAugmentCVars.UseKeyDeploys.DefaultValue, Is.False);

            var mob = entities.SpawnAttachedTo("MobHuman", map.GridCoords);
            server.System<SharedHumanoidAppearanceSystem>().LoadProfile(mob, HumanoidCharacterProfile.DefaultWithSpecies("Human")
                .WithAugments(new Dictionary<WGAugmentPlace, WGAugmentChoice>())
                .WithAugmentImplants(new WGAugmentPick[] { "WGAugmentLeftGrapple" }));
            Hand HandAt(HandLocation side) => hands.EnumerateHands(mob).Single(h => h.Location == side);

            hands.TrySetActiveHand(mob, HandAt(HandLocation.Right).Name);
            Assert.That(keys.TryDeploy(mob), Is.False, "The other arm's implant answered.");

            hands.TrySetActiveHand(mob, HandAt(HandLocation.Left).Name);
            var wrench = entities.SpawnAttachedTo("Wrench", map.GridCoords);
            Assert.That(hands.TryPickup(mob, wrench, HandAt(HandLocation.Left).Name, checkActionBlocker: false));
            Assert.That(keys.TryDeploy(mob), Is.False, "It deployed with an item in the hand.");
            Assert.That(HandAt(HandLocation.Left).HeldEntity, Is.EqualTo(wrench));
            Assert.That(hands.TryDrop(mob, wrench, checkActionBlocker: false));

            // The same key sounds a horn.
            entities.EnsureComponent<RiderComponent>(mob);
            Assert.That(keys.TryDeploy(mob), Is.False, "It deployed at the wheel.");
            entities.RemoveComponent<RiderComponent>(mob);

            // Locked by an EMP the implant refuses, so the key is left for the hands system.
            var part = server.System<SharedBodySystem>()
                .GetBodyChildrenOfType(mob, BodyPartType.Hand, symmetry: BodyPartSymmetry.Left).Single().Id;
            server.System<SharedEmpSystem>().DoEmpEffects(part, 0f, System.TimeSpan.FromSeconds(30));
            Assert.That(keys.TryDeploy(mob), Is.False, "A locked implant counted as deployed.");
            Assert.That(HandAt(HandLocation.Left).HeldEntity, Is.Null);
            entities.RemoveComponent<EmpDisabledComponent>(part);

            Assert.That(keys.TryDeploy(mob));
            Assert.That(HandAt(HandLocation.Left).HeldEntity is { } held
                        && entities.GetComponent<MetaDataComponent>(held).EntityPrototype?.ID == "WGAugmentGrapplingGun");

            // A tool arm folds nothing out by itself; its wheel opening takes the key, and an EMP keeps it shut.
            hands.TrySetActiveHand(mob, HandAt(HandLocation.Right).Name);
            Assert.That(server.ProtoMan.Index<EntityPrototype>("WGAutosurgeonRightToolArm")
                .TryComp<AutoSurgeonComponent>(out var surgeon, server.ResolveDependency<IComponentFactory>()));
            Assert.That(server.System<AutoSurgeonSystem>().WgApplyUpgrade(mob, surgeon!));
            Assert.That(keys.TryDeploy(mob), "Opening the wheel didn't count.");
            Assert.That(HandAt(HandLocation.Right).HeldEntity, Is.Null);
            var arm = server.System<SharedBodySystem>()
                .GetBodyChildrenOfType(mob, BodyPartType.Arm, symmetry: BodyPartSymmetry.Right).Single().Id;
            server.System<SharedEmpSystem>().DoEmpEffects(arm, 0f, System.TimeSpan.FromSeconds(30));
            Assert.That(keys.TryDeploy(mob), Is.False, "A locked wheel counted as opened.");
        });
        await pair.CleanReturnAsync();
    }
}
