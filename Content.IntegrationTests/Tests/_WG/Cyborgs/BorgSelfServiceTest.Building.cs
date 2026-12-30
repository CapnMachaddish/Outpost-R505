#nullable enable
using System.Linq;
using Content.Shared._CorvaxNext.Silicons.Borgs.Components;
using Content.Shared._WG.Cyborgs;
using Content.Shared.Construction.Components;
using Content.Shared.Flash.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Lock;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Wires;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Cyborgs;

/// <summary>A cyborg building another one, and what an AI may not do of that.</summary>
public sealed partial class BorgSelfServiceTest
{
    private const string Cables = "BorgModuleCable";
    private const string Endoskeleton = "CyborgEndoskeleton";
    private const string BlankChassis = "BorgChassisSelectable";
    private const string Brain = "PositronicBrain";
    private const string NetworkDevice = "AiRemoteBrain";

    private static readonly string[] Limbs =
        { "LeftArmBorg", "RightArmBorg", "LeftLegBorg", "RightLegBorg", "LightHeadBorg", "TorsoBorg" };

    /// <summary>
    /// A cyborg unlocks and opens another's chassis, fits a cell, a module and a brain or an AI's network device, and closes
    /// and locks it again.
    /// </summary>
    [TestCase(Brain)]
    [TestCase("MMI")]
    [TestCase(NetworkDevice)]
    public async Task FinishesChassisTest(string brain)
    {
        await using var pair = await PoolManager.GetServerClient();
        var map = await pair.CreateTestMap();
        var server = pair.Server;
        var entMan = server.EntMan;
        var containers = entMan.System<SharedContainerSystem>();
        var hands = entMan.System<SharedHandsSystem>();
        var locks = entMan.System<LockSystem>();
        EntityUid borg = default, built = default;

        await server.WaitAssertion(() =>
        {
            (borg, built) = SpawnSideBySide(entMan, map, Borg);
            Assert.That(locks.TryUnlock(built, borg), "The cyborg can't unlock the chassis.");
            Select(entMan, borg, Tool);
            UseHeld(entMan, borg, Held(entMan, borg, "Screwdriver"), built);
        });
        await pair.RunSeconds(4);

        await server.WaitAssertion(() =>
        {
            var chassis = entMan.GetComponent<BorgChassisComponent>(built);
            Assert.That(entMan.GetComponent<WiresPanelComponent>(built).Open, "The cyborg can't open the panel.");

            Select(entMan, borg, Gripper);
            Assert.That(hands.TryDrop(borg, Held(entMan, borg, Gripped)));
            foreach (var proto in new[] { NewCell, Spare })
            {
                var part = entMan.SpawnAttachedTo(proto, map.GridCoords);
                Grip(entMan, borg, part);
                UseHeld(entMan, borg, part, built);
                Assert.That(containers.TryGetContainingContainer((part, null, null), out var slot) && slot.Owner == built, $"The cyborg can't fit {proto}.");
            }

            var module = Select(entMan, borg, Construction);
            var mind = entMan.SpawnAttachedTo(brain, map.GridCoords);
            Grip(entMan, borg, mind);
            UseHeld(entMan, borg, mind, built);
            Assert.That(chassis.BrainEntity, Is.EqualTo(mind), $"The cyborg can't fit {brain}.");
            Assert.That(entMan.GetComponent<BorgChassisComponent>(borg).SelectedModule, Is.EqualTo(module), $"Fitting {brain} shut the builder down.");
            Assert.That(entMan.HasComponent<AiRemoteControllerComponent>(built), Is.EqualTo(brain == NetworkDevice));

            Select(entMan, borg, Tool);
            UseHeld(entMan, borg, Held(entMan, borg, "Screwdriver"), built);
        });
        await pair.RunSeconds(4);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<WiresPanelComponent>(built).Open, Is.False, "The cyborg can't close the panel.");
            Assert.That(locks.TryLock(built, borg), "The cyborg can't lock the chassis.");
            Assert.That(entMan.GetComponent<LockComponent>(built).Locked);
            entMan.DeleteEntity(built);
            entMan.DeleteEntity(borg);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Once a cyborg runs on an AI's network device it can't fit another it already holds, or pick one up. It still fits a brain.
    /// </summary>
    [Test]
    public async Task AiCannotBuildItselfBodiesTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var map = await pair.CreateTestMap();
        var server = pair.Server;
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var hands = entMan.System<SharedHandsSystem>();
            var (borg, built) = SpawnSideBySide(entMan, map, Borg);
            entMan.System<LockSystem>().Unlock(built, null);
            Assert.That(entMan.System<SharedWiresSystem>().TogglePanel(built, entMan.GetComponent<WiresPanelComponent>(built), true));

            var module = Select(entMan, borg, Construction);
            var device = entMan.SpawnAttachedTo(NetworkDevice, map.GridCoords);
            Grip(entMan, borg, device);
            Assert.That(hands.IsHolding(borg, device), "A cyborg with a mind of its own can't take a network device.");

            var body = entMan.GetComponent<BorgChassisComponent>(borg).BrainContainer;
            Assert.That(entMan.System<SharedContainerSystem>().Insert(entMan.SpawnAttachedTo(NetworkDevice, map.GridCoords), body));
            Assert.That(entMan.System<WGAiChipSystem>().IsAiDriven(borg));

            var chassis = entMan.GetComponent<BorgChassisComponent>(built);
            UseHeld(entMan, borg, device, built);
            Assert.That(chassis.BrainEntity, Is.Null, "An AI fitted a network device.");
            Assert.That(hands.TryDrop(borg, device), "The AI can't put the network device down.");
            Assert.That(entMan.GetComponent<BorgChassisComponent>(borg).SelectedModule, Is.EqualTo(module), "Putting the network device down shut the cyborg down.");
            Grip(entMan, borg, device);
            Assert.That(hands.IsHolding(borg, device), Is.False, "An AI picked up a network device.");

            var mind = entMan.SpawnAttachedTo(Brain, map.GridCoords);
            Grip(entMan, borg, mind);
            UseHeld(entMan, borg, mind, built);
            Assert.That(chassis.BrainEntity, Is.EqualTo(mind), "An AI can't fit a brain.");

            entMan.DeleteEntity(built);
            entMan.DeleteEntity(borg);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A cyborg builds a chassis from an endoskeleton with its own modules, and can't set off the flashes it fits.</summary>
    [Test]
    public async Task BuildsChassisTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var map = await pair.CreateTestMap();
        var server = pair.Server;
        var entMan = server.EntMan;
        var containers = entMan.System<SharedContainerSystem>();
        EntityUid borg = default, frame = default;

        await server.WaitAssertion(() =>
        {
            (borg, frame) = SpawnSideBySide(entMan, map, Endoskeleton);
            Select(entMan, borg, Construction);
            foreach (var proto in Limbs)
            {
                var limb = entMan.SpawnAttachedTo(proto, map.GridCoords);
                Grip(entMan, borg, limb);
                UseHeld(entMan, borg, limb, frame);
                Assert.That(entMan.GetComponent<PartAssemblyComponent>(frame).PartsContainer.Contains(limb), $"The cyborg can't fit {proto}.");
            }
        });
        await pair.RunSeconds(1);

        await server.WaitAssertion(() =>
        {
            Select(entMan, borg, Cables);
            UseHeld(entMan, borg, Held(entMan, borg, "CableApcStackLingering10"), frame);
        });
        await pair.RunSeconds(3);

        await server.WaitAssertion(() => Select(entMan, borg, Construction));
        for (var i = 0; i < 2; i++)
        {
            EntityUid flash = default;
            await server.WaitAssertion(() =>
            {
                flash = entMan.SpawnAttachedTo("Flash", map.GridCoords);
                Grip(entMan, borg, flash);
                Assert.That(entMan.System<SharedHandsSystem>().IsHolding(borg, flash), "The cyborg can't hold a flash.");
                entMan.System<SharedInteractionSystem>().UseInHandInteraction(borg, flash);
                Assert.That(entMan.HasComponent<ActiveFlashComponent>(flash), Is.False, "The cyborg set off a flash.");
                UseHeld(entMan, borg, flash, frame);
            });
            await pair.RunSeconds(1);
            await server.WaitAssertion(() =>
                Assert.That(containers.TryGetContainingContainer((flash, null, null), out var parts) && parts.Owner == frame, "The cyborg can't fit a flash."));
        }

        await server.WaitAssertion(() =>
        {
            Select(entMan, borg, Tool);
            UseHeld(entMan, borg, Held(entMan, borg, "Screwdriver"), frame);
        });
        await pair.RunSeconds(3);

        await server.WaitAssertion(() =>
        {
            var found = false;
            var query = entMan.AllEntityQueryEnumerator<BorgChassisComponent, TransformComponent>();
            while (query.MoveNext(out var uid, out _, out var xform))
                found |= Proto(entMan, uid) == BlankChassis && xform.GridUid == map.Grid.Owner;

            Assert.That(found, "The endoskeleton didn't become a cyborg chassis.");
            entMan.DeleteEntity(borg);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A powered cyborg next to something it works on, on tiles of their own so that they don't push each other about.</summary>
    private static (EntityUid Borg, EntityUid Target) SpawnSideBySide(IEntityManager entMan, TestMapData map, string target)
    {
        entMan.System<SharedMapSystem>().SetTile(map.Grid.Owner, map.Grid.Comp, new Vector2i(1, 0), map.Tile.Tile);
        var borg = SpawnBorg(entMan, map);
        entMan.System<SharedTransformSystem>().SetCoordinates(borg, new EntityCoordinates(map.Grid.Owner, 0.5f, 0.5f));
        return (borg, entMan.SpawnAttachedTo(target, new EntityCoordinates(map.Grid.Owner, 1.5f, 0.5f)));
    }

    /// <summary>Clicks a target with an item the cyborg holds, from the hand that holds it.</summary>
    private static void UseHeld(IEntityManager entMan, EntityUid borg, EntityUid item, EntityUid target)
    {
        var hands = entMan.System<SharedHandsSystem>();
        Assert.That(hands.IsHolding(borg, item, out var hand), $"The cyborg doesn't hold {Proto(entMan, item)}.");
        hands.TrySetActiveHand(borg, hand!.Name);
        Use(entMan, borg, item, target);
    }
}
