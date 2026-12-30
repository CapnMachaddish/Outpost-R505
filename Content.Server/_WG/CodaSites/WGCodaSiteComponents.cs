using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.CodaSites;

/// <summary>A Coda site's grid, so each site is placed once.</summary>
[RegisterComponent]
public sealed partial class WGCodaSiteGridComponent : Component
{
    [DataField(required: true)]
    public string Site = string.Empty;
}

/// <summary>Fallowstone's transponder: calls on one radio channel now and then, with its bearing and no range.</summary>
[RegisterComponent]
public sealed partial class WGFallowstoneBeaconComponent : Component
{
    [DataField]
    public TimeSpan Every = TimeSpan.FromMinutes(8);

    [DataField]
    public string Channel = "WGAsf";

    [ViewVariables]
    public TimeSpan Next;
}

/// <summary>The Lighthouse: calls "safe harbour" on the common channel now and then.</summary>
[RegisterComponent]
public sealed partial class WGLighthouseComponent : Component
{
    [DataField]
    public TimeSpan BeaconEvery = TimeSpan.FromMinutes(10);

    [ViewVariables]
    public TimeSpan NextBeacon;

    /// <summary>Players asleep aboard, so the keeper can greet them when they wake.</summary>
    [ViewVariables]
    public HashSet<EntityUid> Sleepers = new();

    /// <summary>The sweeping lamp in its tower, lit when the site is first seen.</summary>
    [ViewVariables]
    public EntityUid? Lamp;

    [ViewVariables]
    public TimeSpan NextBlink;
}

/// <summary>An anchor or stabiliser of the Lighthouse: nobody takes it, and whoever tries is sent to the Field of Dreams.</summary>
[RegisterComponent]
public sealed partial class WGLighthouseWardComponent : Component;

/// <summary>The Lighthouse's keeper: polite, and wrong in small ways. His round and talk are his WGCodaRoutine.</summary>
[RegisterComponent]
public sealed partial class WGLighthouseKeeperComponent : Component
{
    /// <summary>What the keeper gives each visitor once a round.</summary>
    [DataField]
    public Robust.Shared.Prototypes.EntProtoId Gift = "Flare";

    /// <summary>Drift his warm cup takes away.</summary>
    [DataField]
    public float Calm = 25f;

    [ViewVariables]
    public HashSet<Robust.Shared.Network.NetUserId> Given = new();
}

/// <summary>The Last Anchor: holds for a while, fails for a while, and presses Drift on everyone near while it fails.</summary>
[RegisterComponent]
public sealed partial class WGLastAnchorComponent : Component
{
    [DataField]
    public TimeSpan HoldTime = TimeSpan.FromMinutes(3);

    [DataField]
    public TimeSpan FailTime = TimeSpan.FromMinutes(1);

    [DataField]
    public float Range = 2000f;

    /// <summary>Drift given every few seconds to each player in range while it fails.</summary>
    [DataField]
    public float Drift = 2f;

    /// <summary>Seconds of holding a power cell buys; exotic matter buys three times as much.</summary>
    [DataField]
    public float FeedSeconds = 60f;

    /// <summary>How far ahead feeding can push the next failure.</summary>
    [DataField]
    public TimeSpan MaxAhead = TimeSpan.FromMinutes(10);

    /// <summary>How many times each visitor has fed it this round.</summary>
    [ViewVariables]
    public Dictionary<NetUserId, int> Fed = new();

    /// <summary>How long it holds after being fed back from failing.</summary>
    [ViewVariables]
    public TimeSpan? FedHold;

    [ViewVariables]
    public bool Holding = true;

    /// <summary>The site's fittings its failing put out, to be lit again when it catches.</summary>
    [ViewVariables]
    public List<EntityUid> Darkened = new();

    [ViewVariables]
    public TimeSpan NextSwitch;

    [ViewVariables]
    public TimeSpan NextDrift;
}

/// <summary>A Hospice cot: heals whoever lies on it, fully, for a price in Drift; the third visit brings the song.</summary>
[RegisterComponent]
public sealed partial class WGHospiceCotComponent : Component
{
    [DataField]
    public TimeSpan HealTime = TimeSpan.FromSeconds(10);

    [DataField]
    public float Drift = 25f;

    [DataField]
    public int SongOnVisit = 3;

    [ViewVariables]
    public EntityUid? Patient;

    [ViewVariables]
    public TimeSpan Since;

    [ViewVariables]
    public bool Treated;
}

/// <summary>A vine root in the Orchard, which grows vine towards anyone near.</summary>
[RegisterComponent]
public sealed partial class WGOrchardRootComponent : Component
{
    [DataField]
    public float Range = 12f;

    [DataField]
    public TimeSpan GrowEvery = TimeSpan.FromSeconds(20);

    [DataField]
    public int Cap = 120;

    [DataField]
    public EntProtoId Vine = "WGOrchardVine";

    [ViewVariables]
    public TimeSpan NextGrow;

    [ViewVariables]
    public List<EntityUid> Vines = new();

    /// <summary>What ripens on the vines, how often, and how many may hang at once.</summary>
    [DataField]
    public EntProtoId Fruit = "WGOrchardFruit";

    [DataField]
    public TimeSpan FruitEvery = TimeSpan.FromSeconds(75);

    [DataField]
    public int FruitCap = 6;

    [ViewVariables]
    public TimeSpan NextFruit;

    [ViewVariables]
    public List<EntityUid> Fruits = new();
}

/// <summary>A fruit of the Orchard: eaten, it quiets the head, and the vines come on faster for it.</summary>
[RegisterComponent]
public sealed partial class WGOrchardFruitComponent : Component
{
    [DataField]
    public float Calm = 15f;

    /// <summary>What the root's time between vines is multiplied by each time one is eaten.</summary>
    [DataField]
    public float Hastens = 0.8f;
}

/// <summary>A vine. Cut, it drops the bodies hanging from it.</summary>
[RegisterComponent]
public sealed partial class WGOrchardVineComponent : Component;

/// <summary>A body hanging from the vines, which rises as Remade when its vine is cut.</summary>
[RegisterComponent]
public sealed partial class WGOrchardHangedComponent : Component
{
    [DataField]
    public List<EntProtoId> Rises = new();
}

/// <summary>A rock in the Graveyard Field carved with the name of someone who died this round.</summary>
[RegisterComponent]
public sealed partial class WGGraveRockComponent : Component
{
    /// <summary>Drift tending this grave takes away.</summary>
    [DataField]
    public float Calm = 10f;

    [DataField]
    public int Index;

    [DataField]
    public float Drift = 20f;
}

/// <summary>The Waiting Room's board: it calls a player's number and their Drift spikes.</summary>
[RegisterComponent]
public sealed partial class WGWaitingBoardComponent : Component
{
    [DataField]
    public TimeSpan CallEvery = TimeSpan.FromMinutes(3);

    [DataField]
    public float Drift = 25f;

    [ViewVariables]
    public TimeSpan NextCall;

    [ViewVariables]
    public int Number;

    /// <summary>Everyone who has been aboard and taken a ticket; only they are ever called.</summary>
    [ViewVariables]
    public HashSet<NetUserId> Ticketed = new();

    /// <summary>Those whose number has come up and who haven't yet been seen.</summary>
    [ViewVariables]
    public HashSet<NetUserId> Called = new();

    /// <summary>Those the clerk has seen: they hold no ticket and are never given another.</summary>
    [ViewVariables]
    public HashSet<NetUserId> Seen = new();
}

/// <summary>The Waiting Room's clerk: whoever's number has been called can be seen, and is struck off the list.</summary>
[RegisterComponent]
public sealed partial class WGWaitingClerkComponent : Component
{
    /// <summary>Drift being seen takes away.</summary>
    [DataField]
    public float Calm = 20f;
}

/// <summary>The Broadcast Tower's transmitter: it replays the round's radio late, altered, on the common channel.</summary>
[RegisterComponent]
public sealed partial class WGBroadcastTowerComponent : Component
{
    [DataField]
    public TimeSpan Delay = TimeSpan.FromMinutes(20);

    [ViewVariables]
    public int Replayed;

    /// <summary>How long its switch holds it quiet, and how long before the switch will move again.</summary>
    [DataField]
    public TimeSpan MuteFor = TimeSpan.FromMinutes(10);

    [DataField]
    public TimeSpan MuteRest = TimeSpan.FromMinutes(30);

    /// <summary>Until when it sends nothing: what falls due meanwhile is lost.</summary>
    [ViewVariables]
    public TimeSpan MutedUntil;

    [ViewVariables]
    public TimeSpan NextMute;
}

/// <summary>The Broadcast Tower's switch: thrown, the mast is quiet for a while.</summary>
[RegisterComponent]
public sealed partial class WGBroadcastSwitchComponent : Component;

/// <summary>The Broadcast Tower's operator, who mutters what the mast has heard.</summary>
[RegisterComponent]
public sealed partial class WGTowerOperatorComponent : Component;

/// <summary>The Last Anchor's tender: he runs to it when it fails, and thanks whoever feeds it.</summary>
[RegisterComponent]
public sealed partial class WGLastAnchorTenderComponent : Component
{
    /// <summary>What he gives someone who has fed the anchor this many times.</summary>
    [DataField]
    public EntProtoId Reward = "WGMaterialExoticMatter1";

    [DataField]
    public int RewardAt = 3;
}

/// <summary>A Hospice cabinet of charts: everyone the cots have mended this round, and how often.</summary>
[RegisterComponent]
public sealed partial class WGHospiceLedgerComponent : Component;

/// <summary>Something brought aboard the Echo from outside: it isn't Echo matter and never crumbles.</summary>
[RegisterComponent]
public sealed partial class WGEchoForeignComponent : Component;

/// <summary>The Echo Station: Central, loaded again in the Coda and decayed once it is placed.</summary>
[RegisterComponent]
public sealed partial class WGEchoStationComponent : Component
{
    [DataField]
    public float DeadBulbs = 0.75f;

    [DataField]
    public int FleshKnots = 6;

    [DataField]
    public float Debris = 0.02f;

    [DataField]
    public int Echoes = 12;

    /// <summary>The fewest tiles between two figures, so they don't stand in a row.</summary>
    [DataField]
    public float Spacing = 4f;

    [DataField]
    public int Boards = 3;

    /// <summary>Drift given every five seconds to each player aboard.</summary>
    [DataField]
    public float Drift = 2f;

    /// <summary>The Echo's own sound, played to everyone aboard on a loop. Unset until the ambience is in.</summary>
    [DataField]
    public Robust.Shared.Audio.SoundSpecifier? Ambience;

    [DataField]
    public TimeSpan AmbienceEvery = TimeSpan.FromSeconds(60);

    [ViewVariables]
    public bool Decayed;

    [ViewVariables]
    public List<EntityUid> Flicker = new();

    [ViewVariables]
    public TimeSpan NextDrift;

    [ViewVariables]
    public TimeSpan NextAmbience;

    /// <summary>Seconds between the announcements nobody is making, least and most.</summary>
    [DataField]
    public int AnnounceMin = 150;

    [DataField]
    public int AnnounceMax = 320;

    /// <summary>Seconds between the moments every figure aboard turns to look, least and most.</summary>
    [DataField]
    public int StareMin = 360;

    [DataField]
    public int StareMax = 720;

    [ViewVariables]
    public TimeSpan NextAnnounce;

    [ViewVariables]
    public TimeSpan NextStare;

    [ViewVariables]
    public TimeSpan NextSweep;
}

/// <summary>
/// One of the Echo's figures, going through the motions of a shift years gone. Its round and talk are its
/// WGCodaRoutine.
/// </summary>
[RegisterComponent]
public sealed partial class WGEchoFigureComponent : Component
{
    /// <summary>Whether the Echo places this figure as it decays.</summary>
    [DataField]
    public bool Persona;

    /// <summary>Words in the names of the machines it would have worked at: it is put where one stood.</summary>
    [DataField]
    public List<string> Posts = new();
}

/// <summary>A noticeboard in the Echo, carrying this round's dead as news from long ago.</summary>
[RegisterComponent]
public sealed partial class WGEchoNewsBoardComponent : Component;

/// <summary>The Echo's dead anchor, which twitches whenever a real anchor falls.</summary>
[RegisterComponent]
public sealed partial class WGEchoAnchorComponent : Component
{
    [DataField]
    public float Drift = 5f;
}

/// <summary>Something from the Echo. Taken off its grid, it crumbles to dust after a while.</summary>
[RegisterComponent]
public sealed partial class WGEchoItemComponent : Component
{
    [DataField]
    public TimeSpan CrumbleAfter = TimeSpan.FromSeconds(30);

    [ViewVariables]
    public EntityUid Home;

    [ViewVariables]
    public TimeSpan? LeftAt;
}

/// <summary>A message the tower heard: who, what, when, in which language, and how it sounds to those without it.</summary>
public sealed record WGHeardMessage(string Speaker, string Message, TimeSpan When, NetUserId? User,
    Robust.Shared.Prototypes.ProtoId<Content.Shared._EinsteinEngines.Language.LanguagePrototype> Language, string Obscured);

/// <summary>A Hospice attendant, who speaks to the healed.</summary>
[RegisterComponent]
public sealed partial class WGHospiceAttendantComponent : Component;

/// <summary>Someone a Hospice cot has healed: it shows, a little.</summary>
[RegisterComponent]
public sealed partial class WGHospiceMarkComponent : Component;

/// <summary>What sings a site's piece of the Coda's song, from the middle of its grid.</summary>
[RegisterComponent]
public sealed partial class WGCodaSiteSingerComponent : Component
{
    /// <summary>How far its singers stand turned while nothing is wrong, 0 to 1.</summary>
    [DataField]
    public float Rest;

    /// <summary>How far something has turned them for now; null while nothing has.</summary>
    [ViewVariables]
    public float? Held;

    /// <summary>When that ends; null for until it is let go.</summary>
    [ViewVariables]
    public TimeSpan? Until;
}
