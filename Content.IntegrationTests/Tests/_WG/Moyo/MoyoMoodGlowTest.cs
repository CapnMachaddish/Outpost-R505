#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Client._WG.Moyo;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._WG.Moyo;
using Content.Shared._WG.DarkFlash;
using Content.Shared._WG.Moyo;
using Content.Shared.Examine;
using Content.Shared.IdentityManagement;
using Content.Shared.Light.EntitySystems;
using Content.Shared.Standing;
using Content.Shared.Stealth.Components;
using Robust.Client.GameObjects;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._WG.Moyo;

/// <summary>
/// The moods of a Moyo's lights: no pattern pulses twice a second, the choice is refused to a body that is down and held
/// back when it is changed too fast, and a mood shows in words and light only while the lights are on and no cloak is.
/// </summary>
[TestFixture]
[TestOf(typeof(WGMoyoMoodGlowSystem))]
public sealed class MoyoMoodGlowTest : WolfmedGameTest
{
    private static IEnumerable<WGMoyoMood> Moods => Enum.GetValues<WGMoyoMood>().Where(mood => mood != WGMoyoMood.Steady);

    [Test]
    public void PulsesStayUnderTwoASecondTest([ValueSource(nameof(Moods))] WGMoyoMood mood, [Values] bool soft)
    {
        const double step = 0.01;
        var levels = new List<float>();
        for (var time = 0.0; time < 60.0; time += step)
            levels.Add(WGMoyoMoodPattern.GetLevel(mood, time, soft));

        var middle = (levels.Min() + levels.Max()) / 2f;
        var last = double.NegativeInfinity;
        var pulses = 0;
        for (var i = 1; i < levels.Count; i++)
        {
            if (levels[i - 1] >= middle || levels[i] < middle)
                continue;

            pulses++;
            Assert.That(i * step - last, Is.GreaterThan(0.5), $"{mood} pulses twice within half a second.");
            last = i * step;
        }

        Assert.Multiple(() =>
        {
            Assert.That(pulses, Is.InRange(7, 119), $"{mood} should pulse, and less than twice a second.");
            Assert.That(levels.Min(), Is.GreaterThanOrEqualTo(0f));
            Assert.That(levels.Max(), Is.LessThanOrEqualTo(1.001f));
        });
    }

    /// <summary>
    /// Switching as fast as the server allows, or faster, between every two moods: no two pulses, bright or dark, come
    /// within half a second of each other.
    /// </summary>
    [Test]
    public void SwitchingNeverPulsesFasterTest([Values(0.1, 0.4, 1.0, 1.3, 1.7, 2.6)] double every, [Values] bool soft)
    {
        const double step = 0.01;
        var all = Enum.GetValues<WGMoyoMood>();
        foreach (var first in all)
        {
            foreach (var second in all)
            {
                foreach (var third in all)
                {
                    var order = new[] { first, second, third };
                    var light = new WGMoyoMoodLight();
                    var levels = new List<float>();
                    for (var i = 0; i < 2000; i++)
                    {
                        var time = i * step;
                        levels.Add(light.Step(order[(int) (time / every) % order.Length], time, soft));
                    }

                    AssertSlow(levels, step, $"{first}, {second}, {third} every {every} s");
                }
            }
        }
    }

    /// <summary>A pulse cut short by a switch does not make the light jump.</summary>
    [Test]
    public void SwitchingFadesTest()
    {
        var light = new WGMoyoMoodLight();
        var last = light.Step(WGMoyoMood.Calm, 0, false);
        for (var time = 0.01; time < 6.0; time += 0.01)
        {
            var level = light.Step(time < 2.5 ? WGMoyoMood.Calm : WGMoyoMood.Sad, time, false);
            Assert.That(Math.Abs(level - last), Is.LessThan(0.02f), $"The light jumped at {time} s.");
            last = level;
        }

        Assert.That(last, Is.LessThan(0.45f), "The light never went over to the new mood.");
    }

    /// <summary>Fails if two peaks or two troughs that differ by a twentieth of full light are half a second apart or less.</summary>
    private static void AssertSlow(List<float> levels, double step, string what)
    {
        const float swing = 0.05f;
        const float same = 0.0001f;
        var peaks = new List<int>();
        var troughs = new List<int>();
        var rising = 0;
        int high = 0, low = 0;
        for (var i = 1; i < levels.Count; i++)
        {
            if (rising >= 0 && levels[i] > levels[high] + same)
                high = i;
            if (rising <= 0 && levels[i] < levels[low] - same)
                low = i;

            if (rising >= 0 && levels[i] < levels[high] - swing)
            {
                peaks.Add(high);
                rising = -1;
                low = i;
            }
            else if (rising <= 0 && levels[i] > levels[low] + swing)
            {
                troughs.Add(low);
                rising = 1;
                high = i;
            }
        }

        foreach (var turns in new[] { peaks, troughs })
        {
            for (var i = 1; i < turns.Count; i++)
                Assert.That((turns[i] - turns[i - 1]) * step, Is.GreaterThan(0.5), $"{what}: two pulses at {turns[i - 1] * step} and {turns[i] * step} s.");
        }
    }

    [Test]
    public void SoftenedPulsesAreFaintTest([ValueSource(nameof(Moods))] WGMoyoMood mood)
    {
        float Swing(bool soft)
        {
            var levels = Enumerable.Range(0, 1000).Select(i => WGMoyoMoodPattern.GetLevel(mood, i * 0.02, soft)).ToList();
            return levels.Max() - levels.Min();
        }

        Assert.That(Swing(true), Is.LessThan(Swing(false) * 0.5f));
    }

    [Test]
    public async Task MoodIsChosenAndReadTest()
    {
        await Server.WaitIdleAsync();
        var map = await CreateTestMap();
        var glow = Server.System<WGMoyoMoodGlowSystem>();
        var mood = Server.System<WGMoyoMoodSystem>();
        var torch = Server.System<UnpoweredFlashlightSystem>();
        EntityUid moyo = default, onlooker = default;
        await Server.WaitPost(() =>
        {
            moyo = SEntMan.SpawnAttachedTo("WGMobMoyo", map.GridCoords);
            onlooker = SEntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
        });
        await Pair.RunSeconds(1.5f);

        await Server.WaitAssertion(() =>
        {
            Entity<WGMoyoMoodGlowComponent> lights = (moyo, SEntMan.GetComponent<WGMoyoMoodGlowComponent>(moyo));
            Assert.That(glow.TrySetMood(lights, WGMoyoMood.Calm), "The Moyo could not pick a mood.");
            Assert.That(mood.IsShowing(lights), Is.False, "A mood shows with the lights off.");
            Assert.That(Look(moyo, onlooker), Does.Not.Contain(Words(moyo)), "A close look reads lights that are off.");

            torch.SetLight(moyo, true, quiet: true);
            Assert.That(mood.IsShowing(lights), "The mood does not show with the lights on.");
            Assert.That(Look(moyo, onlooker), Does.Contain(Words(moyo)), "A close look does not read the mood.");

            var stealth = SEntMan.AddComponent<StealthComponent>(moyo);
            Assert.That(stealth.Enabled, "The cloak is not on.");
            Assert.That(mood.IsShowing(lights), Is.False, "The mood shows through a cloak.");
            SEntMan.RemoveComponent<StealthComponent>(moyo);

            Assert.That(glow.TrySetMood(lights, WGMoyoMood.Danger), Is.False, "The mood changed twice in a moment.");
            Assert.That(lights.Comp.Mood, Is.EqualTo(WGMoyoMood.Calm));
        });

        await Pair.RunSeconds(1.5f);
        await Server.WaitAssertion(() =>
        {
            Entity<WGMoyoMoodGlowComponent> lights = (moyo, SEntMan.GetComponent<WGMoyoMoodGlowComponent>(moyo));
            Assert.That(lights.Comp.Mood, Is.EqualTo(WGMoyoMood.Calm), "The mood did not stay.");
            Server.System<StandingStateSystem>().Down(moyo);
            Assert.That(glow.TrySetMood(lights, WGMoyoMood.Danger), Is.False, "A Moyo that is down changed its mood.");
        });
    }

    [Test]
    public async Task EveryMoodHasItsWordsTest()
    {
        await Server.WaitIdleAsync();
        await Server.WaitAssertion(() =>
        {
            var loc = Server.ResolveDependency<ILocalizationManager>();
            Assert.Multiple(() =>
            {
                foreach (var mood in Enum.GetValues<WGMoyoMood>())
                {
                    var key = $"wg-moyo-mood-{mood.ToString().ToLowerInvariant()}";
                    Assert.That(loc.HasString(key), $"{mood} has no name.");
                    Assert.That(loc.HasString($"{key}-set"), $"{mood} has no words for the Moyo.");
                    Assert.That(mood == WGMoyoMood.Steady || loc.HasString($"{key}-examine"), $"{mood} has no words for a close look.");
                }
            });
        });
    }

    /// <summary>
    /// A mood set on the server reaches the client, whose drawing finds that Moyo: it dims for a sad one, goes dark
    /// under a cloak, swings less with Darken Bright Flashes, and burns evenly again once the mood is gone.
    /// </summary>
    [Test]
    public async Task ClientDrawsTheServersMoodTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var entMan = server.EntMan;
        var map = await CreateTestMap(pair);
        var glow = server.System<WGMoyoMoodGlowSystem>();
        var visuals = client.System<WGMoyoMoodGlowVisualsSystem>();
        var config = client.ResolveDependency<IConfigurationManager>();

        EntityUid moyo = default;
        await server.WaitPost(() =>
        {
            moyo = entMan.SpawnAttachedTo("WGMobMoyo", map.GridCoords);
            server.PlayerMan.SetAttachedEntity(pair.Player!, moyo);
            server.System<UnpoweredFlashlightSystem>().SetLight(moyo, true, quiet: true);
        });
        await pair.RunSeconds(1.5f);
        await SetMood(WGMoyoMood.Sad);

        EntityUid seen = default;
        await client.WaitAssertion(() =>
        {
            seen = pair.ToClientUid(moyo);
            Assert.That(client.EntMan.GetComponent<WGMoyoMoodGlowComponent>(seen).Mood, Is.EqualTo(WGMoyoMood.Sad), "The mood did not reach the client.");
            Assert.That(client.EntMan.GetComponent<PointLightComponent>(seen).Enabled, "The torch is not lit on the client.");
        });

        // A second and a half of fading, whatever the torch was at.
        await Frame();
        await pair.RunSeconds(1.5f);
        await Frame();
        await client.WaitAssertion(() => Assert.That(Energy(), Is.InRange(0.2f, 0.5f), "The client did not dim the sad Moyo's torch."));

        await server.WaitPost(() => entMan.AddComponent<StealthComponent>(moyo));
        await pair.RunTicksSync(10);
        await Frame();
        await client.WaitAssertion(() => Assert.That(Energy(), Is.Zero, "The torch shows through a cloak."));
        await server.WaitPost(() => entMan.RemoveComponent<StealthComponent>(moyo));
        await SetMood(WGMoyoMood.Steady);

        await Frame();
        await pair.RunSeconds(1.5f);
        await Frame();
        await client.WaitAssertion(() => Assert.That(Energy(), Is.EqualTo(1f).Within(0.001f), "The torch did not go back to burning evenly."));

        await SetMood(WGMoyoMood.Danger);
        await client.WaitAssertion(() =>
        {
            var comp = client.EntMan.GetComponent<WGMoyoMoodGlowComponent>(seen);
            var light = client.EntMan.GetComponent<PointLightComponent>(seen);
            var now = client.Timing.CurTime.TotalSeconds;

            float Swing()
            {
                // The first two seconds take in the fade.
                now += 2.0;
                visuals.Draw((seen, comp), light, now - 2.0);
                var levels = new List<float>();
                for (var i = 0; i < 1000; i++)
                {
                    now += 0.01;
                    visuals.Draw((seen, comp), light, now);
                    levels.Add(light.Energy);
                }

                return levels.Max() - levels.Min();
            }

            try
            {
                var full = Swing();
                Assert.That(full, Is.GreaterThan(0.5f), "The client did not blink for danger.");
                config.SetCVar(DarkFlashCVars.Enabled, true);
                Assert.That(Swing(), Is.LessThan(full * 0.5f), "Darken Bright Flashes did not soften the blinks.");
            }
            finally
            {
                config.SetCVar(DarkFlashCVars.Enabled, false);
            }
        });

        await pair.CleanReturnAsync();

        async Task SetMood(WGMoyoMood mood)
        {
            await server.WaitAssertion(() => Assert.That(
                glow.TrySetMood((moyo, entMan.GetComponent<WGMoyoMoodGlowComponent>(moyo)), mood), $"The Moyo could not pick {mood}."));
            await pair.RunTicksSync(10);
        }

        Task Frame() => client.WaitPost(() => visuals.FrameUpdate(0f));

        float Energy() => client.EntMan.GetComponent<PointLightComponent>(seen).Energy;
    }

    private string Look(EntityUid moyo, EntityUid onlooker)
    {
        return Server.System<ExamineSystemShared>().GetExamineText(moyo, onlooker).ToString();
    }

    private string Words(EntityUid moyo)
    {
        var loc = Server.ResolveDependency<ILocalizationManager>();
        return FormattedMessage.RemoveMarkupOrThrow(loc.GetString("wg-moyo-mood-calm-examine", ("target", Identity.Entity(moyo, SEntMan))));
    }
}