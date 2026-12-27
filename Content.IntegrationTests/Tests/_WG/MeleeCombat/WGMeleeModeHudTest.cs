using Content.Client._WG.MeleeCombat;
using Content.IntegrationTests.Pair;
using Content.Shared._WG.MeleeCombat;
using Content.Shared.CombatMode;
using Content.Shared.Hands.EntitySystems;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.MeleeCombat;

/// <summary>The attack mode panel shows the held weapon's mode in combat mode, and a click on it cycles the mode.</summary>
[TestFixture]
[TestOf(typeof(WGMeleeModeHudSystem))]
public sealed class WGMeleeModeHudTest
{
    [Test]
    public async Task PanelShowsAndCyclesTheHeldWeaponsMode()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var client = pair.Client;
        var map = await pair.CreateTestMap();
        EntityUid body = default, knife = default;

        await server.WaitPost(() =>
        {
            body = server.EntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            server.PlayerMan.SetAttachedEntity(pair.Player!, body);
            knife = server.EntMan.SpawnAttachedTo("CombatKnife", map.GridCoords);
            Assert.That(server.System<SharedHandsSystem>().TryPickup(body, knife, checkActionBlocker: false, animate: false));
        });
        await pair.RunTicksSync(pair.SecondsToTicks(1f));

        var hud = client.System<WGMeleeModeHudSystem>();
        await client.WaitAssertion(() => Assert.That(hud.HudVisible, Is.False, "The panel waits for combat mode."));

        await server.WaitPost(() => server.System<SharedCombatModeSystem>().SetInCombatMode(body, true));
        await pair.RunTicksSync(pair.SecondsToTicks(1f));
        await client.WaitAssertion(() =>
        {
            Assert.That(hud.HudVisible, "The panel shows in combat mode.");
            Assert.That(hud.HudMode, Is.EqualTo("Slash"), "A blade starts on Slash.");
        });

        // What a click on the panel sends.
        await client.WaitPost(() => client.EntMan.RaisePredictiveEvent(new WGCycleMeleeModeEvent()));
        await pair.RunTicksSync(pair.SecondsToTicks(1f));
        await server.WaitAssertion(() => Assert.That(server.System<WGMeleeCombatSystem>().CurrentMode(body, knife).ID,
            Is.EqualTo("WGMeleeModeStab"), "The click cycles the mode on the server."));
        await client.WaitAssertion(() => Assert.That(hud.HudMode, Is.EqualTo("Stab"), "The panel follows the mode."));

        await server.WaitPost(() => server.System<SharedCombatModeSystem>().SetInCombatMode(body, false));
        await pair.RunTicksSync(pair.SecondsToTicks(1f));
        await client.WaitAssertion(() => Assert.That(hud.HudVisible, Is.False, "The panel hides out of combat mode."));

        await pair.CleanReturnAsync();
    }
}
