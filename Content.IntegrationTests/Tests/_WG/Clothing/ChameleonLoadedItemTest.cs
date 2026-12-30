#nullable enable
using System.IO;
using System.Linq;
using Content.Client.Clothing.UI;
using Content.Server._WG.SafetyDepositBox;
using Content.Server.Clothing.Systems;
using Content.Shared.Clothing.Components;
using Content.Shared.Mind;
using Content.Shared.Players;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.Clothing;

/// <summary>A chameleon item loaded from a save, as out of a safety deposit box, still lists its disguises.</summary>
[TestFixture]
[TestOf(typeof(ChameleonClothingSystem))]
public sealed class ChameleonLoadedItemTest
{
    private const string Mask = "ClothingMaskGasVoiceChameleon";
    private const string Disguise = "ClothingMaskBreath";

    [Test]
    public async Task LoadedMaskListsDisguises()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var ui = server.System<SharedUserInterfaceSystem>();
        var loader = server.System<MapLoaderSystem>();
        var minds = server.System<SharedMindSystem>();
        var session = server.PlayerMan.GetSessionById(pair.Client.Session!.UserId);

        EntityUid player = default;
        EntityUid mask = default;
        await server.WaitAssertion(() =>
        {
            minds.WipeMind(session.ContentData()?.Mind);
            player = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            minds.TransferTo(minds.CreateMind(session.UserId).Owner, player);

            var stored = entMan.SpawnAttachedTo(Mask, map.GridCoords);
            server.System<ChameleonClothingSystem>().SetSelectedPrototype(stored, Disguise);

            using var writer = new StringWriter();
            Assert.That(loader.TrySaveEntity(stored, writer), Is.True);
            entMan.DeleteEntity(stored);

            using var reader = new StringReader(writer.ToString());
            Assert.That(loader.TryLoadEntity(reader, nameof(LoadedMaskListsDisguises), out var loaded, SafetyDepositBoxSystem.StoredItemOptions), Is.True);
            mask = loaded!.Value.Owner;
            Assert.That(entMan.GetComponent<ChameleonClothingComponent>(mask).Default?.Id, Is.EqualTo(Disguise), "The disguise was not saved.");
            server.System<SharedTransformSystem>().SetCoordinates(mask, map.GridCoords);
        });
        await pair.RunTicksSync(10);

        await server.WaitAssertion(() =>
            Assert.That(ui.TryOpenUi(mask, ChameleonUiKey.Key, player), Is.True, "The player should open the window."));
        await pair.RunTicksSync(10);

        await pair.Client.WaitAssertion(() =>
        {
            var menus = pair.Client.ResolveDependency<IUserInterfaceManager>().WindowRoot.Children.OfType<ChameleonMenu>().ToList();
            Assert.That(menus, Has.Count.EqualTo(1), "The client should show one chameleon window.");

            var choices = menus[0].FindControl<GridContainer>("Grid").Children.OfType<Button>().ToList();
            Assert.That(choices, Has.Count.GreaterThan(1), "The window lists no disguises.");
            Assert.That(choices.Count(choice => choice.Pressed), Is.EqualTo(1), "The current disguise is not marked.");
        });

        await server.WaitPost(() =>
        {
            ui.CloseUi(mask, ChameleonUiKey.Key, player);
            minds.WipeMind(session.ContentData()?.Mind);
        });
        await pair.RunTicksSync(5);

        await pair.CleanReturnAsync();
    }
}
