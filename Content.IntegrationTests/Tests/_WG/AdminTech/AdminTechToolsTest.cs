#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Client._WG.Administration.UI.SpawnOutfit;
using Content.Client._WG.AdminTech;
using Content.Client._WG.Stylesheets;
using Content.Client.Popups;
using Content.IntegrationTests.Tests._WG.AdminObserver;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._WG.AdminTech;
using Content.Server.Mind;
using Content.Server.Wires;
using Content.Shared._WG.AdminObserver;
using Content.Shared._WG.AdminTech;
using Content.Shared._WG.CCVar;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Mind;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;

namespace Content.IntegrationTests.Tests._WG.AdminTech;

/// <summary>The wire legend, Return and the windows of Spawn as Outfit.</summary>
[TestFixture]
[TestOf(typeof(WGReturnSystem))]
public sealed class AdminTechToolsTest
{
    [Test]
    public async Task WireLegendIsForTheHolderOfTheSubspaceMultitool()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var legend = server.System<WGWireLegendSystem>();
        var hands = server.System<SharedHandsSystem>();
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var airlock = entMan.SpawnAtPosition("Airlock", map.GridCoords);
            var wires = (airlock, entMan.GetComponent<WiresComponent>(airlock));
            var technician = entMan.SpawnAtPosition("MobHuman", map.GridCoords);
            var engineer = entMan.SpawnAtPosition("MobHuman", map.GridCoords);
            Assert.That(hands.TryPickupAnyHand(technician, entMan.SpawnAtPosition("WGAdminTechMultitool", map.GridCoords)), "The technician should hold the subspace multitool.");
            Assert.That(hands.TryPickupAnyHand(engineer, entMan.SpawnAtPosition("Multitool", map.GridCoords)), "The engineer should hold a multitool.");

            Assert.That(legend.TryGetLegend(wires, technician, out var entries), "The subspace multitool's holder gets the legend.");
            Assert.Multiple(() =>
            {
                Assert.That(entries, Is.Not.Empty, "An airlock has wires that do something.");
                Assert.That(entries!.TrueForAll(e => e.Name.Length > 0), "Every listed wire says what it does.");
                Assert.That(legend.TryGetLegend(wires, engineer, out _), Is.False, "An ordinary multitool shows nothing.");
            });
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ReturnGoesBackToTheEarlierBodyOrAnObserver()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var returns = server.System<WGReturnSystem>();
        var minds = server.System<MindSystem>();
        var map = await pair.CreateTestMap();
        var session = await AdminKitFixture.Admin(pair);
        var earlier = await AdminKitFixture.Living(pair, map.GridCoords);

        // With a body to go back to.
        EntityUid technician = default;
        await server.WaitAssertion(() =>
        {
            Assert.That(returns.EarlierBody(session), Is.EqualTo(earlier), "The body they are in is the one to go back to.");
            technician = entMan.SpawnAtPosition("MobHuman", map.GridCoords);
            Assert.That(entMan.HasComponent<WGReturnToObserverComponent>(technician), Is.False, "Return is only there once given.");

            minds.ControlMob(session.UserId, technician);
            returns.Grant(technician, earlier);
            var comp = entMan.GetComponent<WGReturnToObserverComponent>(technician);
            Assert.That(entMan.EntityExists(comp.ActionEntity), "Return is an action on the body.");
        });
        await pair.RunTicksSync(5);

        await server.WaitPost(() => returns.Return((technician, entMan.GetComponent<WGReturnToObserverComponent>(technician))));
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(minds.TryGetMind(session, out _, out var mind), "The admin should still have a mind.");
            Assert.Multiple(() =>
            {
                Assert.That(entMan.Deleted(technician), "The spawned body is deleted.");
                Assert.That(mind!.OwnedEntity, Is.EqualTo(earlier), "The mind is back in the earlier body.");
                Assert.That(entMan.HasComponent<WGAdminObserverComponent>(session.AttachedEntity), "The admin is observing.");
                Assert.That(mind.VisitingEntity, Is.EqualTo(session.AttachedEntity), "And can go back to the body, as after aghost.");
            });
        });

        // With none: from an observer that owns the mind.
        await AdminKitFixture.Enter(pair, session, map.GridCoords);
        await server.WaitAssertion(() =>
        {
            Assert.That(returns.EarlierBody(session), Is.Null, "An observer has no body to go back to.");
            technician = entMan.SpawnAtPosition("MobHuman", map.GridCoords);
            minds.ControlMob(session.UserId, technician);
            returns.Grant(technician, null);
        });
        await pair.RunTicksSync(5);

        await server.WaitPost(() => returns.Return((technician, entMan.GetComponent<WGReturnToObserverComponent>(technician))));
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(minds.TryGetMind(session, out _, out var mind), "The admin should still have a mind.");
            Assert.Multiple(() =>
            {
                Assert.That(entMan.Deleted(technician), "The spawned body is deleted.");
                Assert.That(entMan.HasComponent<WGAdminObserverComponent>(session.AttachedEntity), "With no body to go back to, a new observer.");
                Assert.That(mind!.OwnedEntity, Is.EqualTo(session.AttachedEntity), "The observer owns the mind.");
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Return never puts anyone out of the body it goes back to: it waits for that body to be free.</summary>
    [Test]
    public async Task ReturnWaitsWhileSomebodyElseIsInTheEarlierBody()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var entMan = server.EntMan;
        var returns = server.System<WGReturnSystem>();
        var minds = server.System<MindSystem>();
        var map = await WolfmedGameTest.CreateTestMap(pair);
        var session = await AdminKitFixture.Admin(pair);
        var earlier = await AdminKitFixture.Living(pair, map.GridCoords);

        EntityUid technician = default, other = default;
        await server.WaitPost(() =>
        {
            technician = entMan.SpawnAtPosition("MobHuman", map.GridCoords);
            minds.ControlMob(session.UserId, technician);
            returns.Grant(technician, earlier);
            other = minds.CreateMind(null).Owner;
            minds.TransferTo(other, earlier);
        });
        await AdminKitFixture.WaitFor(pair, () => session.AttachedEntity == technician, "The admin never got the technician's body.");

        await server.WaitPost(() => returns.Return((technician, entMan.GetComponent<WGReturnToObserverComponent>(technician))));

        // The popup reaches the client some ticks later, and says why nothing happened.
        var popups = client.System<PopupSystem>();
        var taken = client.ResolveDependency<ILocalizationManager>().GetString("wg-observer-return-taken");
        bool Told() => popups.WorldLabels.Any(label => label.Text == taken);
        for (var tick = 0; tick < 300 && !Told(); tick++)
            await pair.RunTicksSync(1);

        Assert.That(Told(), "The admin should be told that somebody else is in the body.");
        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(entMan.Deleted(technician), Is.False, "The spawned body should stay.");
                Assert.That(session.AttachedEntity, Is.EqualTo(technician), "The admin should stay in the spawned body.");
                Assert.That(entMan.GetComponent<MindComponent>(other).OwnedEntity, Is.EqualTo(earlier), "Whoever is in the earlier body should keep it.");
                Assert.That(entMan.GetComponent<WGReturnToObserverComponent>(technician).PreviousBody, Is.EqualTo(earlier), "Return should still know the earlier body.");
            });
        });

        // Free again: the same action works.
        await server.WaitPost(() =>
        {
            minds.TransferTo(other, null, createGhost: false);
            returns.Return((technician, entMan.GetComponent<WGReturnToObserverComponent>(technician)));
        });
        await AdminKitFixture.WaitFor(pair, () => entMan.Deleted(technician), "The spawned body should go once the earlier one is free.");
        await server.WaitAssertion(() =>
        {
            Assert.That(minds.TryGetMind(session, out _, out var mind), "The admin should still have a mind.");
            Assert.That(mind!.OwnedEntity, Is.EqualTo(earlier), "The mind should be back in the earlier body.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The Return question shows a name with brackets as it is, and the Staff heading has the skin's colour.</summary>
    [Test]
    public async Task TheWindowsShowNamesAndColoursAsTheyAre()
    {
        const string name = "[Staff] Alex";
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        var before = client.CfgMan.GetCVar(WolfgateCVars.UiStyle);

        await client.WaitAssertion(() =>
        {
            var prompt = new WGReturnPromptWindow(name, _ => { });
            var expected = client.ResolveDependency<ILocalizationManager>().GetString("wg-observer-return-prompt-text", ("player", name));
            var texts = Descendants(prompt).OfType<RichTextLabel>().Select(label => label.GetFormattedMessage()?.ToString()).ToList();
            Assert.That(texts, Does.Contain(expected), "The question should show the name as it is written.");
        });

        foreach (var skin in WolfgateSkins.All)
        {
            await client.WaitPost(() => client.CfgMan.SetCVar(WolfgateCVars.UiStyle, skin.Id));
            await client.WaitAssertion(() =>
            {
                var colours = Descendants(new SpawnOutfitMenu(OutfitMenuMode.Pick)).OfType<PanelContainer>()
                    .Select(panel => (panel.PanelOverride as StyleBoxFlat)?.BackgroundColor)
                    .ToList();
                Assert.That(colours, Does.Contain(skin.Staff), $"{skin.Id}: the Staff rows should have the skin's staff colour.");
            });
        }

        await client.WaitPost(() => client.CfgMan.SetCVar(WolfgateCVars.UiStyle, before));
        await pair.CleanReturnAsync();
    }

    private static IEnumerable<Control> Descendants(Control control)
    {
        foreach (var child in control.Children)
        {
            yield return child;
            foreach (var deeper in Descendants(child))
            {
                yield return deeper;
            }
        }
    }
}
