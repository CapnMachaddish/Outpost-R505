#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Server._CorvaxNext.Silicons.Borgs;
using Content.Server._NF.SectorServices;
using Content.Server.Silicons.Borgs;
using Content.Shared._CorvaxNext.Silicons.Borgs;
using Content.Shared._NF.Interaction.Systems;
using Content.Shared._WG.Cyborgs;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Lock;
using Content.Shared.Mind;
using Content.Shared.Players;
using Content.Shared.Silicons.Borgs;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Silicons.StationAi;
using Content.Shared.Wires;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Cyborgs;

/// <summary>
/// An AI with a cyborg on its ship takes a second one built in the round, picks a type and drops its ID card: there is one
/// card, however the chassis was put together.
/// </summary>
[TestFixture]
[TestOf(typeof(BorgSwitchableTypeSystem))]
public sealed class BuiltBorgCardTest
{
    private const string Gripper = "WGBorgModuleGripper";

    /// <param name="chassisProto">What the construction graph makes, plain or with a faction's chip.</param>
    /// <param name="cellFirst">Whether the power cell goes in before the network device or after the type is picked.</param>
    /// <param name="fitted">Whether a gripper module is in the chassis before the type is picked.</param>
    [Test]
    [TestCase("BorgChassisSelectable", "engineering", true, false)]
    [TestCase("BorgChassisSelectable", "engineering", false, false)]
    [TestCase("BorgChassisSelectable", "engineering", true, true)]
    [TestCase("BorgChassisSelectable", "engineering", false, true)]
    [TestCase("BorgChassisSelectableTSF", "tsfengineer", true, false)]
    [TestCase("BorgChassisSelectablePDV", "pdvengineer", true, false)]
    public async Task DroppedCardIsTheOnlyOne(string chassisProto, string type, bool cellFirst, bool fitted)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var borgs = entMan.System<BorgSystem>();
        var containers = entMan.System<SharedContainerSystem>();
        var hands = entMan.System<SharedHandsSystem>();
        var minds = entMan.System<SharedMindSystem>();
        var remotes = entMan.System<AiRemoteControlSystem>();
        var beside = new EntityCoordinates(map.Grid, 4.5f, 0.5f);
        EntityUid brain = default, built = default, gripper = default, card = default;
        var others = new HashSet<EntityUid>();

        void FitCell()
        {
            Assert.That(containers.Insert(entMan.SpawnAttachedTo("PowerCellHigh", beside), containers.GetContainer(built, "cell_slot"), force: true), Is.True);
        }

        await server.WaitAssertion(() =>
        {
            for (var x = 1; x < 7; x++)
                entMan.System<SharedMapSystem>().SetTile(map.Grid.Owner, map.Grid.Comp, new Vector2i(x, 0), map.Tile.Tile);

            entMan.EnsureComponent<StationSectorServiceHostComponent>(entMan.Spawn());
            var core = entMan.SpawnAttachedTo("PlayerStationAiVessel", new EntityCoordinates(map.Grid, 0.5f, 0.5f));
            Assert.That(entMan.System<SharedStationAiSystem>().TryGetHeld(new Entity<StationAiCoreComponent?>(core, null), out brain), Is.True);
            entMan.SpawnAttachedTo("WGBorgAiShip", new EntityCoordinates(map.Grid, 2.5f, 0.5f));
            minds.WipeMind(pair.Player!.ContentData()?.Mind);
            minds.TransferTo(minds.CreateMind(pair.Player!.UserId).Owner, brain);

            // The ship's own cyborg has a card too.
            others.UnionWith(Cards(entMan));
            Assert.That(others, Has.Count.EqualTo(1));

            built = entMan.SpawnAttachedTo(chassisProto, beside);
            entMan.System<LockSystem>().Unlock(built, null);
            Assert.That(entMan.System<SharedWiresSystem>().TogglePanel(built, entMan.GetComponent<WiresPanelComponent>(built), true), Is.True);
            if (fitted)
                borgs.InsertModule((built, entMan.GetComponent<BorgChassisComponent>(built)), entMan.SpawnAttachedTo(Gripper, beside));

            if (cellFirst)
                FitCell();

            var builder = entMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(map.Grid, 5.5f, 0.5f));
            var device = entMan.SpawnAttachedTo("AiRemoteBrain", beside);
            entMan.System<SharedInteractionSystem>().InteractUsing(builder, device, built, beside, checkCanInteract: false, checkCanUse: false);
            Assert.That(entMan.GetComponent<BorgChassisComponent>(built).BrainEntity, Is.EqualTo(device), "The network device didn't go in.");
        });
        await pair.RunTicksSync(5);

        await server.WaitPost(() => remotes.AiTakeControl(brain, built));
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(pair.Player!.AttachedEntity, Is.EqualTo(built), "The AI didn't take the cyborg.");
            var subtype = server.ProtoMan.EnumeratePrototypes<BorgSubtypePrototype>().First(proto => proto.ParentBorgType.Id == type);
            entMan.EventBus.RaiseLocalEvent(built, new BorgSelectTypeMessage(type, subtype.ID)
            {
                Actor = built,
                UiKey = BorgSwitchableTypeUiKey.SelectBorgType,
            });
            if (!cellFirst)
                FitCell();
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            var modules = entMan.GetComponent<BorgChassisComponent>(built).ModuleContainer.ContainedEntities;
            var grippers = modules.Where(module => entMan.GetComponent<MetaDataComponent>(module).EntityPrototype?.ID == Gripper).ToList();
            Assert.That(grippers, Has.Count.EqualTo(1), "The cyborg has another number of gripper modules.");
            gripper = grippers[0];

            borgs.InstallAllModules(built);
            borgs.UnselectModule(built);
            borgs.SelectModule(built, gripper);
            card = hands.EnumerateHeld(built).Single(entMan.HasComponent<WGBorgIdCardComponent>);
            Assert.That(hands.TryDrop(built, card), Is.True, "The cyborg can't drop its card.");
            AssertOnly("right after it was dropped");
        });
        await pair.RunTicksSync(30);

        await server.WaitAssertion(() =>
        {
            AssertOnly("a second later");
            borgs.UnselectModule(built);
            borgs.SelectModule(built, gripper);
            AssertOnly("after the module was put away and taken out");
            entMan.EventBus.RaiseLocalEvent(built, new ReturnMindIntoAiEvent { Performer = built });
        });
        await pair.RunTicksSync(5);

        await server.WaitPost(() => remotes.AiTakeControl(brain, built));
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            borgs.InstallAllModules(built);
            borgs.UnselectModule(built);
            borgs.SelectModule(built, gripper);
            AssertOnly("after the AI left and came back");
            Assert.That(entMan.System<HandPlaceholderSystem>().WgTryPickup(built, card), Is.True, "The cyborg can't take its card back.");
            AssertOnly("after it was picked up again");
        });

        // A client still attached to a cyborg throws while the pair's cleanup deletes it.
        await server.WaitPost(() => minds.WipeMind(pair.Player!.ContentData()?.Mind));
        await pair.RunTicksSync(5);
        await pair.CleanReturnAsync();
        return;

        void AssertOnly(string when)
        {
            var found = Cards(entMan).Except(others).Select(uid => entMan.ToPrettyString(uid).ToString());
            Assert.That(found, Is.EqualTo(new[] { entMan.ToPrettyString(card).ToString() }), $"The cyborg's cards {when}.");
        }
    }

    /// <summary>Every cyborg ID card there is, in the world, a hand or a module.</summary>
    private static List<EntityUid> Cards(IEntityManager entMan)
    {
        var cards = new List<EntityUid>();
        var query = entMan.AllEntityQueryEnumerator<WGBorgIdCardComponent>();
        while (query.MoveNext(out var uid, out _))
            cards.Add(uid);

        return cards;
    }
}
