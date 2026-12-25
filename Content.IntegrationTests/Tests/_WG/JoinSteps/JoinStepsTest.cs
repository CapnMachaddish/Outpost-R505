using System.Linq;
using Content.Client._WG.JoinSteps;
using Content.Server._WG.JoinSteps;
using Robust.Client;
using Robust.Shared.Localization;
using Robust.Shared.Network;

namespace Content.IntegrationTests.Tests._WG.JoinSteps;

/// <summary>A join is counted at each step, and a player who leaves is let go by the server.</summary>
[TestFixture]
[TestOf(typeof(JoinStepsManager))]
public sealed class JoinStepsTest
{
    [Test]
    public async Task LeavingAndJoiningAreCounted()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var steps = server.ResolveDependency<JoinStepsManager>();
        var leave = client.ResolveDependency<LeaveManager>();
        var clientNet = client.ResolveDependency<IClientNetManager>();
        var serverNet = server.ResolveDependency<IServerNetManager>();

        var reason = string.Empty;
        EventHandler<NetDisconnectedArgs> onDisconnect = (_, args) => reason = args.Reason;
        await server.WaitPost(() => serverNet.Disconnect += onDisconnect);

        var stopped = Enum.GetValues<JoinStep>().Select(steps.Stopped).ToArray();
        var ownWay = false;
        await client.WaitPost(() => leave.Leave(() => ownWay = true, false));
        await pair.RunTicksSync(10);

        Assert.That(clientNet.IsConnected, Is.False, "the server should have closed the connection");
        Assert.That(ownWay, Is.False, "the client shouldn't have had to leave by itself");
        Assert.That(reason, Is.EqualTo(JoinStepsManager.LeaveReason));
        Assert.That(Enum.GetValues<JoinStep>().Select(steps.Stopped), Is.EqualTo(stopped), "leaving the game is no failed join");

        // The test network has no first contact.
        var counted = new[] { JoinStep.Login, JoinStep.Allowed, JoinStep.Channel, JoinStep.Session, JoinStep.Game };
        var before = counted.Select(steps.Reached).ToArray();
        await client.WaitPost(() => clientNet.ClientConnect(null!, 0, null!));
        await pair.RunTicksSync(20);

        Assert.That(client.ResolveDependency<IBaseClient>().RunLevel, Is.EqualTo(ClientRunLevel.InGame));
        Assert.That(counted.Select(steps.Reached), Is.EqualTo(before.Select(count => count + 1)));

        await server.WaitPost(() => serverNet.Disconnect -= onDisconnect);
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task QuittingWaitsForTheServer()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var client = pair.Client;
        var leave = client.ResolveDependency<LeaveManager>();
        var clientNet = client.ResolveDependency<IClientNetManager>();

        var quits = 0;
        await client.WaitPost(() => leave.Leave(() => quits++, true));
        Assert.That(quits, Is.Zero);

        await pair.RunTicksSync(10);
        Assert.That(quits, Is.EqualTo(1));

        await client.WaitPost(() => leave.Leave(() => quits++, true));
        Assert.That(quits, Is.EqualTo(2), "with no connection there is nothing to wait for");

        await client.WaitPost(() => clientNet.ClientConnect(null!, 0, null!));
        await pair.RunTicksSync(20);
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task EveryStepHasAName()
    {
        await using var pair = await PoolManager.GetServerClient();
        var loc = pair.Server.ResolveDependency<ILocalizationManager>();
        foreach (var step in Enum.GetValues<JoinStep>())
        {
            Assert.That(loc.HasString($"join-steps-{step}"), Is.True, step.ToString());
        }

        await pair.CleanReturnAsync();
    }
}
