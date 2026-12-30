using System;
using System.Linq;
using Content.Client.UserInterface.Systems.Chat;
using Content.IntegrationTests.Pair;
using Content.IntegrationTests.Tests._WG.Genitals;
using Content.Server._WG.Intimacy;
using Content.Shared._WG.CCVar;
using Content.Shared._WG.Genitals;
using Content.Shared._WG.Genitals.Components;
using Content.Shared._WG.Genitals.Profile;
using Content.Shared._WG.Genitals.Systems;
using Content.Shared._WG.Intimacy;
using Content.Shared.Chat;
using Content.Shared.Verbs;
using Robust.Client.UserInterface;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Maths;
using Robust.Shared.Physics;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using static Content.IntegrationTests.Tests._WG.Genitals.GenitalTestHelpers;
using ClientPanel = Content.Client._WG.Intimacy.IntimacySystem;

namespace Content.IntegrationTests.Tests._WG.Intimacy;

/// <summary>What a paired scene needs beyond both players opting in.</summary>
internal sealed record SceneSetup
{
    public bool Positions { get; init; }
    public bool Continuity { get; init; }
    public bool Pairing { get; init; }
    public bool Reactions { get; init; }
    public bool Physiology { get; init; }
    public bool Equipment { get; init; }

    /// <summary>Turns admin logs on. No round runs, so they stay in the queue.</summary>
    public bool AdminLogs { get; init; }

    /// <summary>Makes both bodies fertile, which replaces their knotting settings.</summary>
    public bool Reproduction { get; init; }

    public ConceptionRoute Routes { get; init; } = ConceptionRoute.Vaginal;
    public bool CanBeKnotted { get; init; } = true;
    public int KnotSeconds { get; init; } = 30;
    public int ClimaxSeconds { get; init; } = 10;
    public string[] PlayerConsent { get; init; } = { "WGIntimacy", "WGIntimacyFluids", "WGIntimacyGear" };
    public string[] PartnerConsent { get; init; } = { "WGIntimacy", "WGIntimacyFluids", "WGIntimacyGear" };

    /// <summary>Last changes on the server before the session opens. Takes the partner's anatomy, then the player's.</summary>
    public Action<GenitalsComponent, GenitalsComponent> Prepare { get; init; }
}

/// <summary>A connected player (Target) in an open session with a dummy partner (Source), who opened it and leads.</summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public abstract class IntimacySceneTest
{
    internal static readonly Color Gentle = Color.FromHex("#B8ECF2");
    internal static readonly Color Normal = Color.FromHex("#F7B6CC");
    internal static readonly Color Strong = Color.FromHex("#A65EEA");

    protected const string Contact = "WGVaginalContact";

    protected TestPair Pair { get; private set; }
    protected ICommonSession Partner { get; private set; }
    protected EntityUid Source { get; private set; }
    protected EntityUid Target => Player.Body;
    private protected ConsentTestPlayer Player { get; private set; }

    protected IEntityManager Em => Pair.Server.EntMan;
    protected IConfigurationManager Cfg => Pair.Server.CfgMan;
    protected IntimacySystem Sessions => Em.System<IntimacySystem>();
    protected IntimacyFluidSystem Fluids => Em.System<IntimacyFluidSystem>();
    protected SharedArousalSystem Arousal => Em.System<SharedArousalSystem>();
    protected ILocalizationManager Loc => Pair.Server.ResolveDependency<ILocalizationManager>();
    protected ClientPanel Panel => Pair.Client.EntMan.System<ClientPanel>();
    protected IUserInterfaceManager Ui => Pair.Client.ResolveDependency<IUserInterfaceManager>();
    protected int Second => Pair.Server.Timing.TickRate;

    /// <summary>Open the session, run the scene, then restore every switch.</summary>
    private protected async Task Run(SceneSetup setup, Func<Task> scene)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings
        {
            Connected = true, Dirty = true, AdminLogsEnabled = setup.AdminLogs,
        });
        Pair = pair;
        Player = await GenitalConsentTestHelpers.AttachToNewBody(pair);
        Partner = await pair.Server.AddDummySession();
        try
        {
            await Open(setup);
            await scene();
        }
        finally
        {
            await pair.Server.WaitPost(() =>
            {
                Configure(new SceneSetup(), false);
                Cfg.SetCVar(WolfgateCVars.IntimacyNsfwEnabled, true);
            });
            await pair.Server.RemoveDummySession(Partner);
        }
        await pair.CleanReturnAsync();
    }

    private void Configure(SceneSetup setup, bool enabled)
    {
        Cfg.SetCVar(WolfgateCVars.IntimacyEnabled, enabled);
        Cfg.SetCVar(WolfgateCVars.IntimacyClimaxEnabled, enabled);
        Cfg.SetCVar(WolfgateCVars.IntimacyKnottingEnabled, enabled);
        Cfg.SetCVar(WolfgateCVars.IntimacyFluids, enabled);
        Cfg.SetCVar(WolfgateCVars.IntimacyKnottingSeconds, setup.KnotSeconds);
        Cfg.SetCVar(WolfgateCVars.IntimacyAutomaticClimaxSeconds, setup.ClimaxSeconds);
        Cfg.SetCVar(WolfgateCVars.IntimacyPositions, setup.Positions);
        Cfg.SetCVar(WolfgateCVars.IntimacyContinuity, setup.Continuity);
        Cfg.SetCVar(WolfgateCVars.IntimacyPairing, setup.Pairing);
        Cfg.SetCVar(WolfgateCVars.IntimacyReactions, setup.Reactions);
        Cfg.SetCVar(WolfgateCVars.IntimacyPhysiology, setup.Physiology);
        Cfg.SetCVar(WolfgateCVars.IntimacyEquipment, setup.Equipment);
        Cfg.SetCVar(WolfgateCVars.IntimacyReproductionEnabled, setup.Reproduction);
    }

    private async Task Open(SceneSetup setup)
    {
        await Pair.Server.WaitPost(() =>
        {
            Configure(setup, true);
            Source = GenitalConsentTestHelpers.SpawnPresentAdult(Em, Player.Map.GridCoords);
            Pair.Server.PlayerMan.SetAttachedEntity(Partner, Source);
        });
        await GenitalConsentTestHelpers.SetPlayerConsent(Pair, setup.PlayerConsent.Prepend(MasterToggle).ToArray());
        await Pair.Server.WaitAssertion(() =>
        {
            GrantConsent(Em, Source, setup.PartnerConsent);
            GenitalConsentTestHelpers.SetSsd(Em, Source, false);
            var a = SetMirror(Em, Source, penis: new GenitalOrganState { Shape = PenisHuman, Step = 1, LengthCm = 15 },
                testicles: new GenitalOrganState());
            var b = SetMirror(Em, Target, vagina: new GenitalOrganState { Shape = VaginaHuman, Step = 1 },
                womb: setup.Reproduction);
            a.SourceProfile = setup.Reproduction ? GenitalProfile.Empty.WithFertility(true, 100, ConceptionRoute.None)
                : GenitalProfile.Empty.WithKnotting(true, false);
            b.SourceProfile = setup.Reproduction ? GenitalProfile.Empty.WithFertility(true, 100, setup.Routes)
                : GenitalProfile.Empty.WithKnotting(false, setup.CanBeKnotted);
            setup.Prepare?.Invoke(a, b);
            Assert.That(Arousal.SetArousal((Source, a), 100), Is.True);

            ProtoId<IntimacyActionPrototype> id = Contact;
            var action = Pair.Server.ResolveDependency<IPrototypeManager>().Index(id);
            Assert.That(Sessions.Available(Source, Target, action), Is.True);
            Assert.That(Sessions.Available(Target, Source, action), Is.False);
            Assert.That(Sessions.Available(Source, Source, action), Is.False);
            Em.System<SharedVerbSystem>().ExecuteVerb(InviteVerb()!, Source, Target);
        });
        await WaitFor(() => Panel.IsOpen, "direct session");
        await Pair.Server.WaitAssertion(() => Assert.That(InviteVerb()!.Disabled, Is.True));
    }

    /// <summary>The partner's verb on the player, or null when it is hidden.</summary>
    protected Verb InviteVerb() => Em.System<SharedVerbSystem>().GetLocalVerbs(Target, Source, typeof(InteractionVerb))
        .SingleOrDefault(v => v.Text == Loc.GetString("wg-intimacy-verb"));

    protected Task WaitFor(Func<bool> condition, string what) =>
        GenitalConsentTestHelpers.WaitFor(Pair, condition, what);

    /// <summary>The same for what the real client shows, read on its own thread.</summary>
    protected async Task ClientWaitFor(Func<bool> condition, string what)
    {
        var met = false;
        for (var tick = 0; tick < 300 && !met; tick++)
        {
            await Pair.RunTicksSync(1);
            await Pair.Client.WaitPost(() => met = condition());
        }

        Assert.That(met, Is.True, what);
    }

    protected T Find<T>(string name) where T : Control => IntimacyTest.Find<T>(Ui, name);

    /// <summary>Handle a request from the partner on the server, without waiting for a result.</summary>
    protected Task Post(IntimacyRequest request) => Pair.Server.WaitPost(() => Sessions.Handle(Partner, request));

    /// <summary>Send a request from the partner and wait for the panel to change.</summary>
    protected async Task PartnerSends(IntimacyRequest request)
    {
        var revision = Panel.Revision;
        await Post(request);
        await WaitFor(() => Panel.Revision > revision, request.Command.ToString());
    }

    protected Task PartnerSends(IntimacyCommand command, string action = null, ConceptionRoute route = ConceptionRoute.None) =>
        PartnerSends(new IntimacyRequest(Panel.Revision, command, action, route));

    /// <summary>Send a request from the real client and wait for the panel to change.</summary>
    protected async Task PlayerSends(IntimacyRequest request)
    {
        var revision = Panel.Revision;
        await Pair.Client.WaitPost(() => Pair.Client.EntMan.EntityNetManager!.SendSystemNetworkMessage(request));
        await WaitFor(() => Panel.Revision > revision, request.Command.ToString());
    }

    protected Task PlayerSends(IntimacyCommand command, string action = null) =>
        PlayerSends(new IntimacyRequest(Panel.Revision, command, action));

    /// <summary>Send a request from the partner that must change nothing.</summary>
    protected async Task Rejects(IntimacyRequest request, string why)
    {
        var revision = Panel.Revision;
        await Post(request);
        await Pair.RunTicksSync(6);
        Assert.That(Panel.Revision, Is.EqualTo(revision), why);
    }

    protected bool Joined() => Em.TryGetComponent<JointComponent>(Source, out var joints)
        && joints.GetJoints.Values.Any(joint => joint.BodyBUid == Target || joint.BodyAUid == Target);

    protected byte ArousalOf(EntityUid body) => Em.GetComponent<GenitalsComponent>(body).Arousal;

    /// <summary>Session lines in the client's chat. Client thread only.</summary>
    protected int SceneLines() => Ui.GetUIController<ChatUIController>().History.Count(entry =>
        entry.Msg.Channel == ChatChannel.Emotes && (entry.Msg.Message == Loc.GetString("wg-intimacy-chat-private")
            || entry.Msg.Message == Loc.GetString("wg-intimacy-share-active")));

    /// <summary>Chat lines containing this text. Client thread only.</summary>
    protected int LinesWith(string text) => Ui.GetUIController<ChatUIController>().History
        .Count(entry => entry.Msg.WrappedMessage.Contains(text));
}
