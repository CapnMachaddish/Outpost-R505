#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Client._WG.LegStyle;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared._WG.LegStyle;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Preferences;
using Robust.Client.GameObjects;
using Robust.Client.ResourceManagement;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._WG.Moyo;

/// <summary>
/// A Moyo can stand on digitigrade legs of its own art. Its leg and foot markings are then drawn from the set redrawn
/// for those legs and are not reshaped like clothing; back on its own legs they are the plantigrade art again.
/// </summary>
[TestOf(typeof(LegStyleSystem))]
public sealed class MoyoDigitigradeTest : InteractionTest
{
    private const string Legs = "/Textures/_WG/Moyo/Mobs/Species/digitigrade_moyo.rsi";
    private const string Plantigrade = "/Textures/_WG/Moyo/Mobs/Species/moyo_parts.rsi";
    private const string Markings = "/Textures/_WG/Moyo/Mobs/Customization/moyo_markings.rsi";
    private const string Redrawn = "/Textures/_WG/Moyo/Mobs/Customization/moyo_markings_digi.rsi";
    private const string Knee = "WGMoyoKneeRingsLLeg-knee_rings_l_leg";
    private const string Fade = "WGMoyoStockingsFadeLFoot-stockings_fade_l_foot";

    protected override string PlayerPrototype => "WGMobMoyo";

    [Test]
    public async Task RedrawnLegMarkingsTest()
    {
        var humanoids = SEntMan.System<SharedHumanoidAppearanceSystem>();
        var profile = HumanoidCharacterProfile.DefaultWithSpecies("WGMoyo");
        profile = profile.WithCharacterAppearance(profile.Appearance.WithMarkings(new List<Marking>
        {
            new("WGMoyoKneeRingsLLeg", 1),
            new("WGMoyoStockingsFadeLFoot", 1),
        }));

        await Server.WaitPost(() => humanoids.LoadProfile(SPlayer, profile.WithLegStance(LegStance.Digitigrade)));
        await RunTicks(5);

        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.GetComponent<HumanoidAppearanceComponent>(SPlayer).LegStyle?.Id, Is.EqualTo("WGLegsMoyoDigitigrade"),
                "A Moyo profile on digitigrade legs didn't get the Moyo's style."));

        await Client.WaitAssertion(() =>
        {
            Assert.That(LayerRsi(HumanoidVisualLayers.LLeg), Is.EqualTo(Legs), "The Moyo doesn't stand on its digitigrade legs.");
            Assert.That(LayerRsi(HumanoidVisualLayers.RFoot), Is.EqualTo(Legs), "The Moyo doesn't stand on its digitigrade feet.");
            foreach (var marking in new[] { Knee, Fade })
            {
                Assert.That(LayerRsi(marking), Is.EqualTo(Redrawn), $"{marking} isn't drawn from the redrawn set.");
                Assert.That(HasLayer($"{marking}-displacement"), Is.False, $"{marking} was reshaped although it is drawn for these legs.");
                Assert.That(HasLayer($"{marking}-legmask"), Is.False, $"{marking} was cut to a leg outline.");
                Assert.That(LayerShader(marking), Is.EqualTo("unshaded"), $"{marking} no longer glows.");
            }
        });

        await Server.WaitPost(() => humanoids.LoadProfile(SPlayer, profile));
        await RunTicks(5);

        await Client.WaitAssertion(() =>
        {
            Assert.That(LayerRsi(HumanoidVisualLayers.LLeg), Is.EqualTo(Plantigrade), "The Moyo kept its digitigrade legs.");
            Assert.That(LayerRsi(HumanoidVisualLayers.RFoot), Is.EqualTo(Plantigrade), "The Moyo kept its digitigrade feet.");
            Assert.That(LayerRsi(Knee), Is.EqualTo(Markings), "The knee rings kept the digitigrade art.");
            Assert.That(LayerRsi(Fade), Is.EqualTo(Markings), "The stockings fade kept the digitigrade art.");
        });
    }

    /// <summary>Every leg and foot marking a Moyo can pick from the plantigrade set has its redrawn state.</summary>
    [Test]
    public async Task EveryLegMarkingIsRedrawnTest()
    {
        var parts = new[] { HumanoidVisualLayers.LLeg, HumanoidVisualLayers.RLeg, HumanoidVisualLayers.LFoot, HumanoidVisualLayers.RFoot };
        var style = ProtoMan.Index<LegStylePrototype>("WGLegsMoyoDigitigrade");
        Assert.That(style.MarkingSwaps.Values, Has.Member(Redrawn["/Textures/".Length..]));

        await Client.WaitAssertion(() =>
        {
            var cache = Client.ResolveDependency<IResourceCache>();
            Assert.That(cache.TryGetResource<RSIResource>(new ResPath(Redrawn), out var redrawn), "The redrawn markings don't load.");
            var states = ProtoMan.EnumeratePrototypes<MarkingPrototype>()
                .Where(m => parts.Contains(m.BodyPart) && m.SpeciesRestrictions?.Contains("WGMoyo") == true)
                .SelectMany(m => m.Sprites)
                .OfType<SpriteSpecifier.Rsi>()
                .Where(s => s.RsiPath.ToString().EndsWith("moyo_markings.rsi"))
                .Select(s => s.RsiState)
                .ToList();

            Assert.That(states, Has.Count.EqualTo(14), "The Moyo's leg and foot markings changed; redraw the new ones for digitigrade legs.");
            foreach (var state in states)
                Assert.That(redrawn!.RSI.TryGetState(state, out _), $"{state} has no digitigrade drawing.");
        });
    }

    private bool HasLayer(string key)
    {
        var sprite = CEntMan.GetComponent<SpriteComponent>(CPlayer);
        return CEntMan.System<SpriteSystem>().LayerMapTryGet((CPlayer, sprite), key, out _, false);
    }

    private string? LayerRsi(object key)
    {
        var sprites = CEntMan.System<SpriteSystem>();
        var sprite = CEntMan.GetComponent<SpriteComponent>(CPlayer);
        int index;
        var found = key is HumanoidVisualLayers part
            ? sprites.LayerMapTryGet((CPlayer, sprite), part, out index, false)
            : sprites.LayerMapTryGet((CPlayer, sprite), (string) key, out index, false);
        return found ? sprites.LayerGetEffectiveRsi((CPlayer, sprite), index)?.Path.ToString() : null;
    }

    private string? LayerShader(string key)
    {
        var sprite = CEntMan.GetComponent<SpriteComponent>(CPlayer);
        return CEntMan.System<SpriteSystem>().LayerMapTryGet((CPlayer, sprite), key, out var index, false)
            ? (sprite[index] as SpriteComponent.Layer)?.ShaderPrototype?.Id
            : null;
    }
}
