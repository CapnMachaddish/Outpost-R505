#nullable enable
using System;
using Content.Server._WG.HeldBreath;
using Content.Server._WG.RaceVox.ShutThroat;
using Content.Server.Body.Components;
using Content.Server.Chat.Systems;
using Content.Shared._EinsteinEngines.Language;
using Content.Shared._WG.Liquids;
using Content.Shared.Atmos;
using Content.Shared.Damage.Systems;
using Content.Shared.Weapons.Melee.Events;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.RaceVox;

/// <summary>A shut throat keeps oxygen out, costs more in a fight, comes back in nitrogen and leaves only a whisper.</summary>
[TestFixture]
[TestOf(typeof(WGShutThroatSystem))]
public sealed class ShutThroatTest
{
    [Test]
    public async Task OxygenDoesNoHarmWhileItIsShut()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var held = entMan.System<WGHeldBreathSystem>();
        var map = await VoxTestKit.AirDeck(pair);
        EntityUid shut = default, open = default;

        await server.WaitAssertion(() =>
        {
            shut = VoxTestKit.Place(entMan, map, VoxTestKit.Vox, 1, 1);
            open = VoxTestKit.Place(entMan, map, VoxTestKit.Vox, 4, 1);
            Assert.That(held.TryHold((shut, entMan.GetComponent<WGHeldBreathComponent>(shut))), Is.True);
            Assert.That(held.TimeLeft(shut).TotalSeconds, Is.EqualTo(90).Within(0.1));
        });
        await pair.RunSeconds(15);

        await server.WaitAssertion(() =>
        {
            Assert.That(VoxTestKit.Poison(entMan, open), Is.Positive, "station air doesn't poison a Vox after all");
            Assert.That(VoxTestKit.Poison(entMan, shut), Is.Zero, "oxygen got past a shut throat");
            Assert.That(held.IsHolding(shut), Is.True);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task FightingUsesItUpAndNitrogenBringsItBack()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var held = entMan.System<WGHeldBreathSystem>();

        // One tile: a grid of seven or more gets air of its own, which a change of the map's air doesn't reach.
        var map = await pair.CreateTestMap();
        EntityUid vox = default;
        WGHeldBreathComponent breath = default!;

        await server.WaitAssertion(() =>
        {
            VoxTestKit.SetAir(entMan, map, Atmospherics.OxygenMolesStandard, Atmospherics.NitrogenMolesStandard);
            vox = VoxTestKit.Place(entMan, map, VoxTestKit.Vox, 0, 0);
            breath = entMan.GetComponent<WGHeldBreathComponent>(vox);
            Assert.That(held.TryHold((vox, breath)), Is.True);

            var swing = new MeleeAttackEvent(vox);
            entMan.EventBus.RaiseLocalEvent(vox, ref swing);
            Assert.That(held.TimeLeft(vox).TotalSeconds, Is.EqualTo(86).Within(0.1), "a swing costs nothing extra");
            entMan.EventBus.RaiseLocalEvent(vox, ref swing);
            Assert.That(held.TimeLeft(vox).TotalSeconds, Is.EqualTo(86).Within(0.1), "two swings at once cost more than twice the time");

            held.Spend((vox, breath), TimeSpan.FromSeconds(90));
        });
        await pair.RunTicksSync(3);

        await server.WaitAssertion(() =>
        {
            Assert.That(held.IsHolding(vox), Is.False, "it stayed shut with nothing left");
            Assert.That(held.TryHold((vox, breath)), Is.False, "it shut again at once");
        });
        await pair.RunSeconds(6);

        await server.WaitAssertion(() =>
        {
            Assert.That(breath.Store, Is.Zero, "oxygen refilled it");
            VoxTestKit.SetAir(entMan, map, 0f, Atmospherics.MolesCellStandard);
        });
        await pair.RunSeconds(20);

        await server.WaitAssertion(() =>
        {
            Assert.That(breath.Store, Is.InRange(4f, 8f), "20 seconds of nitrogen should give about 7 back");
            breath.Store = 0f;
            VoxTestKit.SetAir(entMan, map, 1f, 99f);
        });
        await pair.RunSeconds(8);

        await server.WaitAssertion(() =>
        {
            Assert.That(breath.Store, Is.Positive, "a trace of oxygen, as in any nest, stops the refill");
            breath.Store = 0f;
            VoxTestKit.SetAir(entMan, map, 5f, 95f);
        });
        await pair.RunSeconds(8);

        await server.WaitAssertion(() => Assert.That(breath.Store, Is.Zero, "air that poisons a Vox refilled it"));
        await pair.CleanReturnAsync();
    }

    /// <summary>Under water a shut throat is the breath a swimmer holds, and never comes on top of it.</summary>
    [Test]
    public async Task UnderWaterItIsTheSwimmersOwnBreath()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var held = entMan.System<WGHeldBreathSystem>();
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            entMan.EnsureComponent<WGSwimBelowComponent>(map.Grid);
            var bed = server.ResolveDependency<ITileDefinitionManager>()["WGChannelBed"].TileId;
            entMan.System<SharedMapSystem>().SetTile(map.Grid.Owner, map.Grid.Comp, Vector2i.Zero, new Tile(bed));
            var vox = VoxTestKit.Place(entMan, map, VoxTestKit.Vox, 0, 0);
            var breath = entMan.GetComponent<WGHeldBreathComponent>(vox);
            var respirator = entMan.GetComponent<RespiratorComponent>(vox);
            var water = entMan.System<WGLiquidSystem>();
            Assert.That(water.HeadUnder(vox, water.Contact(vox)), Is.True, "the test has no deep water");

            // Ten seconds of a swimmer's breath.
            entMan.System<StaminaSystem>().TakeStaminaDamage(vox, 50f);
            Assert.That(held.TryHold((vox, breath)), Is.True);
            Assert.That(held.TimeLeft(vox).TotalSeconds, Is.EqualTo(80).Within(0.5), "the breath already held was given back");

            held.Release((vox, breath));
            Assert.That(respirator.Saturation, Is.LessThanOrEqualTo(respirator.SuffocationThreshold), "a second breath was left to hold");
            Assert.That(held.TryHold((vox, breath)), Is.False, "it shut again with no breath left");
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task OnlyAWhisperGetsOut()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var held = entMan.System<WGHeldBreathSystem>();
        var map = await VoxTestKit.VoxDeck(pair);

        await server.WaitAssertion(() =>
        {
            var chat = server.System<ChatSystem>();
            var prototypes = server.ResolveDependency<IPrototypeManager>();
            var spoken = prototypes.Index<LanguagePrototype>("TauCetiBasic");
            var sign = prototypes.Index<LanguagePrototype>("Sign");
            var vox = VoxTestKit.Place(entMan, map, VoxTestKit.Vox, 1, 1);
            var breath = entMan.GetComponent<WGHeldBreathComponent>(vox);

            Assert.That(chat.WgVoiceIsQuiet(vox, spoken), Is.False);
            Assert.That(held.TryHold((vox, breath)), Is.True);
            Assert.That(chat.WgVoiceIsQuiet(vox, spoken), Is.True);
            Assert.That(chat.WgVoiceIsQuiet(vox, sign), Is.False, "signing needs no throat");
            held.Release((vox, breath));
            Assert.That(chat.WgVoiceIsQuiet(vox, spoken), Is.False);
        });
        await pair.CleanReturnAsync();
    }
}
