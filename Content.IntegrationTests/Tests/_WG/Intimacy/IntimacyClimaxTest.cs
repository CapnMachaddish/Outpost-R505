using System.Linq;
using Content.Server._WG.Intimacy;
using Content.IntegrationTests.Tests._WG.Genitals;
using Content.Shared._WG.Genitals;
using Content.Shared._WG.Intimacy;
using Content.Shared.Damage.Systems;
using Robust.Client.UserInterface;
using static Content.IntegrationTests.Tests._WG.Genitals.GenitalTestHelpers;

namespace Content.IntegrationTests.Tests._WG.Intimacy;

/// <summary>The automatic countdown at full pleasure, and the ways to steer it.</summary>
[TestFixture]
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public sealed class IntimacyClimaxTest : IntimacySceneTest
{
    private static readonly string[] Consent = { "WGIntimacy", "WGIntimacyFluids", "WGReproduction" };

    private static readonly SceneSetup Setup = new()
    {
        Continuity = true, Reproduction = true, ClimaxSeconds = 2, PlayerConsent = Consent, PartnerConsent = Consent,
    };

    /// <summary>Start with the partner at full pleasure and run half of the countdown.</summary>
    private async Task Begin(bool reverse = false)
    {
        await Pair.Server.WaitPost(() => Sessions.Pleasure(Source)!.Adjust(10000));
        if (reverse)
            await PlayerSends(IntimacyCommand.Start, "WGRideVaginal");
        else
            await PartnerSends(IntimacyCommand.Start, Contact);
        await Pair.RunTicksSync(Second);
        await StillWaiting();
    }

    private Task StillWaiting() =>
        Pair.Server.WaitAssertion(() => Assert.That(ArousalOf(Source), Is.EqualTo(100)));

    private async Task CheckFinished(bool conceived, bool both = false)
    {
        await Pair.RunTicksSync(2 * Second);
        await Pair.Server.WaitAssertion(() =>
        {
            Assert.That(ArousalOf(Source), Is.EqualTo(50));
            Assert.That(Sessions.Pleasure(Source)!.Value, Is.Zero);
            Assert.That(Em.HasComponent<PrivatePregnancyComponent>(Target), Is.EqualTo(conceived));
            var fluid = Em.GetComponent<PrivateFluidComponent>(Target);
            Assert.That(fluid.Routes, Is.EqualTo(ConceptionRoute.Vaginal));
            Assert.That(fluid.Internal.Volume.Int(), Is.EqualTo(5));
            Assert.That(fluid.Stained, Is.EqualTo(both));
            if (!both)
                return;
            Assert.That(ArousalOf(Target), Is.EqualTo(50));
            Assert.That(Sessions.Pleasure(Target)!.Value, Is.Zero);
        });
    }

    [TestCase(false)]
    [TestCase(true)]
    public Task FollowsTheAction(bool reverse) => Run(Setup, async () =>
    {
        await Begin(reverse);
        await CheckFinished(conceived: true);
    });

    [Test]
    public Task PauseStopsTheCountdown() => Run(Setup, async () =>
    {
        await Begin();
        await PlayerSends(IntimacyCommand.Pause);
        await Pair.RunTicksSync(3 * Second);
        await Pair.Server.WaitAssertion(() => Assert.That(Em.HasComponent<PrivateFluidComponent>(Target), Is.False));
        await PlayerSends(IntimacyCommand.Resume);
        await Pair.RunTicksSync(Second);
        await StillWaiting();
        await CheckFinished(conceived: true);
    });

    [Test]
    public Task WithdrawnReproductionConsent() => Run(Setup, async () =>
    {
        await Begin();
        await GenitalConsentTestHelpers.SetPlayerConsent(Pair, MasterToggle, "WGIntimacy", "WGIntimacyFluids");
        await CheckFinished(conceived: false);
    });

    [Test]
    public Task OtherConceptionRoute() => Run(Setup with { Routes = ConceptionRoute.Oral }, async () =>
    {
        await Begin();
        await CheckFinished(conceived: false);
    });

    [Test]
    public Task BothAtOnce() => Run(Setup with
    {
        Prepare = (_, player) => Assert.That(Arousal.SetArousal((Target, player), 100), Is.True),
    }, async () =>
    {
        await Pair.Server.WaitPost(() => Sessions.Pleasure(Target)!.Adjust(10000));
        await Begin();
        await CheckFinished(conceived: true, both: true);
    });

    [Test]
    public Task ManualChoiceReplacesTheCountdown() => Run(Setup, async () =>
    {
        await Begin();
        await PartnerSends(IntimacyCommand.Climax);
        await Pair.RunTicksSync(2 * Second);
        await Pair.Server.WaitAssertion(() =>
        {
            Assert.That(ArousalOf(Source), Is.EqualTo(50));
            Assert.That(Sessions.Pleasure(Source)!.Value, Is.Zero);
            Assert.That(Em.HasComponent<PrivatePregnancyComponent>(Target), Is.False);
            Assert.That(Em.HasComponent<PrivateFluidComponent>(Target), Is.False);
            Assert.That(Em.GetComponent<PrivateFluidComponent>(Source).BodyStain, Is.Not.Null);
        });
    });

    [Test]
    public Task SavedDestination() => Run(Setup, async () =>
    {
        await Begin();
        await Post(new IntimacyRequest(Panel.Revision, IntimacyCommand.SetFinish,
            finish: new InteractionFinish(IntimacyCommand.FinishExternal)));
        await Pair.RunTicksSync(3 * Second);
        var going = 0;
        await Pair.Server.WaitAssertion(() =>
        {
            Assert.That(Em.HasComponent<PrivatePregnancyComponent>(Target), Is.False);
            var fluid = Em.GetComponent<PrivateFluidComponent>(Target);
            Assert.That(fluid.BodyStain, Is.Not.Null);
            Assert.That(fluid.Internal.Volume.Int(), Is.Zero);
            Sessions.Pleasure(Target)!.Adjust(5000);
            going = Sessions.Pleasure(Target)!.Value;
        });
        await Pair.RunTicksSync(2 * Second);
        await Pair.Server.WaitAssertion(() => Assert.That(Sessions.Pleasure(Target)!.Value, Is.GreaterThan(going),
            "The action continues for the partner."));
    });

    [Test]
    public Task HoldBackDelaysTheCountdown() => Run(Setup, async () =>
    {
        await Begin();
        await Pair.Server.WaitAssertion(() =>
        {
            var stamina = Em.System<StaminaSystem>();
            var before = stamina.GetStaminaDamage(Source);
            var request = new IntimacyRequest(Panel.Revision, IntimacyCommand.HoldBack);
            Sessions.Handle(Partner, request);
            Sessions.Handle(Partner, request);
            Assert.That(stamina.GetStaminaDamage(Source), Is.EqualTo(before + 10).Within(1f), "One delay a second.");
        });
        await Pair.RunTicksSync(3 * Second);
        await Pair.Server.WaitAssertion(() => Assert.That(Sessions.Pleasure(Source)!.Value, Is.EqualTo(100)));
        await Pair.RunTicksSync(4 * Second);
        await Pair.Server.WaitAssertion(() => Assert.That(Sessions.Pleasure(Source)!.Value, Is.LessThan(100)));
    });

    [Test]
    public Task Together() => Run(Setup, async () =>
    {
        await Begin();
        await PartnerSends(IntimacyCommand.Climax);
        await Pair.Server.WaitPost(() => Sessions.Pleasure(Target)!.Adjust(10000));
        await PlayerSends(IntimacyCommand.Climax);
        await Pair.Client.WaitAssertion(() =>
        {
            Assert.That(LinesWith("climax together"), Is.Positive);
            Assert.That(IntimacyTest.Descendants(Ui.WindowRoot.Children.Single(c => c.Name == "PrivateInteraction"))
                .Any(c => c.Name == "DecisionStop"), Is.False, "A shared climax closes the scene.");
        });
    });
}
