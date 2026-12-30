#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Content.Client.Humanoid;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._WG.Moyo;
using Content.Server.Chat.Systems;
using Content.Shared._EinsteinEngines.Language;
using Content.Shared.Chat;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Preferences;
using NUnit.Framework;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._WG.Moyo;

/// <summary>
/// A Moyo's light is its own colour (playtest of 2026-11-30). The antenna torch takes the antenna tips' colour when the
/// character loads, a dark pick brightened until it lights something. Speech in light shows as a short pulse of the
/// torch's colour, smaller for a whisper and at most one every half second; no other language pulses. Only the
/// antennae and tail tips glow, unless the creator's Glow switch lights the whole marking.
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
        await server.WaitPost(() => moyo = SEntMan.SpawnAttachedTo("WGMobMoyo", map.GridCoords));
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
            // By default the stalk takes the skin colour and the tips a bright cyan (Kiki, 2026-12-06).
            Assert.That(antennae.MarkingColors[0], Is.EqualTo(SEntMan.GetComponent<HumanoidAppearanceComponent>(moyo).SkinColor),
                "A fresh Moyo's antenna stalks are not its skin colour.");
            Assert.That(antennae.MarkingColors[1], Is.EqualTo(Color.FromHex("#5ae2ff")), "A fresh Moyo's antenna tips are not cyan.");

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

    /// <summary>
    /// A Moyo with rhinophore variants instead of the antennae still has its torch in their tips' colour (art handoff of
    /// 2026-12-11). Every marking the torch reads has its tips as the layer it reads.
    /// </summary>
    [Test]
    public async Task TorchTakesARhinophoreVariantTipColourTest()
    {
        var server = Pair.Server;
        await server.WaitIdleAsync();
        var map = await CreateTestMap();
        var humanoids = server.System<SharedHumanoidAppearanceSystem>();
        var lights = server.System<SharedPointLightSystem>();
        var prototypes = server.ResolveDependency<IPrototypeManager>();

        EntityUid moyo = default;
        await server.WaitPost(() => moyo = SEntMan.SpawnAttachedTo("WGMobMoyo", map.GridCoords));
        await Pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            var glow = SEntMan.GetComponent<WGMoyoGlowComponent>(moyo);
            Assert.Multiple(() =>
            {
                Assert.That(glow.Markings, Has.Count.EqualTo(7), "the antennae and the six rhinophore variants.");
                foreach (var id in glow.Markings)
                {
                    var marking = prototypes.Index(id);
                    Assert.That(marking.Sprites.ElementAtOrDefault(glow.Layer) is SpriteSpecifier.Rsi { RsiState: var state } &&
                        state.EndsWith("_tips"), $"{id}: the torch reads layer {glow.Layer}, which is not the tips.");
                }
            });

            humanoids.LoadProfile(moyo, WithTips(Orange, "WGMoyoRhinophoresLure"));
            Assert.That(SEntMan.GetComponent<HumanoidAppearanceComponent>(moyo).MarkingSet
                .TryGetMarking(MarkingCategories.HeadTop, "WGMoyoRhinophoresLure", out _), "The lure rhinophores did not go on.");
            Assert.That(lights.TryGetLight(moyo, out var torch) && torch!.Color == Orange,
                "The torch did not take the rhinophore variant's tip colour.");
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
        await server.WaitPost(() => moyo = SEntMan.SpawnAttachedTo("WGMobMoyo", map.GridCoords));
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

    /// <summary>
    /// Only the antennae and tail tips glow (playtest of 2026-12-03): the rest of either is lit like the skin, until
    /// the creator's Glow switch lights the whole marking. The tail is optional, so the profile adds it. The rhinophore
    /// and tail variants of 2026-12-11 behave the same.
    /// </summary>
    [TestCase("WGMoyoAntennae", "WGMoyoTail")]
    [TestCase("WGMoyoRhinophoresLeaf", "WGMoyoTailVeil")]
    public async Task OnlyTheTipsGlowTest(string top, string tail)
    {
        var client = Pair.Client;
        var profile = HumanoidCharacterProfile.DefaultWithSpecies("WGMoyo");
        var markings = profile.Appearance.Markings.Where(marking => marking.MarkingId is not ("WGMoyoAntennae" or "WGMoyoTail")).ToList();
        markings.Add(new Marking(top, Enumerable.Repeat(Color.White, 2).ToList()));
        markings.Add(new Marking(tail, Enumerable.Repeat(Color.White, 6).ToList()));
        profile = profile.WithCharacterAppearance(profile.Appearance.WithMarkings(markings));
        await client.WaitAssertion(() =>
        {
            var entMan = client.EntMan;
            var prototypes = client.ResolveDependency<IPrototypeManager>();
            var species = prototypes.Index<SpeciesPrototype>(profile.Species);
            var doll = entMan.Spawn(species.DollPrototype, MapCoordinates.Nullspace);
            var appearance = entMan.System<HumanoidAppearanceSystem>();
            var worn = new[] { prototypes.Index<MarkingPrototype>(top), prototypes.Index<MarkingPrototype>(tail) };

            appearance.LoadProfile(doll, profile);
            AssertTips(entMan, doll, worn, false);

            appearance.LoadProfile(doll, profile.WithMarkingGlow(top, true).WithMarkingGlow(tail, true));
            AssertTips(entMan, doll, worn, true);
            entMan.DeleteEntity(doll);
        });
    }

    /// <summary>The tips are unshaded; the rest is lit unless the whole marking glows.</summary>
    private static void AssertTips(IEntityManager entMan, EntityUid doll, MarkingPrototype[] markings, bool whole)
    {
        var sprites = entMan.System<SpriteSystem>();
        var sprite = entMan.GetComponent<SpriteComponent>(doll);
        ProtoId<ShaderPrototype>? unshaded = SpriteSystem.UnshadedId;
        var rest = whole ? unshaded : null;
        // Every layer of both markings, so a shader on the wrong one cannot slip through.
        var expected = new Dictionary<string, ProtoId<ShaderPrototype>?>();
        foreach (var marking in markings)
        {
            foreach (var state in marking.Sprites.OfType<SpriteSpecifier.Rsi>().Select(rsi => rsi.RsiState))
                expected[$"{marking.ID}-{state}"] = state.Contains("_tips") ? unshaded : rest;
        }

        Assert.That(expected, Has.Count.EqualTo(8), "Two sprites for the rhinophores and six for the tail.");
        Assert.Multiple(() =>
        {
            foreach (var (layer, shader) in expected)
            {
                if (!sprites.LayerMapTryGet((doll, sprite), layer, out var index, false))
                {
                    Assert.Fail($"The doll has no {layer} layer.");
                    continue;
                }

                Assert.That(((SpriteComponent.Layer) sprite[index]).ShaderPrototype, Is.EqualTo(shader),
                    $"{layer} has the wrong shader, with the Glow switch {(whole ? "on" : "off")}.");
            }
        });
    }

    /// <summary>A default Moyo whose antenna tips, on these antennae, are this colour.</summary>
    private static HumanoidCharacterProfile WithTips(Color tips, string antennae = "WGMoyoAntennae")
    {
        var profile = HumanoidCharacterProfile.DefaultWithSpecies("WGMoyo");
        var markings = profile.Appearance.Markings.Where(marking => marking.MarkingId != "WGMoyoAntennae").ToList();
        markings.Add(new Marking(antennae, new List<Color> { Color.White, tips }));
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
