#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._WG.Moyo;
using Content.Server.Chat.Systems;
using Content.Shared._EinsteinEngines.Language;
using Content.Shared.Chat;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Preferences;
using NUnit.Framework;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Moyo;

/// <summary>
/// A Moyo's light is its own colour (playtest of 2026-11-30). The antenna torch takes the antenna tips' colour when the
/// character loads, a dark pick brightened until it lights something. Speech in light shows as a short pulse of the
/// torch's colour, smaller for a whisper and at most one every half second; no other language pulses.
/// </summary>
[TestFixture]
[TestOf(typeof(WGMoyoGlowSystem))]
public sealed class MoyoGlowTest : WolfmedGameTest
{
    private const string Flash = "WGMoyoLightSpeechFlash";
    private static readonly ProtoId<LanguagePrototype> Light = "WGMoyoLight";
    private static readonly ProtoId<LanguagePrototype> Moyan = "WGMoyan";
    private static readonly Color Orange = Color.FromHex("#ff8800");

    [Test]
    public async Task TorchTakesTheAntennaTipColourTest()
    {
        var server = Pair.Server;
        await server.WaitIdleAsync();
        var map = await CreateTestMap();
        var humanoids = server.System<SharedHumanoidAppearanceSystem>();
        var lights = server.System<SharedPointLightSystem>();

        EntityUid moyo = default;
        await server.WaitPost(() => moyo = SEntMan.SpawnEntity("WGMobMoyo", map.GridCoords));
        await Pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(lights.TryGetLight(moyo, out var torch), "A Moyo has no antenna torch.");

            // A bare spawn loads the species' default profile, as every humanoid does, so its torch is its tips' too.
            var markings = SEntMan.GetComponent<HumanoidAppearanceComponent>(moyo).MarkingSet;
            Assert.That(markings.TryGetMarking(MarkingCategories.HeadTop, "WGMoyoAntennae", out var antennae),
                "A freshly spawned Moyo has no antennae.");
            Assert.That(torch!.Color, Is.EqualTo(antennae!.MarkingColors[1]),
                "A freshly spawned Moyo's torch is not the colour of its antenna tips.");

            humanoids.LoadProfile(moyo, WithTips(Orange));
            Assert.That(torch.Color, Is.EqualTo(Orange), "The torch did not take the antenna tips' colour.");

            // Nearly black tips would light nothing: the same hue, bright enough to see by.
            var dark = Color.FromHex("#0a0500");
            humanoids.LoadProfile(moyo, WithTips(dark));
            var picked = Color.ToHsv(dark);
            var lit = Color.ToHsv(torch.Color);
            Assert.Multiple(() =>
            {
                Assert.That(lit.Z, Is.EqualTo(0.6f).Within(0.01f), $"Dark tips gave a torch of brightness {lit.Z}.");
                Assert.That(lit.X, Is.EqualTo(picked.X).Within(0.02f), "Brightening the torch changed its hue.");
                Assert.That(torch.Color.A, Is.EqualTo(1f), "The torch came out translucent.");
            });
        });
    }

    [Test]
    public async Task LightSpeechPulsesTest()
    {
        var server = Pair.Server;
        await server.WaitIdleAsync();
        var map = await CreateTestMap();
        var chat = server.System<ChatSystem>();
        var humanoids = server.System<SharedHumanoidAppearanceSystem>();
        var lights = server.System<SharedPointLightSystem>();
        var prototypes = server.ResolveDependency<IPrototypeManager>();

        EntityUid moyo = default;
        await server.WaitPost(() => moyo = SEntMan.SpawnEntity("WGMobMoyo", map.GridCoords));
        await Pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            humanoids.LoadProfile(moyo, WithTips(Orange));

            chat.TrySendInGameICMessage(moyo, "The deep remembers.", InGameICChatType.Speak, ChatTransmitRange.Normal,
                languageOverride: prototypes.Index(Moyan));
            Assert.That(Flashes(moyo), Is.Empty, "Speech in Moyan gave off a pulse of light.");

            chat.TrySendInGameICMessage(moyo, "The deep remembers.", InGameICChatType.Speak, ChatTransmitRange.Normal,
                languageOverride: prototypes.Index(Light));
            var flashes = Flashes(moyo);
            Assert.That(flashes, Has.Count.EqualTo(1), "Speech in light gave off no pulse.");
            Assert.That(lights.TryGetLight(flashes[0], out var pulse), "The pulse has no light.");
            Assert.That(pulse!.Color, Is.EqualTo(Orange), "The pulse is not the torch's colour.");
            var radius = pulse.Radius;

            // Straight away again: the cooldown holds the second pulse back.
            chat.TrySendInGameICMessage(moyo, "And so do we.", InGameICChatType.Speak, ChatTransmitRange.Normal,
                languageOverride: prototypes.Index(Light));
            Assert.That(Flashes(moyo), Has.Count.EqualTo(1), "Fast talk stacked pulses.");

            // The torch itself is untouched.
            Assert.That(lights.TryGetLight(moyo, out var torch) && torch!.Color == Orange, "The pulse changed the torch.");
            Assert.That(radius, Is.GreaterThan(SEntMan.GetComponent<WGMoyoGlowComponent>(moyo).WhisperRadius),
                "A spoken pulse should reach further than a whispered one.");
        });

        await Pair.RunSeconds(1);
        await server.WaitAssertion(() =>
        {
            Assert.That(Flashes(moyo), Is.Empty, "The pulse lingered.");

            chat.TrySendInGameICMessage(moyo, "Quietly now.", InGameICChatType.Whisper, ChatTransmitRange.Normal,
                languageOverride: prototypes.Index(Light));
            var flashes = Flashes(moyo);
            Assert.That(flashes, Has.Count.EqualTo(1), "A whisper in light gave off no pulse.");
            Assert.That(lights.TryGetLight(flashes[0], out var pulse), "The whispered pulse has no light.");
            Assert.That(pulse!.Radius, Is.EqualTo(SEntMan.GetComponent<WGMoyoGlowComponent>(moyo).WhisperRadius),
                "A whispered pulse should be the small one.");
        });
    }

    /// <summary>A default Moyo whose antenna tips are this colour.</summary>
    private static HumanoidCharacterProfile WithTips(Color tips)
    {
        var profile = HumanoidCharacterProfile.DefaultWithSpecies("WGMoyo");
        var markings = profile.Appearance.Markings.Where(marking => marking.MarkingId != "WGMoyoAntennae").ToList();
        markings.Add(new Marking("WGMoyoAntennae", new List<Color> { Color.White, tips }));
        return profile.WithCharacterAppearance(profile.Appearance.WithMarkings(markings));
    }

    /// <summary>The pulses on the speaker right now.</summary>
    private List<EntityUid> Flashes(EntityUid speaker)
    {
        var found = new List<EntityUid>();
        var query = SEntMan.EntityQueryEnumerator<MetaDataComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var meta, out var xform))
        {
            if (meta.EntityPrototype?.ID == Flash && xform.ParentUid == speaker && !SEntMan.IsQueuedForDeletion(uid))
                found.Add(uid);
        }

        return found;
    }
}
