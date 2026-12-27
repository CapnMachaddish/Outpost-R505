#nullable enable
using Content.Shared._Shitmed.Targeting;
using Content.Shared.Interaction;
using Content.Shared.Movement.Pulling.Systems;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.ExtraInteractions;

/// <summary>The friendly line follows the targeted part, and no part below the waist has a line of its own.</summary>
[TestFixture]
public sealed class AimedPatTest
{
    [Test]
    public async Task LineFollowsTheTargetedPart()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var popups = entMan.System<InteractionPopupSystem>();

        await server.WaitAssertion(() =>
        {
            var user = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            var target = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            var targeting = entMan.EnsureComponent<TargetingComponent>(user);

            string? Aim(TargetBodyPart part)
            {
                targeting.Target = part;
                return popups.AimedPat(user, target)?.Own.Id;
            }

            Assert.That(Aim(TargetBodyPart.Head), Is.EqualTo("wg-pat-head"));
            Assert.That(Aim(TargetBodyPart.Torso), Is.Null, "A plain chest pat lost the species' line.");

            Assert.That(entMan.System<PullingSystem>().TryStartPull(user, target), Is.True, "Precondition: the pull did not start.");
            Assert.That(Aim(TargetBodyPart.Torso), Is.EqualTo("wg-pat-hug"));

            foreach (var part in new[]
                     {
                         TargetBodyPart.Groin, TargetBodyPart.LeftLeg, TargetBodyPart.RightLeg, TargetBodyPart.LeftFoot, TargetBodyPart.RightFoot,
                     })
            {
                Assert.That(Aim(part), Is.Null, $"{part} has a friendly line of its own.");
            }
        });

        await pair.CleanReturnAsync();
    }
}
