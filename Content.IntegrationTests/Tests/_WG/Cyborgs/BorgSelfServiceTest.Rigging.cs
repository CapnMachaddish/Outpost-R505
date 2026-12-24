#nullable enable
using System.Linq;
using Content.Server._WG.Tether;
using Content.Server.Silicons.Borgs;
using Content.Server.Stack;
using Content.Shared._NF.Silicons.Borgs;
using Content.Shared._WG.Tether;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Mech.Components;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Stacks;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Systems;

namespace Content.IntegrationTests.Tests._WG.Cyborgs;

/// <summary>Rigging with only gripper hands: harpoon guns, mech gear, rope and anchor eyes.</summary>
public sealed partial class BorgSelfServiceTest
{
    private const string RopeCoil = "WGRopeHempCoil";
    private const string AnchorEye = "WGTetherAnchorEye";
    private const string Installer = "WGTetherInstaller";

    /// <summary>A cyborg loads a harpoon gun from its gripper, but can't pull a harpoon out of what it is stuck in.</summary>
    [Test]
    [TestCase("WGShipHarpoonTurret", "WGShipHarpoon")]
    [TestCase("WGHackHarpoonGun", "WGHackDart")]
    public async Task LoadsHarpoonGunTest(string gunProto, string harpoonProto)
    {
        await using var pair = await PoolManager.GetServerClient();
        var map = await pair.CreateTestMap();
        var server = pair.Server;
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var hands = entMan.System<SharedHandsSystem>();
            var physics = entMan.System<SharedPhysicsSystem>();
            var borg = SpawnBorg(entMan, map);
            var module = Select(entMan, borg, Gripper);
            Assert.That(hands.TryDrop(borg, Held(entMan, borg, Gripped)));

            var harpoon = entMan.SpawnAttachedTo(harpoonProto, map.GridCoords);
            physics.SetBodyType(harpoon, BodyType.Static);
            Grip(entMan, borg, harpoon);
            Assert.That(hands.IsHolding(borg, harpoon), Is.False, "The cyborg pulled out a harpoon that has to be pried loose.");

            physics.SetBodyType(harpoon, BodyType.Dynamic);
            Grip(entMan, borg, harpoon);
            Assert.That(hands.IsHolding(borg, harpoon), "The gripper hand should take a harpoon.");

            var gun = entMan.SpawnAttachedTo(gunProto, map.GridCoords);
            Use(entMan, borg, harpoon, gun);
            Assert.That(entMan.GetComponent<BallisticAmmoProviderComponent>(gun).Entities, Does.Contain(harpoon), "The harpoon did not go in the gun.");
            AssertGripperHands(entMan, borg, module);

            entMan.DeleteEntity(borg);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A cyborg fits two-handed mech equipment to a mech from its gripper.</summary>
    [Test]
    public async Task FitsMechGearTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var map = await pair.CreateTestMap();
        var server = pair.Server;
        var entMan = server.EntMan;
        EntityUid borg = default;
        EntityUid mech = default;
        EntityUid module = default;
        EntityUid gear = default;

        await server.WaitAssertion(() =>
        {
            var hands = entMan.System<SharedHandsSystem>();
            // Beside the cyborg: the two would push each other apart, which ends the fitting.
            mech = entMan.SpawnAttachedTo(Mech, SecondTile(entMan, map));
            borg = SpawnBorg(entMan, map);
            module = Select(entMan, borg, Gripper);
            Assert.That(hands.TryDrop(borg, Held(entMan, borg, Gripped)));

            gear = entMan.SpawnAttachedTo(MechDrill, map.GridCoords);
            Grip(entMan, borg, gear);
            Assert.That(hands.IsHolding(borg, gear), "The gripper hand should take mech equipment.");
            Use(entMan, borg, gear, mech);
        });
        await pair.RunSeconds(7);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<MechComponent>(mech).EquipmentContainer.Contains(gear), "The cyborg did not fit the equipment.");
            AssertGripperHands(entMan, borg, module);
            entMan.DeleteEntity(borg);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// A cyborg ties a rope between two eyes and unties it, with no rope gained or lost. Putting the coil away or down
    /// lets go of the loose end, and using a coil up leaves the hand empty, not gone.
    /// </summary>
    [Test]
    public async Task TiesRopeTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var map = await pair.CreateTestMap();
        var server = pair.Server;
        var entMan = server.EntMan;
        EntityUid borg = default;
        EntityUid module = default;
        EntityUid near = default;
        EntityUid far = default;
        EntityUid coil = default;
        var full = 0;

        await server.WaitAssertion(() =>
        {
            var hands = entMan.System<SharedHandsSystem>();
            near = entMan.SpawnAttachedTo(AnchorEye, map.GridCoords);
            far = entMan.SpawnAttachedTo(AnchorEye, SecondTile(entMan, map));
            borg = SpawnBorg(entMan, map);
            module = Select(entMan, borg, Gripper);
            Assert.That(hands.TryDrop(borg, Held(entMan, borg, Material)));

            coil = entMan.SpawnAttachedTo(RopeCoil, map.GridCoords);
            full = entMan.GetComponent<StackComponent>(coil).Count;
            Grip(entMan, borg, coil);
            Assert.That(hands.IsHolding(borg, coil), "The gripper hand should take a rope coil.");

            Use(entMan, borg, coil, near);
            Assert.That(entMan.HasComponent<RopeCarrierComponent>(borg), "The cyborg did not take the loose end.");
            entMan.System<BorgSystem>().UnselectModule(borg);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            var hands = entMan.System<SharedHandsSystem>();
            Assert.That(entMan.HasComponent<RopeCarrierComponent>(borg), Is.False, "Putting the coil away left a loose end.");
            Assert.That(entMan.EntityQuery<RopeComponent>().Count(), Is.Zero);
            Assert.That(CountRope(entMan), Is.EqualTo(full));

            entMan.System<BorgSystem>().SelectModule(borg, module);
            Use(entMan, borg, coil, near);
            Assert.That(hands.TryDrop(borg, coil));
            Assert.That(entMan.HasComponent<RopeCarrierComponent>(borg), Is.False, "Putting the coil down left a loose end.");
            Grip(entMan, borg, coil);

            Use(entMan, borg, coil, near);
            Use(entMan, borg, coil, far);
            var ropes = entMan.GetComponent<RopeAttachPointComponent>(far).Ropes;
            Assert.That(ropes, Has.Count.EqualTo(1), "The cyborg did not tie the rope off.");
            var rope = entMan.GetEntity(ropes[0]);
            var used = entMan.GetComponent<RopeComponent>(rope).Units;
            Assert.That(CountRope(entMan), Is.EqualTo(full - used));

            entMan.System<RopeSystem>().BreakRope(rope, true, borg);
            Assert.That(CountRope(entMan), Is.EqualTo(full), "Untying gained or lost rope.");
            AssertGripperHands(entMan, borg, module);

            // Exactly enough, so tying it off uses the coil up.
            entMan.System<StackSystem>().SetCount(coil, used);
            Use(entMan, borg, coil, near);
            Use(entMan, borg, coil, far);
            Assert.That(entMan.GetComponent<RopeAttachPointComponent>(far).Ropes, Has.Count.EqualTo(1));
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.EntityExists(coil), Is.False);
            AssertGripperHands(entMan, borg, module);
            entMan.DeleteEntity(borg);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A cyborg loads a tether installer from its other gripper hand and bolts down an anchor eye.</summary>
    [Test]
    public async Task InstallsAnchorEyeTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var map = await pair.CreateTestMap();
        var server = pair.Server;
        var entMan = server.EntMan;
        EntityUid borg = default;
        EntityUid module = default;

        await server.WaitAssertion(() =>
        {
            var hands = entMan.System<SharedHandsSystem>();
            borg = SpawnBorg(entMan, map);
            module = Select(entMan, borg, Gripper);
            Assert.That(hands.TryDrop(borg, Held(entMan, borg, Gripped)));
            var installer = entMan.SpawnAttachedTo(Installer, map.GridCoords);
            Grip(entMan, borg, installer);
            Assert.That(hands.IsHolding(borg, installer), "The gripper hand should take a tether installer.");

            var steel = Held(entMan, borg, Material);
            entMan.System<StackSystem>().SetCount(steel, 5);
            Use(entMan, borg, steel, installer);
            entMan.System<SharedInteractionSystem>().InteractDoAfter(borg, installer, null, SecondTile(entMan, map), canReach: true);
        });
        await pair.RunSeconds(3);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.EntityQuery<RopeAttachPointComponent>().Count(), Is.EqualTo(1), "The cyborg installed no anchor eye.");
            AssertGripperHands(entMan, borg, module);
            entMan.DeleteEntity(borg);
        });

        await pair.CleanReturnAsync();
    }

    private static void Use(IEntityManager entMan, EntityUid user, EntityUid used, EntityUid target)
    {
        var coords = entMan.GetComponent<TransformComponent>(target).Coordinates;
        entMan.System<SharedInteractionSystem>().InteractUsing(user, used, target, coords, checkCanInteract: false, checkCanUse: false);
    }

    /// <summary>Lays a tile beside the test map's own and gives its middle.</summary>
    private static EntityCoordinates SecondTile(IEntityManager entMan, TestMapData map)
    {
        entMan.System<SharedMapSystem>().SetTile(map.Grid.Owner, map.Grid.Comp, new Vector2i(1, 0), map.Tile.Tile);
        return new EntityCoordinates(map.Grid.Owner, 1.5f, 0.5f);
    }

    private static int CountRope(IEntityManager entMan)
    {
        return entMan.EntityQuery<RopeCoilComponent, StackComponent>().Sum(coil => coil.Item2.Count);
    }

    private static void AssertGripperHands(IEntityManager entMan, EntityUid borg, EntityUid module)
    {
        var count = entMan.GetComponent<DroppableBorgModuleComponent>(module).Items.Count;
        Assert.That(GripperHands(entMan, borg), Is.EqualTo(count), "The cyborg lost a gripper hand.");
    }
}
