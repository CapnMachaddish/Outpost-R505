#nullable enable
using Content.IntegrationTests.Pair;
using Content.IntegrationTests.Tests._WG.MentorHelp;
using Content.Server._WG.MentorHelp;
using Content.Server._WG.MentorObserve;
using Content.Server.Administration.Managers;
using Content.Server.Ghost;
using Content.Shared._WG.MentorCritters;
using Content.Shared._WG.MentorObserve;
using Content.Shared._WG.Mentors;
using Content.Shared.Administration;
using Content.Shared.Follower;
using Content.Shared.Follower.Components;
using Content.Shared.Ghost;
using Content.Shared.Mind;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Player;

namespace Content.IntegrationTests.Tests._WG.MentorObserve;

/// <summary>
/// The edges of a visit: the body, the observer or the mind going another way, the question leaving the mentor, the
/// asker's body changing, the time limit, ghosts watching and joining, Staff going at once, and who may answer.
/// </summary>
[TestFixture]
[TestOf(typeof(WGMentorVisitSystem))]
public sealed class MentorVisitEdgeTest
{
    private const string Mouse = "WGMentorCritterMouse";

    private static WGMentorVisitRequestEvent Request(int ticket, MentorVisitKind kind = MentorVisitKind.Watch, bool force = false)
    {
        return new WGMentorVisitRequestEvent
        {
            TicketId = ticket,
            Kind = kind,
            Critter = kind == MentorVisitKind.Critter ? Mouse : null,
            Force = force,
        };
    }

    /// <summary>The mentor asks, the asker allows, and the visit starts; returns what the mentor is attached to.</summary>
    private static async Task<EntityUid> Visit(TestPair pair, ICommonSession mentor, ICommonSession asker, int ticket,
        MentorVisitKind kind = MentorVisitKind.Watch)
    {
        var visits = pair.Server.System<WGMentorVisitSystem>();
        EntityUid vessel = default;
        await pair.Server.WaitAssertion(() =>
        {
            Assert.That(visits.RequestVisit(mentor, Request(ticket, kind)), Is.Null);
            visits.AnswerVisit(asker, ticket, true);
            Assert.That(visits.VisitOf(mentor.UserId)?.Kind, Is.EqualTo(kind));
            vessel = mentor.AttachedEntity!.Value;
        });

        return vessel;
    }

    private static async Task Finish(TestPair pair, ICommonSession asker)
    {
        await pair.Server.WaitPost(() => pair.Server.System<WGMentorHelpSystem>().End(asker));
        await MentorHelpTicketTest.RestoreLoginLocal(pair);
        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// The body deleted while away: the visit ends first and the mind is taken out of the observer, so the mind system
    /// handles the body as any player's. In a round that makes a ghost; the test's dummy ticker sits in the pre-round
    /// lobby, where the mind system makes none, so this checks that the mind isn't left in or owning the observer.
    /// </summary>
    [Test]
    public async Task BodyDeletedWhileAwayFreesTheMind()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entities = server.EntMan;
        var visits = server.System<WGMentorVisitSystem>();
        var minds = server.System<SharedMindSystem>();
        var (mentor, body, asker, _, ticket) = await MentorObserveTest.Setup(pair, MentorTier.Mentor);
        var observer = await Visit(pair, mentor, asker, ticket);

        await server.WaitPost(() => entities.DeleteEntity(body));
        await pair.RunTicksSync(5);
        await server.WaitAssertion(() =>
        {
            Assert.That(minds.TryGetMind(mentor, out _, out var mind));
            Assert.Multiple(() =>
            {
                Assert.That(visits.VisitOf(mentor.UserId), Is.Null);
                Assert.That(mentor.AttachedEntity, Is.Not.EqualTo(observer), "Not left in the observer.");
                Assert.That(mentor.AttachedEntity == null || entities.HasComponent<GhostComponent>(mentor.AttachedEntity),
                    "Either a ghost or, with no round to ghost into, nothing.");
                Assert.That(mind!.VisitingEntity, Is.Null);
                Assert.That(mind.OwnedEntity, Is.Not.EqualTo(observer), "The observer never becomes the mind's body.");
                Assert.That(entities.Deleted(observer) || entities.IsQueuedForDeletion(observer));
            });
        });

        await Finish(pair, asker);
    }

    [Test]
    public async Task ObserverDeletedReturnsToTheBody()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entities = server.EntMan;
        var visits = server.System<WGMentorVisitSystem>();
        var (mentor, body, asker, _, ticket) = await MentorObserveTest.Setup(pair, MentorTier.Mentor);
        var observer = await Visit(pair, mentor, asker, ticket);

        await server.WaitPost(() => entities.DeleteEntity(observer));
        await pair.RunTicksSync(5);
        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(visits.VisitOf(mentor.UserId), Is.Null);
                Assert.That(mentor.AttachedEntity, Is.EqualTo(body));
                Assert.That(entities.HasComponent<WGMentorAwayComponent>(body), Is.False);
            });
        });

        await Finish(pair, asker);
    }

    [Test]
    public async Task MindLeavingTheObserverEndsTheVisit()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entities = server.EntMan;
        var visits = server.System<WGMentorVisitSystem>();
        var minds = server.System<SharedMindSystem>();
        var (mentor, body, asker, _, ticket) = await MentorObserveTest.Setup(pair, MentorTier.Mentor);
        var observer = await Visit(pair, mentor, asker, ticket);

        // As the ghost command does first: the mind goes back without the visit system asking.
        await server.WaitPost(() =>
        {
            Assert.That(minds.TryGetMind(mentor, out var mindId, out var mind));
            minds.UnVisit(mindId, mind);
        });
        await pair.RunTicksSync(5);
        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(visits.VisitOf(mentor.UserId), Is.Null, "The visit ends with the mind out of the observer.");
                Assert.That(visits.IsVisited(asker.UserId), Is.False);
                Assert.That(entities.HasComponent<WGMentorAwayComponent>(body), Is.False);
                Assert.That(entities.Deleted(observer) || entities.IsQueuedForDeletion(observer));
            });
        });

        await Finish(pair, asker);
    }

    [Test]
    public async Task LosingTheQuestionEndsTheVisitAndTheRequest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var visits = server.System<WGMentorVisitSystem>();
        var help = server.System<WGMentorHelpSystem>();
        var (mentor, body, asker, _, ticket) = await MentorObserveTest.Setup(pair, MentorTier.Mentor);

        // A request waiting on the asker goes when the question leaves the mentor.
        await server.WaitAssertion(() =>
        {
            Assert.That(visits.RequestVisit(mentor, Request(ticket)), Is.Null);
            Assert.That(visits.IsPending(ticket));
            Assert.That(help.Unclaim(mentor, ticket));
        });
        await MentorHelpTicketTest.WaitFor(pair, () => !visits.IsPending(ticket), "Unclaiming didn't drop the waiting request.");

        // So does a visit under way.
        await server.WaitPost(() => Assert.That(help.Claim(mentor, ticket)));
        await Visit(pair, mentor, asker, ticket);
        await server.WaitPost(() => Assert.That(help.Unclaim(mentor, ticket)));
        await MentorHelpTicketTest.WaitFor(pair, () => visits.VisitOf(mentor.UserId) == null, "Unclaiming didn't end the visit.");
        await server.WaitAssertion(() => Assert.That(mentor.AttachedEntity, Is.EqualTo(body)));

        await Finish(pair, asker);
    }

    [Test]
    public async Task OnlyTheAskerAnswersAndNotNowHoldsOff()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var visits = server.System<WGMentorVisitSystem>();
        var (mentor, _, asker, _, ticket) = await MentorObserveTest.Setup(pair, MentorTier.Mentor);
        var stranger = await MentorHelpTicketTest.FreshDummy(pair, "stranger");

        await server.WaitAssertion(() =>
        {
            Assert.That(visits.RequestVisit(mentor, Request(ticket)), Is.Null);

            visits.AnswerVisit(stranger, ticket, true);
            Assert.That(visits.VisitOf(mentor.UserId), Is.Null, "Someone else's Allow starts nothing.");
            Assert.That(visits.IsPending(ticket), "Nor does it cancel the request.");

            visits.AnswerVisit(asker, ticket, false);
            Assert.That(visits.IsPending(ticket), Is.False);
            Assert.That(visits.RequestVisit(mentor, Request(ticket)), Is.Not.Null, "No asking again right after Not now.");
        });

        await Finish(pair, asker);
    }

    [Test]
    public async Task ForceFromANonStaffMentorOnlyAsks()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var visits = server.System<WGMentorVisitSystem>();
        var (mentor, _, asker, _, ticket) = await MentorObserveTest.Setup(pair, MentorTier.Senior);

        await server.WaitAssertion(() =>
        {
            Assert.That(visits.RequestVisit(mentor, Request(ticket, force: true)), Is.Null);
            Assert.That(visits.VisitOf(mentor.UserId), Is.Null, "A mentor's Force is an ordinary request.");
            Assert.That(visits.IsPending(ticket));
        });

        await Finish(pair, asker);
    }

    [Test]
    public async Task StaffGoAtOnceAndReplaceARequest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entities = server.EntMan;
        var visits = server.System<WGMentorVisitSystem>();
        var admins = server.ResolveDependency<IAdminManager>();
        var (mentor, _, asker, _, ticket) = await MentorObserveTest.Setup(pair, MentorTier.Mentor);

        var map = await MentorObserveTest.BreathableMap(pair);
        var (staff, staffBody) = await MentorObserveTest.Embodied(pair, "staff", map);
        await server.WaitPost(() => admins.PromoteHost(staff));
        await MentorHelpTicketTest.WaitFor(pair, () => admins.HasAdminFlag(staff, AdminFlags.Adminhelp), "Staff never got Adminhelp.");

        await server.WaitAssertion(() =>
        {
            Assert.That(visits.RequestVisit(mentor, Request(ticket)), Is.Null);
            Assert.That(visits.IsPending(ticket));

            Assert.That(visits.RequestVisit(staff, Request(ticket, force: true)), Is.Null);
            Assert.Multiple(() =>
            {
                Assert.That(visits.VisitOf(staff.UserId)?.Kind, Is.EqualTo(MentorVisitKind.Watch), "Staff go without the asker's answer.");
                Assert.That(visits.IsPending(ticket), Is.False, "The mentor's request is replaced.");
                Assert.That(visits.VisitOf(mentor.UserId), Is.Null);
                Assert.That(entities.HasComponent<WGMentorObserverComponent>(staff.AttachedEntity));
                Assert.That(visits.IsVisited(asker.UserId));
            });

            visits.Return(staff);
            Assert.That(staff.AttachedEntity, Is.EqualTo(staffBody));
        });

        await Finish(pair, asker);
    }

    [Test]
    public async Task GhostWatchFollowsUntilItLetsGo()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entities = server.EntMan;
        var visits = server.System<WGMentorVisitSystem>();
        var (mentor, ghost, asker, askerBody, ticket) = await MentorObserveTest.Setup(pair, MentorTier.Trainee, "MobObserver");
        await Visit(pair, mentor, asker, ticket);

        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(mentor.AttachedEntity, Is.EqualTo(ghost), "A ghost watches as itself.");
                Assert.That(entities.HasComponent<WGMentorWatcherComponent>(ghost));
                Assert.That(entities.GetComponent<FollowerComponent>(ghost).Following, Is.EqualTo(askerBody));
            });

            server.System<FollowerSystem>().StopFollowingEntity(ghost, askerBody);
        });
        await pair.RunTicksSync(5);
        await server.WaitAssertion(() =>
        {
            Assert.That(visits.VisitOf(mentor.UserId), Is.Null, "Letting go ends the watch.");
            Assert.That(entities.HasComponent<WGMentorWatcherComponent>(ghost), Is.False);
        });

        await Finish(pair, asker);
    }

    [Test]
    public async Task GhostJoiningASecretQuestionAsACritterKeepsIt()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entities = server.EntMan;
        var visits = server.System<WGMentorVisitSystem>();
        var help = server.System<WGMentorHelpSystem>();
        var (mentor, _, asker, _, ticket) = await MentorObserveTest.Setup(pair, MentorTier.Mentor, "MobObserver", secret: true);
        var critter = await Visit(pair, mentor, asker, ticket, MentorVisitKind.Critter);

        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(entities.GetComponent<WGMentorCritterComponent>(critter).FromGhost);
                Assert.That(help.InRound(mentor), Is.False, "A ghost who came as a critter is still out of the round.");
                Assert.That(help.CanSee(mentor, help.Tickets[ticket]), "They can still read the spoiler-safe question.");
            });

            visits.Return(mentor);
            Assert.That(entities.HasComponent<GhostComponent>(mentor.AttachedEntity), "Back from the critter as a new ghost.");
        });

        await Finish(pair, asker);
    }

    [Test]
    public async Task ReturnableGhostGetsAGhostBackNotItsBody()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entities = server.EntMan;
        var visits = server.System<WGMentorVisitSystem>();
        var minds = server.System<SharedMindSystem>();
        var (mentor, body, asker, _, ticket) = await MentorObserveTest.Setup(pair, MentorTier.Mentor);

        await server.WaitPost(() =>
        {
            Assert.That(minds.TryGetMind(mentor, out var mindId, out var mind));
            server.System<GhostSystem>().SpawnGhost((mindId, mind), body, canReturn: true);
        });
        await pair.RunTicksSync(2);
        await server.WaitAssertion(() => Assert.That(entities.HasComponent<GhostComponent>(mentor.AttachedEntity)));

        await Visit(pair, mentor, asker, ticket, MentorVisitKind.Critter);
        await server.WaitAssertion(() =>
        {
            Assert.That(entities.HasComponent<WGMentorAwayComponent>(body), Is.False, "The body they had left isn't marked away.");
            visits.Return(mentor);

            Assert.That(minds.TryGetMind(mentor, out _, out var mind));
            Assert.Multiple(() =>
            {
                Assert.That(entities.HasComponent<GhostComponent>(mentor.AttachedEntity), "Back as a ghost, not in the body.");
                Assert.That(mind!.OwnedEntity, Is.EqualTo(body), "The body is still theirs to go back to.");
                Assert.That(mind.VisitingEntity, Is.EqualTo(mentor.AttachedEntity));
            });
        });

        await Finish(pair, asker);
    }

    [Test]
    public async Task AskerTakingAnotherBodyEndsTheVisit()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entities = server.EntMan;
        var visits = server.System<WGMentorVisitSystem>();
        var minds = server.System<SharedMindSystem>();
        var (mentor, body, asker, askerBody, ticket) = await MentorObserveTest.Setup(pair, MentorTier.Mentor);
        await Visit(pair, mentor, asker, ticket);

        await server.WaitPost(() =>
        {
            var other = entities.SpawnAttachedTo("MobHuman", entities.GetComponent<TransformComponent>(askerBody).Coordinates);
            Assert.That(minds.TryGetMind(asker, out var mindId, out var mind));
            minds.TransferTo(mindId, other, mind: mind);
        });
        await MentorHelpTicketTest.WaitFor(pair, () => visits.VisitOf(mentor.UserId) == null, "The visit outlived the asker's body.");
        await server.WaitAssertion(() => Assert.That(mentor.AttachedEntity, Is.EqualTo(body)));

        await Finish(pair, asker);
    }

    [Test]
    public async Task CritterVisitHasTheStepOutLimit()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entities = server.EntMan;
        var visits = server.System<WGMentorVisitSystem>();
        var cfg = server.ResolveDependency<IConfigurationManager>();
        var (mentor, body, asker, _, ticket) = await MentorObserveTest.Setup(pair, MentorTier.Mentor);

        // About a second.
        await server.WaitPost(() => cfg.SetCVar(MentorObserveCVars.StepOutMinutes, 0.02f));
        var critter = await Visit(pair, mentor, asker, ticket, MentorVisitKind.Critter);
        await MentorHelpTicketTest.WaitFor(pair, () => visits.VisitOf(mentor.UserId) == null, "The critter visit never timed out.");
        await server.WaitAssertion(() =>
        {
            Assert.That(mentor.AttachedEntity, Is.EqualTo(body));
            Assert.That(entities.Deleted(critter) || entities.IsQueuedForDeletion(critter));
            cfg.SetCVar(MentorObserveCVars.StepOutMinutes, MentorObserveCVars.StepOutMinutes.DefaultValue);
        });

        await Finish(pair, asker);
    }
}
