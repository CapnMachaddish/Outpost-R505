#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Shared._WG.Xenonids.Equipment;
using Content.Shared.ActionBlocker;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Strip.Components;
using Content.Shared.Verbs;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.Xenonids;

/// <summary>Xenonids use what is the hive's, handle bodies, doors and lockers, and are kept off everything else (report 2585).</summary>
[TestFixture]
[TestOf(typeof(WGXenoEquipmentSystem))]
public sealed class XenoEquipmentTest
{
    private static readonly string[] Castes = ["CMXenoQueen", "RMCXenoKing", "CMXenoDrone", "CMXenoLarva", "CMXenoParasite"];

    /// <summary>Things people built: windows, guns, loaders, switches and loose gear.</summary>
    private static readonly string[] Equipment =
    [
        "SMESAdvanced", "APCBasic", "AirAlarm", "SignalTimerItem", "AmmoLoader", "ComputerIFF", "AirCanister", "SignalSwitch",
        "PortableGeneratorPacman", "MedicalScanner", "Autolathe", "WeaponPistolMk58", "ComputerShuttle", "ComputerGunneryConsole",
    ];

    /// <summary>The hive's own, windows included.</summary>
    private static readonly string[] Hive =
    [
        "HiveCoreXeno", "HivePylonXeno", "HiveSensorXeno", "HiveEggMorpherXeno", "HiveCoreXenoConstructionNode", "XenoEgg",
        "XenoTunnel", "XenoResinHole", "XenoFruitLesser", "XenoWeeds", "WallXenoResin", "DoorXenoResin", "CMXenoLarva",
    ];

    /// <summary>Handled, though not operated.</summary>
    private static readonly string[] Handled = ["AirlockGlass", "MobHuman", "MobMouse", "LockerSteel", "Chair", "BorgChassisMedical"];

    [Test]
    public async Task OnlyListedThingsAreUsed()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var map = await pair.CreateTestMap();
        var interaction = server.System<SharedInteractionSystem>();
        var blocker = server.System<ActionBlockerSystem>();
        var verbs = server.System<SharedVerbSystem>();

        await server.WaitAssertion(() =>
        {
            var human = entities.SpawnAttachedTo("MobHuman", map.GridCoords);
            var xenos = Castes.Select(id => entities.SpawnAttachedTo(id, map.GridCoords)).ToArray();
            foreach (var xeno in xenos)
                Assert.That(interaction.WgMayUse(xeno, xeno, operate: true), Is.True, $"{entities.ToPrettyString(xeno)}: its own windows");

            Assert.Multiple(() =>
            {
                foreach (var id in Equipment)
                {
                    var target = entities.SpawnAttachedTo(id, map.GridCoords);
                    Assert.That(interaction.WgMayUse(human, target, operate: true), Is.True, $"human: {id}");
                    foreach (var xeno in xenos)
                    {
                        var name = $"{entities.ToPrettyString(xeno)}: {id}";
                        Assert.That(interaction.WgMayUse(xeno, target), Is.False, name);
                        Assert.That(interaction.InteractHand(xeno, target), Is.False, $"clicked, {name}");
                        Assert.That(interaction.InteractionActivate(xeno, target), Is.False, $"activated, {name}");
                        Assert.That(verbs.GetLocalVerbs(target, xeno, new List<Type> { typeof(ActivationVerb), typeof(AlternativeVerb) }),
                            Is.Empty, $"verbs, {name}");
                    }

                    // Attacks and acid ask the action blocker, which has to keep saying yes.
                    var drone = xenos[Array.IndexOf(Castes, "CMXenoDrone")];
                    Assert.That(blocker.CanInteract(drone, target), Is.True, $"abilities on {id}");
                    Assert.That(blocker.CanAttack(drone, target), Is.True, $"attacks on {id}");
                    entities.DeleteEntity(target);
                }

                foreach (var id in Hive)
                {
                    var target = entities.SpawnAttachedTo(id, map.GridCoords);
                    foreach (var xeno in xenos)
                        Assert.That(interaction.WgMayUse(xeno, target, operate: true), Is.True, $"{entities.ToPrettyString(xeno)}: {id}");
                    entities.DeleteEntity(target);
                }

                foreach (var id in Handled)
                {
                    var target = entities.SpawnAttachedTo(id, map.GridCoords);
                    foreach (var xeno in xenos)
                    {
                        Assert.That(interaction.WgMayUse(xeno, target), Is.True, $"{entities.ToPrettyString(xeno)}: {id}");
                        Assert.That(interaction.WgMayUse(xeno, target, operate: true), Is.False, $"{entities.ToPrettyString(xeno)}: operates {id}");
                    }
                    entities.DeleteEntity(target);
                }
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A window opened some other way than by an activatable UI is refused too, except the hive's and a host's gear.</summary>
    [Test]
    public async Task WindowsAreRefused()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var drone = entities.SpawnAttachedTo("CMXenoDrone", map.GridCoords);
            Assert.That(Refused("AirAlarm", ActivatableWindow.Key), Is.True);
            Assert.That(Refused("BorgChassisMedical", ActivatableWindow.Key), Is.True);
            Assert.That(Refused("HiveSensorXeno", ActivatableWindow.Key), Is.False);
            Assert.That(Refused("MobHuman", StrippingUiKey.Key), Is.False);

            bool Refused(string id, Enum key)
            {
                var target = entities.SpawnAttachedTo(id, map.GridCoords);
                var attempt = new BoundUserInterfaceMessageAttempt(drone, target, key, new OpenBoundInterfaceMessage());
                entities.EventBus.RaiseEvent(EventSource.Local, ref attempt);
                return attempt.Cancelled;
            }
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A xenonid can't put what it holds into a machine; a disposal unit takes it from a human.</summary>
    [Test]
    public async Task DisposalUnitTakesNothingFromXenos()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var map = await pair.CreateTestMap();
        var hands = server.System<SharedHandsSystem>();
        var interaction = server.System<SharedInteractionSystem>();

        await server.WaitAssertion(() =>
        {
            var unit = entities.SpawnAttachedTo("DisposalUnit", map.GridCoords);
            Assert.That(KeepsFruit("MobHuman"), Is.False, "A disposal unit refuses a human's fruit.");
            Assert.That(KeepsFruit("CMXenoDrone"), Is.True, "A drone put its fruit into a disposal unit.");

            bool KeepsFruit(string id)
            {
                var user = entities.SpawnAttachedTo(id, map.GridCoords);
                var fruit = entities.SpawnAttachedTo("XenoFruitLesser", map.GridCoords);
                Assert.That(hands.TryPickupAnyHand(user, fruit, checkActionBlocker: false), Is.True, $"{id} can't hold a fruit.");
                interaction.InteractUsing(user, fruit, unit, map.GridCoords);
                return hands.IsHolding(user, fruit);
            }
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Stands in for any window's key.</summary>
    private enum ActivatableWindow : byte
    {
        Key,
    }
}
