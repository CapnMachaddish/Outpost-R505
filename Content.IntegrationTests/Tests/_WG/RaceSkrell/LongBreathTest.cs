#nullable enable
using System;
using System.Linq;
using Content.Client.UserInterface.Systems.Chat;
using Content.Server._EinsteinEngines.Language;
using Content.Server._WG.HeldBreath;
using Content.Server._WG.RaceSkrell.LongBreath;
using Content.Server.Body.Components;
using Content.Server.Body.Systems;
using Content.Shared._WG.Liquids;
using Content.Shared.ActionBlocker;
using Content.Shared.Atmos;
using Content.Shared.Damage.Systems;
using Content.Shared.Mind;
using Content.Shared.Stunnable;
using Robust.Client.UserInterface;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.RaceSkrell;

/// <summary>One long breath does without air for its time, in silence, and needs good air before the next.</summary>
[TestFixture]
[TestOf(typeof(WGLongBreathSystem))]
public sealed class LongBreathTest
{
    [Test]
    public async Task NoAirIsNeededWhileItLasts()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var held = entMan.System<WGHeldBreathSystem>();
        var map = await SkrellTestKit.Deck(pair);
        EntityUid holder = default, breather = default, human = default;

        await server.WaitAssertion(() =>
        {
            SkrellTestKit.SetAir(entMan, map, 0f);
            holder = SkrellTestKit.Place(entMan, map, SkrellTestKit.Skrell, 1, 1);
            breather = SkrellTestKit.Place(entMan, map, SkrellTestKit.Skrell, 4, 1);
            human = SkrellTestKit.Place(entMan, map, "MobHuman", 6, 1);
            var rate = entMan.GetComponent<RespiratorComponent>(breather).Damage;
            var humanRate = entMan.GetComponent<RespiratorComponent>(human).Damage;
            Assert.That(rate.DamageDict["Asphyxiation"], Is.EqualTo(humanRate.DamageDict["Asphyxiation"]), "a Skrell doesn't suffocate at the human rate");
            Assert.That(held.TryHold((holder, entMan.GetComponent<WGHeldBreathComponent>(holder))), Is.True);
            Assert.That(held.TimeLeft(holder).TotalSeconds, Is.EqualTo(90).Within(0.1));
        });
        await pair.RunSeconds(20);

        await server.WaitAssertion(() =>
        {
            Assert.That(SkrellTestKit.Suffocation(entMan, breather), Is.Positive, "the room has air to breathe after all");
            Assert.That(SkrellTestKit.Suffocation(entMan, holder), Is.Zero);
            Assert.That(held.IsHolding(holder), Is.True);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ItIsSilentAndLeavesTheBodyWinded()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var held = entMan.System<WGHeldBreathSystem>();
        var map = await SkrellTestKit.Deck(pair);
        EntityUid skrell = default;
        WGHeldBreathComponent breath = default!;

        await server.WaitAssertion(() =>
        {
            SkrellTestKit.SetAir(entMan, map, Atmospherics.OxygenMolesStandard);
            skrell = SkrellTestKit.Place(entMan, map, SkrellTestKit.Skrell, 1, 1);
            breath = entMan.GetComponent<WGHeldBreathComponent>(skrell);
            var blocker = entMan.System<ActionBlockerSystem>();

            Assert.That(blocker.CanSpeak(skrell), Is.True);
            Assert.That(held.TryHold((skrell, breath)), Is.True);
            Assert.That(blocker.CanSpeak(skrell), Is.False, "it speaks on a held breath");

            held.Spend((skrell, breath), TimeSpan.FromSeconds(90));
        });
        await pair.RunTicksSync(3);

        await server.WaitAssertion(() =>
        {
            Assert.That(held.IsHolding(skrell), Is.False, "it went on with nothing left");
            Assert.That(entMan.HasComponent<SlowedDownComponent>(skrell), Is.True, "it isn't winded");
            Assert.That(entMan.System<ActionBlockerSystem>().CanSpeak(skrell), Is.True, "it stays silent");
            Assert.That(held.TryHold((skrell, breath)), Is.False, "it held another breath at once");
        });
        await pair.RunSeconds(10);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<SlowedDownComponent>(skrell), Is.False, "it stays winded");
            Assert.That(breath.Store, Is.InRange(6f, 20f), "10 seconds of good air should give about 15 back");
            Assert.That(held.TryHold((skrell, breath)), Is.False, "it began without a full breath");
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>The language of the line decides, not the one selected: signs get through, and nothing said aloud does.</summary>
    [Test]
    public async Task SignsNeedNoBreath()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var languages = entMan.System<LanguageSystem>();
        var map = await SkrellTestKit.Deck(pair);
        EntityUid skrell = default;

        await server.WaitAssertion(() =>
        {
            SkrellTestKit.SetAir(entMan, map, Atmospherics.OxygenMolesStandard);
            skrell = SkrellTestKit.Place(entMan, map, SkrellTestKit.Skrell, 1, 1);
            languages.AddLanguage(skrell, "Sign");
            var minds = entMan.System<SharedMindSystem>();
            minds.TransferTo(minds.GetOrCreateMind(pair.Player!.UserId), skrell);
            Assert.That(entMan.System<WGHeldBreathSystem>().TryHold((skrell, entMan.GetComponent<WGHeldBreathComponent>(skrell))), Is.True);
        });
        await pair.RunTicksSync(10);

        Assert.That(await Hear("plain"), Is.False, "it speaks on a held breath");
        Assert.That(await Hear("^sig signed"), Is.True, "a line in sign language is refused");
        await server.WaitPost(() => languages.SetLanguage(skrell, "Sign"));
        Assert.That(await Hear("selected"), Is.True, "sign language is refused");
        Assert.That(await Hear("^skr aloud"), Is.False, "it speaks on a held breath with sign language selected");
        await server.WaitPost(() => server.PlayerMan.SetAttachedEntity(pair.Player, null));
        await pair.CleanReturnAsync();

        async Task<bool> Hear(string line)
        {
            await pair.WaitClientCommand($"say \"{line}\"", 20);
            var word = line.Split(' ')[^1][1..];
            var chat = pair.Client.ResolveDependency<IUserInterfaceManager>().GetUIController<ChatUIController>();
            return chat.History.Any(entry => entry.Msg.Message.Contains(word));
        }
    }

    /// <summary>What counts is one breath out of the room, not all the air in it.</summary>
    [Test]
    public async Task GoodAirIsJudgedByTheBreath()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await SkrellTestKit.Deck(pair);

        await server.WaitAssertion(() =>
        {
            var skrell = SkrellTestKit.Place(entMan, map, SkrellTestKit.Skrell, 1, 1);
            Assert.That(IsGood(Atmospherics.OxygenMolesStandard), Is.True, "normal air isn't good enough");
            Assert.That(IsGood(Atmospherics.OxygenMolesStandard, Gas.CarbonDioxide, 0.5f), Is.True, "what people breathe out spoils a room");
            Assert.That(IsGood(Atmospherics.OxygenMolesStandard, Gas.Frezon, 0.5f), Is.True, "a trace of a gas hurts like a breath of it");
            Assert.That(IsGood(Atmospherics.OxygenMolesStandard, Gas.Frezon, 20f), Is.False, "a gas that names itself in its threshold is let pass");
            Assert.That(IsGood(1f), Is.False, "a breath with next to no oxygen in it fills the lungs");

            bool IsGood(float oxygen, Gas? other = null, float amount = 0f)
            {
                var air = new GasMixture(Atmospherics.CellVolume) { Temperature = Atmospherics.T20C };
                air.AdjustMoles(Gas.Oxygen, oxygen);
                air.AdjustMoles(Gas.Nitrogen, Atmospherics.MolesCellStandard - oxygen);
                if (other is { } gas)
                    air.AdjustMoles(gas, amount);

                return entMan.System<RespiratorSystem>().WgIsGoodBreath((skrell, null), air);
            }
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>Under water a long breath is the breath a swimmer holds, and never comes on top of it.</summary>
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
            var skrell = SkrellTestKit.Place(entMan, map, SkrellTestKit.Skrell, 0, 0);
            var breath = entMan.GetComponent<WGHeldBreathComponent>(skrell);
            var respirator = entMan.GetComponent<RespiratorComponent>(skrell);
            var water = entMan.System<WGLiquidSystem>();
            Assert.That(water.HeadUnder(skrell, water.Contact(skrell)), Is.True, "the test has no deep water");

            // Ten seconds of a swimmer's breath.
            entMan.System<StaminaSystem>().TakeStaminaDamage(skrell, 50f);
            Assert.That(held.TryHold((skrell, breath)), Is.True);
            Assert.That(held.TimeLeft(skrell).TotalSeconds, Is.EqualTo(80).Within(0.5), "the breath already held was given back");

            held.Release((skrell, breath));
            Assert.That(respirator.Saturation, Is.LessThanOrEqualTo(respirator.SuffocationThreshold), "a second breath was left to hold");
        });
        await pair.CleanReturnAsync();
    }
}
