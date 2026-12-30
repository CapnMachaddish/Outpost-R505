#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Server.Silicons.Borgs;
using Content.Shared._NF.Interaction.Components;
using Content.Shared._NF.Silicons.Borgs;
using Content.Shared._WG.SafetyDepositBox;
using Content.Shared._WG.SafetyDepositBox.Components;
using Content.Shared.Access.Systems;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Storage;
using Content.Shared.Storage.EntitySystems;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.SafetyDepositBox;

/// <summary>A box takes the cyborg modules classed as civilian, with nothing in them but what they came with.</summary>
[TestFixture]
[TestOf(typeof(SafetyDepositAllowListSystem))]
public sealed class SafetyDepositBorgModuleTest
{
    private const string BoxProto = "SafetyDepositBoxSmall";
    private const string Civilian = "safety-deposit-allowed-borg-modules";
    private const string Military = "safety-deposit-refused-borg-modules";
    private const string NewModule = "WGSafetyDepositModuleTestNew";
    private const string NewFactionModule = "WGSafetyDepositModuleTestNewFaction";
    private const string Borg = "BorgChassisEngineer";
    private const string Gripper = "WGBorgModuleGripper";
    private const string BlankCard = "WGBorgIdCard";
    private const string Cell = "PowerCellSmallPrinted";

    // Its hook is a gun to the engine. It pulls, and does no harm.
    private static readonly string[] HarmlessGuns = { "WeaponGrapplingGun" };

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  id: WGSafetyDepositModuleTestNew
  parent: [ BaseBorgModule, BaseProviderBorgModule ]

- type: entity
  id: WGSafetyDepositModuleTestNewFaction
  parent: [ BaseBorgModule, BaseProviderBorgModule, BaseFactionGearTSFT1 ]
";

    /// <summary>
    /// Every cyborg module is in the box prototype's civilian list or in its refused group, and the box goes by that. No
    /// civilian one has a gun.
    /// </summary>
    [Test]
    public async Task EveryModuleIsClassedTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var map = await pair.CreateTestMap();
        var server = pair.Server;
        var entMan = server.EntMan;
        var protos = server.ProtoMan;
        var factory = entMan.ComponentFactory;

        await server.WaitAssertion(() =>
        {
            var storage = entMan.System<SharedStorageSystem>();
            var box = entMan.SpawnAttachedTo(BoxProto, map.GridCoords);
            var list = entMan.GetComponent<SafetyDepositAllowListComponent>(box);
            var civilian = list.Allowances.Single(allowance => allowance.Name.Id == Civilian).Prototypes;
            var military = list.Refused.Single(refusal => refusal.Name.Id == Military).Prototypes;

            Assert.Multiple(() =>
            {
                foreach (var proto in protos.EnumeratePrototypes<EntityPrototype>())
                {
                    if (proto.Abstract || pair.IsTestPrototype(proto) || !proto.TryComp<BorgModuleComponent>(out _, factory))
                        continue;

                    var allowed = civilian.Contains(proto.ID);
                    var refused = protos.EnumerateAllParents<EntityPrototype>(proto.ID, includeSelf: true).Any(parent => military.Contains(parent.id));
                    Assert.That(allowed, Is.Not.EqualTo(refused),
                        $"{proto.ID} has to be in either {Civilian} or {Military} in safety_deposit_box.yml.");

                    var module = entMan.SpawnAttachedTo(proto.ID, map.GridCoords);
                    Assert.That(storage.CanInsert(box, module, out _), Is.EqualTo(allowed), $"The box doesn't go by the class of {proto.ID}.");
                    entMan.DeleteEntity(module);

                    if (!allowed)
                        continue;

                    var items = new List<string>();
                    if (proto.TryComp<ItemBorgModuleComponent>(out var tools, factory))
                        items.AddRange(tools.Items);
                    if (proto.TryComp<DroppableBorgModuleComponent>(out var hands, factory))
                        items.AddRange(hands.Items.Where(hand => !hand.WgEmpty).Select(hand => hand.Id.Id));

                    Assert.That(items.Except(HarmlessGuns).Where(id => protos.Index<EntityPrototype>(id).TryComp<GunComponent>(out _, factory)), Is.Empty,
                        $"{proto.ID} is classed as civilian, but has a gun.");
                }
            });

            entMan.DeleteEntity(box);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A module nobody has classed is refused, also when it is faction gear the box otherwise takes.</summary>
    [TestCase(NewModule)]
    [TestCase(NewFactionModule)]
    public async Task UnclassedModuleStaysOutTest(string proto)
    {
        await using var pair = await PoolManager.GetServerClient();
        var map = await pair.CreateTestMap();
        var server = pair.Server;
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var box = entMan.SpawnAttachedTo(BoxProto, map.GridCoords);
            var module = entMan.SpawnAttachedTo(proto, map.GridCoords);
            Assert.That(entMan.System<SharedStorageSystem>().CanInsert(box, module, out _), Is.False);
            entMan.DeleteEntity(module);
            entMan.DeleteEntity(box);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// A gripper module with something else in a hand is refused whole, and goes in once that is put down. The item it came with
    /// may stay in the hand.
    /// </summary>
    [TestCase("PassengerIDCard", BlankCard)]
    [TestCase("SolarAssemblyFlatpack", Cell)]
    [TestCase("PowerCellHigh", Cell)]
    public async Task StuffedModuleStaysOutTest(string stuffing, string issued)
    {
        await using var pair = await PoolManager.GetServerClient();
        var map = await pair.CreateTestMap();
        var server = pair.Server;
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var storage = entMan.System<SharedStorageSystem>();
            var hands = entMan.System<SharedHandsSystem>();
            var box = entMan.SpawnAttachedTo(BoxProto, map.GridCoords);
            var borg = entMan.SpawnAttachedTo(Borg, map.GridCoords);
            var module = entMan.GetComponent<BorgChassisComponent>(borg).ModuleContainer.ContainedEntities.Single(m => Proto(entMan, m) == Gripper);

            PickUpModule(entMan, borg, module);
            Assert.That(hands.TryDrop(borg, hands.EnumerateHeld(borg).Single(held => Proto(entMan, held) == issued)));
            var item = entMan.SpawnAttachedTo(stuffing, map.GridCoords);
            var interaction = entMan.System<SharedInteractionSystem>();
            foreach (var hand in hands.EnumerateHeld(borg).Where(entMan.HasComponent<HandPlaceholderComponent>).ToArray())
                interaction.RangedInteractDoBefore(borg, hand, item, map.GridCoords, canReach: true);
            Assert.That(hands.IsHolding(borg, item), $"Precondition: the cyborg holds {stuffing}.");

            TakeOutModule(entMan, borg, module);
            Assert.That(storage.CanInsert(box, module, out _), Is.False, $"The box takes a module with {stuffing} in its hand.");

            PickUpModule(entMan, borg, module);
            Assert.That(hands.TryDrop(borg, item));
            TakeOutModule(entMan, borg, module);
            Assert.That(storage.CanInsert(box, module, out _), $"The box refuses the module after {stuffing} was put down.");

            entMan.DeleteEntity(borg);
            entMan.DeleteEntity(box);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The ID card a gripper module came with keeps the module out once it is somebody's.</summary>
    [Test]
    public async Task UsedCardKeepsTheModuleOutTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var map = await pair.CreateTestMap();
        var server = pair.Server;
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var storage = entMan.System<SharedStorageSystem>();
            var box = entMan.SpawnAttachedTo(BoxProto, map.GridCoords);
            var module = entMan.SpawnAttachedTo(Gripper, map.GridCoords);
            Assert.That(storage.CanInsert(box, module, out _), "The box refuses a new gripper module.");

            var stowed = entMan.System<SharedContainerSystem>().GetContainer(module, entMan.GetComponent<DroppableBorgModuleComponent>(module).ContainerId);
            var card = stowed.ContainedEntities.Single(item => Proto(entMan, item) == BlankCard);
            Assert.That(entMan.System<SharedIdCardSystem>().TryChangeFullName(card, "Tester"));
            Assert.That(storage.CanInsert(box, module, out _), Is.False, "The box takes a module with somebody's ID card in it.");

            entMan.DeleteEntity(module);
            entMan.DeleteEntity(box);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>What the box refuses comes out of a bag in a module's hand, and the module and its bag stay.</summary>
    [Test]
    public async Task BagInAModuleIsHeldToTheRulesTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var map = await pair.CreateTestMap();
        var server = pair.Server;
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var containers = entMan.System<SharedContainerSystem>();
            var box = entMan.SpawnAttachedTo(BoxProto, map.GridCoords);
            var module = entMan.SpawnAttachedTo("BorgModuleConstruction", map.GridCoords);
            var stowed = containers.GetContainer(module, entMan.GetComponent<DroppableBorgModuleComponent>(module).ContainerId);
            var bag = stowed.ContainedEntities.Single(entMan.HasComponent<StorageComponent>);
            var board = entMan.SpawnAttachedTo("AlertsComputerCircuitboard", map.GridCoords);
            Assert.That(containers.Insert(board, entMan.GetComponent<StorageComponent>(bag).Container, force: true));
            Assert.That(entMan.System<SharedStorageSystem>().Insert(box, module, out _, playSound: false), "The box refuses the module.");

            var refused = new List<EntityUid>();
            entMan.System<SafetyDepositAllowListSystem>().FindRefused(
                (box, entMan.GetComponent<StorageComponent>(box), entMan.GetComponent<SafetyDepositAllowListComponent>(box)),
                refused, new Dictionary<EntityUid, int>());
            Assert.That(refused, Is.EqualTo(new[] { board }));

            entMan.DeleteEntity(box);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Puts a module in the cyborg if it is out, and selects it.</summary>
    private static void PickUpModule(IEntityManager entMan, EntityUid borg, EntityUid module)
    {
        var borgs = entMan.System<BorgSystem>();
        var chassis = entMan.GetComponent<BorgChassisComponent>(borg);
        if (!chassis.ModuleContainer.ContainedEntities.Contains(module))
            borgs.InsertModule((borg, chassis), module);

        borgs.InstallAllModules(borg);
        borgs.UnselectModule(borg);
        borgs.SelectModule(borg, module);
    }

    private static void TakeOutModule(IEntityManager entMan, EntityUid borg, EntityUid module)
    {
        entMan.System<BorgSystem>().UnselectModule(borg);
        Assert.That(entMan.System<SharedContainerSystem>().TryRemoveFromContainer(module), "The module doesn't come out of the cyborg.");
    }

    private static string? Proto(IEntityManager entMan, EntityUid uid)
    {
        return entMan.GetComponent<MetaDataComponent>(uid).EntityPrototype?.ID;
    }
}
