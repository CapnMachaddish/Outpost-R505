#nullable enable
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._EinsteinEngines.Language;
using Content.Server._WG.RaceReptilian;
using Content.Shared._WG.RaceReptilian;
using Content.Shared.Actions;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.RaceReptilian;

/// <summary>Someone of another species who knows Draconic thumps with a foot, and lizards read it.</summary>
[TestFixture]
[TestOf(typeof(WGFootThumpSystem))]
public sealed class FootThumpTest : WolfmedGameTest
{
    private const string Draconic = "Draconic";
    private const string ActionId = "WGActionFootThump";

    [Test]
    public async Task KnowingDraconicGivesTheThump()
    {
        var map = await CreateTestMap();
        EntityUid human = default;
        await Server.WaitAssertion(() =>
        {
            ReptilianTestFloor.Lay(SEntMan, map, 2);
            var language = SEntMan.System<LanguageSystem>();
            var talk = SEntMan.System<WGTailTalkSystem>();
            var bodies = SEntMan.System<SharedBodySystem>();
            human = SEntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            var lizard = SEntMan.SpawnAttachedTo("MobReptilian", map.GridCoords.Offset(new Vector2(1f, 0f)));
            var other = SEntMan.SpawnAttachedTo("MobHuman", map.GridCoords.Offset(new Vector2(-1f, 0f)));
            Assert.That(SEntMan.HasComponent<WGTailTalkComponent>(human), Is.False);

            language.AddLanguage(human, Draconic);
            Assert.That(SEntMan.TryGetComponent(human, out WGTailTalkComponent? foot), Is.True, "knowing Draconic gave no thump.");
            Assert.That(HasAction(human), Is.True);
            Assert.That(talk.TryThump((human, foot!), WGTailThump.Danger, out var readers), Is.True);
            Assert.That(readers, Is.EquivalentTo(new[] { lizard }));
            Assert.That(readers, Does.Not.Contain(other));
            Assert.That(SEntMan.GetComponent<WGTailTalkComponent>(lizard).Foot, Is.False, "a lizard lost its tail talk.");

            language.RemoveLanguage(human, Draconic);
            Assert.That(SEntMan.HasComponent<WGTailTalkComponent>(human), Is.False);
            Assert.That(HasAction(human), Is.False, "the action outlived the language.");

            language.AddLanguage(human, Draconic);
            foreach (var type in new[] { BodyPartType.Foot, BodyPartType.Leg })
            {
                foreach (var part in bodies.GetBodyChildrenOfType(human, type).ToList())
                {
                    SEntMan.DeleteEntity(part.Id);
                }
            }

            var legless = SEntMan.GetComponent<WGTailTalkComponent>(human);
            Assert.That(talk.TryThump((human, legless), WGTailThump.Danger, out _), Is.False, "someone with no legs thumped a foot.");
        });
    }

    /// <summary>The wheel opens on the client, so the client has to learn of a thump given in play.</summary>
    [Test]
    public async Task TheClientLearnsOfIt()
    {
        var map = await CreateTestMap();
        EntityUid human = default;
        await Server.WaitPost(() =>
        {
            human = SEntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            Server.PlayerMan.SetAttachedEntity(Pair.Player!, human);
        });
        await Pair.RunTicksSync(10);
        await Server.WaitPost(() => SEntMan.System<LanguageSystem>().AddLanguage(human, Draconic));
        await Pair.RunTicksSync(10);
        await Client.WaitAssertion(() =>
            Assert.That(CEntMan.HasComponent<WGTailTalkComponent>(Pair.ToClientUid(human)), Is.True));
        await Server.WaitPost(() => Server.PlayerMan.SetAttachedEntity(Pair.Player!, null));
    }

    private bool HasAction(EntityUid uid)
    {
        return SEntMan.System<SharedActionsSystem>().GetActions(uid)
            .Any(action => SEntMan.GetComponent<MetaDataComponent>(action.Id).EntityPrototype?.ID == ActionId);
    }
}
