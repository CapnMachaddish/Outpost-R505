#nullable enable
using Content.IntegrationTests.Pair;
using Content.Server.Mind;
using Robust.Shared.GameObjects;
using Robust.Shared.Network;

namespace Content.IntegrationTests.Tests._WG.RaceCanine;

/// <summary>Puts pretend players in bodies, as a pack is made of players.</summary>
public static class CanineTestPlayers
{
    /// <summary>Gives each body a player of its own. Their pair has to be dirty.</summary>
    public static async Task<NetUserId[]> Play(TestPair pair, params EntityUid[] bodies)
    {
        var sessions = await pair.Server.AddDummySessions(bodies.Length);
        var users = new NetUserId[bodies.Length];
        await pair.Server.WaitPost(() =>
        {
            var minds = pair.Server.System<MindSystem>();
            for (var i = 0; i < bodies.Length; i++)
            {
                users[i] = sessions[i].UserId;
                var mind = minds.CreateMind(users[i]);
                minds.TransferTo(mind, bodies[i], mind: mind.Comp);
            }
        });
        return users;
    }
}
