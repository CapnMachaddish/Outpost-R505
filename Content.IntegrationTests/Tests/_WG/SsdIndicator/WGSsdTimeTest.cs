using System.Collections.Generic;
using Content.Shared._WG.ExamineCard;
using Content.Shared._WG.SsdIndicator;
using Content.Shared.Examine;
using Content.Shared.Mind;
using Robust.Shared.GameObjects;
using Robust.Shared.Network;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._WG.SsdIndicator;

/// <summary>
/// Close examine of an SSD body says roughly how long its player has been away, however long that is, and the examine
/// card keeps the line instead of folding it into another chip (#1321).
/// </summary>
[TestFixture]
[TestOf(typeof(WGSsdSinceComponent))]
public sealed class WGSsdTimeTest
{
    [Test]
    public async Task EveryAbsenceHasALine()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = false });
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var minds = em.System<SharedMindSystem>();
        var examine = em.System<ExamineSystemShared>();
        var card = em.System<SharedExamineCardSystem>();
        var timing = server.ResolveDependency<IGameTiming>();

        await server.WaitAssertion(() =>
        {
            var examiner = em.SpawnAttachedTo("MobHuman", map.GridCoords);
            var body = em.SpawnAttachedTo("MobHuman", map.GridCoords);
            var mind = minds.CreateMind(null);
            minds.TransferTo(mind, body);
            // A player who has left: the mind keeps their account, but no session is open for it.
            typeof(MindComponent).GetProperty(nameof(MindComponent.UserId))!.SetValue(mind.Comp, new NetUserId(Guid.NewGuid()));
            var since = em.EnsureComponent<WGSsdSinceComponent>(body);
            var patterns = card.BuildPatterns(body);

            foreach (var (minutes, words) in new[] { (2, "few minutes"), (10, "five to fifteen"), (20, "quarter to half"), (45, "over half an hour") })
            {
                since.Since = timing.CurTime - TimeSpan.FromMinutes(minutes);
                var text = examine.GetExamineText(body, examiner);
                Assert.That(text.ToString(), Does.Contain(words), $"After {minutes} min away the examine text was: {text}");

                var folded = ExamineCardText.Fold(text, patterns, new List<ExamineCardChip>());
                Assert.That(folded.ToString(), Does.Contain(words),
                    $"After {minutes} min away the examine card folded the line away; it kept: {folded}");
            }
        });

        await pair.CleanReturnAsync();
    }
}
