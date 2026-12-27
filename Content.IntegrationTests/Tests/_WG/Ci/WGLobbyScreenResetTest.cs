using Content.Client.Lobby;
using Content.Client.Lobby.UI;
using Robust.Client.State;

namespace Content.IntegrationTests.Tests._WG.Ci;

/// <summary>A returned pair hands the next test a lobby on its main view.</summary>
[TestFixture]
public sealed class WGLobbyScreenResetTest
{
    [Test]
    public async Task CharacterSetupDoesNotOutliveTheTest()
    {
        await using (var pair = await PoolManager.GetServerClient(new PoolSettings { InLobby = true }))
        {
            await pair.Client.WaitAssertion(() =>
            {
                var lobby = ((LobbyState) pair.Client.ResolveDependency<IStateManager>().CurrentState).Lobby!;
                lobby.SwitchState(LobbyGui.LobbyGuiState.CharacterSetup);
                Assert.That(lobby.CharacterSetupState.Visible, "The lobby should be on character setup now.");
            });
            await pair.CleanReturnAsync();
        }

        // The pool hands the idle pair back; another pair, had one been free, starts on the main view anyway.
        await using var next = await PoolManager.GetServerClient(new PoolSettings { InLobby = true });
        await next.Client.WaitAssertion(() =>
        {
            var lobby = ((LobbyState) next.Client.ResolveDependency<IStateManager>().CurrentState).Lobby!;
            Assert.That(lobby.CharacterSetupState.Visible, Is.False, "The last test's character setup is still showing.");
        });
        await next.CleanReturnAsync();
    }
}
