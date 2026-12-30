#nullable enable
using System.Linq;
using Content.IntegrationTests.Pair;
using Content.Server._WG.MentorHelp;
using Content.Server._WG.Mentors;
using Content.Server.Administration.Managers;
using Content.Shared._WG.MentorHelp;
using Content.Shared._WG.Mentors;
using Robust.Server.Player;
using Robust.Shared.Audio.Components;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.MentorHelp;

/// <summary>A new question plays the alert sound on a mentor's client, unless they turned the sound off.</summary>
[TestFixture]
[TestOf(typeof(MentorHelpCVars))]
public sealed class MentorHelpSoundTest
{
    private const string Alert = "/Audio/Effects/Cargo/ping.ogg";

    [Test]
    public async Task NewQuestionSounds()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true, InLobby = true });
        var server = pair.Server;
        var client = pair.Client;
        var help = server.System<WGMentorHelpSystem>();
        var mentors = server.System<WGMentorSystem>();
        var admins = server.ResolveDependency<IAdminManager>();
        var cfg = server.ResolveDependency<IConfigurationManager>();

        var me = server.ResolveDependency<IPlayerManager>().Sessions.Single();
        var asker = await MentorHelpTicketTest.FreshDummy(pair, "asker");
        await server.WaitPost(() =>
        {
            cfg.SetCVar(MentorHelpCVars.TicketCooldown, 0);
            // The test client connects locally and is made host; make it a plain mentor.
            admins.DeAdmin(me);
        });
        await MentorHelpTicketTest.Run(pair, () => mentors.GrantAsync(me.UserId, MentorTier.Mentor, null, MentorRows.SourceStaff));
        await MentorHelpTicketTest.WaitFor(pair, () => mentors.IsOnDuty(me.UserId), "The client never went on duty.");
        await pair.RunTicksSync(10);

        var volume = 0f;
        await client.WaitPost(() => client.CfgMan.SetCVar(MentorHelpCVars.Sound, true));
        Assert.That(await SoundsOnQuestion(), Is.EqualTo(1), "A new question should play the alert sound once.");
        Assert.That(volume, Is.LessThanOrEqualTo(-10f), "The ping is a loud file and has to play turned down.");

        await client.WaitPost(() => client.CfgMan.SetCVar(MentorHelpCVars.Sound, false));
        Assert.That(await SoundsOnQuestion(), Is.Zero, "The sound option is off.");

        await client.WaitPost(() => client.CfgMan.SetCVar(MentorHelpCVars.Sound, MentorHelpCVars.Sound.DefaultValue));
        await server.WaitPost(() =>
        {
            cfg.SetCVar(MentorHelpCVars.TicketCooldown, MentorHelpCVars.TicketCooldown.DefaultValue);
            admins.ReAdmin(me);
        });
        await MentorHelpTicketTest.RestoreLoginLocal(pair);
        await pair.CleanReturnAsync();
        return;

        // Asks and ends a question, and returns how many alert sounds the client started for it.
        async Task<int> SoundsOnQuestion()
        {
            await client.WaitPost(() =>
            {
                foreach (var (uid, _) in Alerts(pair))
                {
                    client.EntMan.DeleteEntity(uid);
                }
            });
            await server.WaitPost(() =>
                Assert.That(help.Open(asker, "How do I dock?", null, false), Is.EqualTo(MentorHelpOpenResult.Opened)));
            await pair.RunTicksSync(5);

            var count = 0;
            await client.WaitPost(() =>
            {
                var alerts = Alerts(pair);
                count = alerts.Length;
                foreach (var (_, audio) in alerts)
                {
                    volume = audio.Params.Volume;
                }
            });
            await server.WaitPost(() => help.End(asker));
            await pair.RunTicksSync(5);
            return count;
        }
    }

    private static (EntityUid Uid, AudioComponent Audio)[] Alerts(TestPair pair)
    {
        return pair.Client.EntMan.AllEntities<AudioComponent>()
            .Where(e => e.Comp.FileName == Alert)
            .Select(e => (e.Owner, e.Comp))
            .ToArray();
    }
}
