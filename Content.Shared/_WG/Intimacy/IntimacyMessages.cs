using Content.Shared._Common.Consent;
using Content.Shared._WG.Genitals;
using Content.Shared._WG.InnateOrgans;
using Content.Shared._WG.Scents;
using Robust.Shared.Configuration;
using Robust.Shared.Prototypes;
using Robust.Shared.Map;
using Robust.Shared.Serialization;
using Robust.Shared.Utility;

namespace Content.Shared._WG.Intimacy;

/// <summary>Only the incoming category mask is shared with the server.</summary>
[CVarDefs]
public sealed class InteractionPreferences
{
    /// <summary>One bit per blocked category, indexed by IntimacyGroup.</summary>
    public static readonly CVarDef<int> BlockedGroups =
        CVarDef.Create("wg.interaction_boundaries", 0, CVar.ARCHIVE | CVar.CLIENT | CVar.REPLICATED);

    /// <summary>Private world tint, soft focus and release colour.</summary>
    public static readonly CVarDef<bool> ScreenEffects =
        CVarDef.Create("wg.interaction_screen_effects", true, CVar.ARCHIVE | CVar.CLIENTONLY);

    /// <summary>Whether actions this player starts go on until stopped, or end after one beat.</summary>
    public static readonly CVarDef<bool> Repeat =
        CVarDef.Create("wg.interaction_repeat", true, CVar.ARCHIVE | CVar.CLIENTONLY);

    /// <summary>Whether a partner may change the pace and strength of an action this player started.</summary>
    public static readonly CVarDef<bool> PartnerTune =
        CVarDef.Create("wg.interaction_partner_tune", true, CVar.ARCHIVE | CVar.CLIENT | CVar.REPLICATED);

    /// <summary>Local list of starred prototype IDs.</summary>
    public static readonly CVarDef<string> Favorites =
        CVarDef.Create("wg.interaction_favorites", string.Empty, CVar.ARCHIVE | CVar.CLIENTONLY);
}

/// <summary>Panel sections, displayed by rank. Values are saved boundary bits, so only append new ones.</summary>
[Serializable, NetSerializable]
public enum IntimacyGroup : byte
{
    Affection = 0, Touch = 1, Intimate = 2, Internal = 3, Aftercare = 4, Friendly = 5,
}

/// <summary>Kind of contact, which picks the written line for each pace and intensity.</summary>
public enum InteractionFlavor : byte
{
    Hold, Kiss, Stroke, Massage, Dance, Tap, Buzz, Impact, Mouth, Hands, Body, Hug, Pat, Greet, Play,
}

public static class IntimacyGroups
{
    /// <summary>Display order, from the most casual section.</summary>
    public static int Rank(this IntimacyGroup group) => group == IntimacyGroup.Friendly ? 0 : (int) group + 1;
}

/// <summary>Frequency of an action's effects.</summary>
[Serializable, NetSerializable]
public enum InteractionPace : byte
{
    Steady, Slow, Quick,
}

/// <summary>Strength of each effect, independent of the action frequency.</summary>
[Serializable, NetSerializable]
public enum InteractionIntensity : byte
{
    Normal, Gentle, Strong,
}

/// <summary>Access required on one participant, relative to the action initiator.</summary>
public enum ContactSite : byte
{
    None, Mouth, Chest, Groin, Penis, Vagina, Rear, Ears, Tail, Wings,
    Horns, Antennae, Fur, Scales, Feathers, Fins, Mandibles, Slime, Synthetic, Feet, Paws,
}

/// <summary>Motion and sound family shared by related actions.</summary>
[Serializable, NetSerializable]
public enum InteractionStyle : byte
{
    Hold, Kiss, Stroke, Massage, Rock, Glide, Tap, Pulse, Buzz, Chime,
}

/// <summary>Extra conditions checked on discovery, start and each tick.</summary>
public enum InteractionPose : byte
{
    Any, Seated, Resting, Standing, Elevated, SeatedPartner, RestingPartner,
}

/// <summary>Gear required by an interaction.</summary>
[Serializable, NetSerializable]
public enum InteractionGear : byte
{
    None, Wand, Beads, Brush, Belt, Key, Bell, Paddle, Flogger, Bullet, Probe, Roller,
}

/// <summary>An organ picked in the character studio that an interaction is done with.</summary>
public enum InteractionOrgan : byte
{
    None, Gland, Tail, Maw, Tongue, Musk, Ovipositor, Gaze, Fangs, Producer,
}

/// <summary>Who carries the eggs that an action brings out.</summary>
public enum EggCarrier : byte
{
    None, Lead, Partner,
}

/// <summary>What a hypnotist can tell a partner who is under their gaze.</summary>
[Serializable, NetSerializable]
public enum TranceOrder : byte
{
    None, Still, Beg, Hold, Come,
}

/// <summary>A selectable action and its server-side requirements.</summary>
[Prototype("wgIntimacyAction")]
public sealed partial class IntimacyActionPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>Label for the action and its preview.</summary>
    [DataField(required: true)]
    public LocId Name;

    /// <summary>Base gain per action interval. Intimate actions also build pleasure, up to <see cref="PleasureLimit"/>.</summary>
    [DataField]
    public int Gain;

    /// <summary>Panel section.</summary>
    [DataField]
    public IntimacyGroup Group;

    /// <summary>Access needed on the player offering the action.</summary>
    [DataField]
    public ContactSite Source;

    /// <summary>Access needed on the other player.</summary>
    [DataField]
    public ContactSite Target;

    /// <summary>Restricts internal outcomes to the current route and direction.</summary>
    [DataField]
    public ConceptionRoute Route;

    /// <summary>Enables climax for participants with accessible anatomy.</summary>
    [DataField]
    public bool Intimate;

    /// <summary>How far its receiver's pleasure can go, for one that doesn't follow from where they are touched.</summary>
    [DataField("pleasure")] public int? PleasureOverride;

    /// <summary>Whether to offer this action alone.</summary>
    [DataField]
    public bool Solo;

    /// <summary>Optional different gain for the initiator of a paired action.</summary>
    [DataField] public int? LeadGain;

    /// <summary>Base duration in 200 ms steps.</summary>
    [DataField] public int Ticks = 5;

    /// <summary>Stamina spent by the person performing the action.</summary>
    [DataField] public int Effort;

    /// <summary>Stamina spent by the receiving participant.</summary>
    [DataField] public int PartnerEffort;

    /// <summary>Asphyxiation dealt per beat to the participant whose mouth is used. Only applies to the oral route.</summary>
    [DataField] public float Airloss;

    /// <summary>Family driving the movement, sounds and private reaction text.</summary>
    [DataField] public InteractionStyle Style;

    /// <summary>Required posture relative to the initiator.</summary>
    [DataField] public InteractionPose Pose;

    /// <summary>A required paired stance, also shown in the preview.</summary>
    [DataField] public PairPose Stance;

    /// <summary>Require the extended species interaction flag.</summary>
    [DataField] public bool SpeciesAction;

    /// <summary>Held tool or worn accessory needed to perform this action.</summary>
    [DataField] public InteractionGear Gear;

    /// <summary>Picked organ the initiator does it with.</summary>
    [DataField] public InteractionOrgan Organ;

    /// <summary>Picked organ of the other participant that it is about.</summary>
    [DataField] public InteractionOrgan TargetOrgan;

    /// <summary>How the initiator's gland has to reach the partner, which follows from the part it is in. Doses them once.</summary>
    [DataField] public WGStrike? Dose;

    /// <summary>Lays a clutch in the partner, spread over its full duration.</summary>
    [DataField] public bool Eggs;

    /// <summary>Whose eggs it brings out, one every few seconds, until none are left.</summary>
    [DataField] public EggCarrier Births;

    /// <summary>One of the two drinks what the other's producer gland makes, a little at a time.</summary>
    [DataField] public bool Nurses;

    /// <summary>Only for a partner stuck in silk.</summary>
    [DataField] public bool Webbed;

    /// <summary>Whether it can also go on beside another action, as a tail can.</summary>
    [DataField] public bool Side;

    /// <summary>The one with the fangs drinks the other's blood, a little at a time, for as long as there is some to spare.</summary>
    [DataField] public bool Drinks;

    /// <summary>A further opt-in the partner needs, checked for as long as the action runs.</summary>
    [DataField] public ProtoId<ConsentTogglePrototype>? Consent;

    /// <summary>Scent that each beat leaves on the partner.</summary>
    [DataField] public ProtoId<WGScentNotePrototype>? Scent;

    /// <summary>The recipient supplies the penetrating organ on a reversed action.</summary>
    [DataField] public bool Reverse;

    /// <summary>Whether this particular action supports attachment.</summary>
    [DataField] public bool Knot;

    /// <summary>Seconds before the action ends by itself. Short gestures use a few.</summary>
    [DataField] public int Duration = 180;

    /// <summary>Whether it goes on until stopped. Shorter ones end by themselves, repeated or not.</summary>
    public bool Sustained => Duration >= 180;

    /// <summary>Overrides the flavor derived from the group and style.</summary>
    [DataField("flavor")] public InteractionFlavor? FlavorOverride;

    /// <summary>Overrides the derived sound.</summary>
    [DataField("sound")] public InteractionSound? SoundOverride;

    /// <summary>The highest pleasure from play that can't finish anyone, such as with breasts or a paddle.</summary>
    public const int TeasePleasure = 70;

    /// <summary>
    /// How far this can take one side's pleasure: all the way where their own sex is used, part of the way for their breasts,
    /// and nowhere for whoever only does it with a hand or a mouth. They still get aroused.
    /// </summary>
    public int PleasureLimit(bool lead)
    {
        if (!Intimate)
            return 0;
        if (!lead && PleasureOverride is { } limit)
            return limit;
        if ((lead ? Organ : TargetOrgan) is InteractionOrgan.Ovipositor or InteractionOrgan.Maw)
            return 100;

        return (lead ? Source : Target) switch
        {
            ContactSite.Groin or ContactSite.Penis or ContactSite.Vagina or ContactSite.Rear => 100,
            ContactSite.Chest => TeasePleasure,
            _ => 0,
        };
    }

    /// <summary>How far it can take the pleasure of someone doing it alone.</summary>
    public int SoloPleasureLimit => PleasureOverride ?? Math.Max(PleasureLimit(true), PleasureLimit(false));

    /// <summary>Whether pace and intensity apply. Aftercare keeps its own calm rhythm.</summary>
    public bool Tunable => Group != IntimacyGroup.Aftercare;

    private bool Heated => Group is IntimacyGroup.Intimate or IntimacyGroup.Internal;

    public InteractionFlavor Flavor => FlavorOverride ?? this switch
    {
        { Gear: InteractionGear.Paddle } or { Gear: InteractionGear.Flogger, Style: InteractionStyle.Tap } => InteractionFlavor.Impact,
        { Gear: InteractionGear.Bullet or InteractionGear.Wand } or { Style: InteractionStyle.Buzz } => InteractionFlavor.Buzz,
        { Heated: true, Source: ContactSite.Mouth } or { Heated: true, Route: ConceptionRoute.Oral } => InteractionFlavor.Mouth,
        { Heated: true, Route: not ConceptionRoute.None } => InteractionFlavor.Body,
        { Heated: true, Source: ContactSite.Groin or ContactSite.Penis or ContactSite.Vagina } => InteractionFlavor.Body,
        { Heated: true } => InteractionFlavor.Hands,
        { Style: InteractionStyle.Hold } => InteractionFlavor.Hold,
        { Style: InteractionStyle.Kiss } => InteractionFlavor.Kiss,
        { Style: InteractionStyle.Massage } => InteractionFlavor.Massage,
        { Style: InteractionStyle.Rock or InteractionStyle.Chime } => InteractionFlavor.Dance,
        { Style: InteractionStyle.Tap } => InteractionFlavor.Tap,
        _ => InteractionFlavor.Stroke,
    };

    /// <summary>Line for this contact at a given rhythm. The default rhythm only needs one after a change.</summary>
    public string MannerKey(InteractionPace pace, InteractionIntensity intensity) =>
        $"wg-intimacy-manner-{Flavor}-{pace}-{intensity}";

    /// <summary>Extra line for a rhythm that differs from the default.</summary>
    public string? Manner(InteractionPace pace, InteractionIntensity intensity) =>
        !Tunable || pace == InteractionPace.Steady && intensity == InteractionIntensity.Normal
            ? null : MannerKey(pace, intensity);

    /// <summary>Select a sound independently of movement. A shared pose does not imply the same contact.</summary>
    public InteractionSound Sound => SoundOverride ?? this switch
    {
        { Gear: InteractionGear.Paddle } => InteractionSound.Spank,
        { Gear: InteractionGear.Flogger, Style: InteractionStyle.Tap } => InteractionSound.Lash,
        { Gear: InteractionGear.Brush or InteractionGear.Flogger } => InteractionSound.Brush,
        { Gear: InteractionGear.Bullet or InteractionGear.Wand } or { Style: InteractionStyle.Buzz } => InteractionSound.Motor,
        { Gear: InteractionGear.Probe or InteractionGear.Beads } => InteractionSound.Pulse,
        { Gear: InteractionGear.Roller } => InteractionSound.Rub,
        { Style: InteractionStyle.Chime } => InteractionSound.Chime,
        { Source: ContactSite.Wings } or { Target: ContactSite.Feathers, Style: InteractionStyle.Hold or InteractionStyle.Tap }
            => InteractionSound.Wings,
        { Target: ContactSite.Slime } => InteractionSound.Gel,
        { Source: ContactSite.Synthetic, Target: ContactSite.Synthetic } => InteractionSound.Link,
        { Source: ContactSite.Mandibles, Target: ContactSite.Mandibles } => InteractionSound.Click,
        { Style: InteractionStyle.Tap, Target: ContactSite.Horns or ContactSite.Antennae } => InteractionSound.Tap,
        { Route: ConceptionRoute.Oral } => InteractionSound.Oral,
        { Route: not ConceptionRoute.None } => InteractionSound.Inner,
        { Source: ContactSite.Mouth, Group: IntimacyGroup.Intimate, Target: ContactSite.Penis or ContactSite.Groin } => InteractionSound.Oral,
        { Source: ContactSite.Mouth, Group: IntimacyGroup.Intimate } => InteractionSound.Lick,
        { Style: InteractionStyle.Kiss } => InteractionSound.Kiss,
        { Group: IntimacyGroup.Internal, Style: InteractionStyle.Pulse } => InteractionSound.Pulse,
        { Group: IntimacyGroup.Intimate, Source: ContactSite.None, Target: ContactSite.Vagina } => InteractionSound.Slick,
        { Group: IntimacyGroup.Intimate, Source: ContactSite.None, Target: ContactSite.Groin
            or ContactSite.Penis } => InteractionSound.Manual,
        { Group: IntimacyGroup.Intimate, Source: ContactSite.Groin or ContactSite.Penis or ContactSite.Vagina,
            Style: InteractionStyle.Glide or InteractionStyle.Hold } => InteractionSound.Grind,
        { Group: IntimacyGroup.Intimate, Source: ContactSite.Groin or ContactSite.Penis
            or ContactSite.Vagina } => InteractionSound.Outer,
        { Group: IntimacyGroup.Intimate, Target: ContactSite.Chest } => InteractionSound.Skin,
        { Style: InteractionStyle.Massage } => InteractionSound.Rub,
        _ => InteractionSound.Default,
    };

    /// <summary>Apply a consistent intensity multiplier to both roles.</summary>
    public float Cost(InteractionIntensity intensity, bool recipient)
    {
        var effort = recipient ? PartnerEffort : Effort;
        return effort * Strength(intensity);
    }

    /// <summary>Asphyxiation per beat at this intensity.</summary>
    public float AirlossAt(InteractionIntensity intensity) =>
        Route == ConceptionRoute.Oral ? Airloss * Strength(intensity) : 0;

    private static float Strength(InteractionIntensity intensity) => intensity switch
    {
        InteractionIntensity.Gentle => 0.5f,
        InteractionIntensity.Strong => 1.5f,
        _ => 1f,
    };

    /// <summary>Round to whole server checks so the preview and the simulation agree.</summary>
    public int Interval(InteractionPace pace) => Math.Max(2, (Ticks * PeriodMs(pace) + 500) / 1000) * 200;

    /// <summary>Shared by the preview and the server tick. Neutral actions stay neutral.</summary>
    public int GainAt(InteractionIntensity intensity, bool lead = false)
    {
        var gain = lead ? LeadGain ?? Gain : Gain;
        if (gain == 0)
            return 0;

        return intensity switch
        {
            InteractionIntensity.Gentle => Math.Max(1, gain - 1),
            InteractionIntensity.Strong => gain + 1,
            _ => gain,
        };
    }

    /// <summary>Keep these periods aligned with the server's 200 ms interaction checks.</summary>
    public static int PeriodMs(InteractionPace pace) => pace switch
    {
        InteractionPace.Slow => 2000,
        InteractionPace.Quick => 800,
        _ => 1000,
    };
}

/// <summary>A climax outcome. None keeps the automatic destination.</summary>
[Serializable, NetSerializable]
public readonly record struct InteractionFinish(IntimacyCommand Command,
    ConceptionRoute Route = ConceptionRoute.None, NetEntity Vessel = default);

/// <summary>Stop, Settle, End, Block and Unblock can also use an earlier revision from the same session.</summary>
[Serializable, NetSerializable]
public enum IntimacyCommand : byte
{
    None = 0, End, Block, Start, Settle, Stop, Pause, Resume, Tune, SetRepeat, Arrange, Position,
    SetHold, ReleaseHold, ReleaseStance, SetLayer, Discreet, ShareNearby, UnshareNearby,
    Climax, SelfFace, FinishOnFloor, FillVessel, FinishExternal, FinishFace, FinishInternal, FinishConceive, FinishEggs,
    SetFinish, HoldBack, ToggleKnot, AttachedTouch, AttachedRest,
    Wipe, ReleaseFluid, ClearPregnancy, Lock, Unlock, UnlockPartner, SafetyRelease,
    StartSide, StopSide, Order, Unblock,
}

/// <summary>Which participant draws in front on both clients, relative to the viewer.</summary>
[Serializable, NetSerializable]
public enum InteractionLayer : byte
{
    Automatic, Self, Partner,
}

/// <summary>Persistent positioning independent of the current action and its leader.</summary>
[Serializable, NetSerializable]
public enum PartnerHold : byte
{
    None, WallSlam, NeckLift, Lap, Cradle, Piggyback, Nestle,
}

/// <summary>Self-directed transitions. Furniture is selected and checked on the server.</summary>
[Serializable, NetSerializable]
public enum PositionChange : byte
{
    Stand, Lie, Sit, Bed, Table, Leave, Recline,
}

/// <summary>Visible posture during a session.</summary>
[Serializable, NetSerializable]
public enum InteractionPosture : byte
{
    Standing, Lying, Seated, Reclining, Elevated,
}

/// <summary>The server binds the revision to a private session.</summary>
[Serializable, NetSerializable]
public sealed class IntimacyRequest(int revision, IntimacyCommand command, string? action = null,
    ConceptionRoute route = ConceptionRoute.None, InteractionPace pace = InteractionPace.Steady,
    InteractionIntensity intensity = InteractionIntensity.Normal,
    PositionChange position = PositionChange.Stand, GenitalSlotFlags focus = GenitalSlotFlags.None,
    GenitalSlotFlags partnerFocus = GenitalSlotFlags.None, NetEntity vessel = default,
    PairPose stance = PairPose.Free, bool embrace = false,
    PartnerHold hold = PartnerHold.None, InteractionLayer layer = InteractionLayer.Automatic,
    InteractionFinish finish = default, bool once = false, TranceOrder order = TranceOrder.None,
    int block = 0) : EntityEventArgs
{
    public readonly int Revision = revision;
    public readonly IntimacyCommand Command = command;
    public readonly string? Action = action;
    public readonly ConceptionRoute Route = route;
    public readonly InteractionPace Pace = pace;
    public readonly InteractionIntensity Intensity = intensity;
    public readonly PositionChange Position = position;
    public readonly GenitalSlotFlags Focus = focus;
    public readonly GenitalSlotFlags PartnerFocus = partnerFocus;
    public readonly NetEntity Vessel = vessel;
    public readonly PairPose Stance = stance;
    public readonly bool Embrace = embrace;
    public readonly PartnerHold Hold = hold;
    public readonly InteractionLayer Layer = layer;
    public readonly InteractionFinish Finish = finish;
    public readonly bool Once = once;
    public readonly TranceOrder Order = order;

    /// <summary>The <see cref="BlockedPlayer.Id"/> to unblock.</summary>
    public readonly int Block = block;
}

/// <summary>Phases of a private session as seen by one participant.</summary>
[Serializable, NetSerializable]
public enum IntimacyPhase : byte
{
    Closed, Idle, Active, Attached,
}

/// <summary>Private snapshot sent only to the participant whose controls it describes.</summary>
[Serializable, NetSerializable]
public sealed class IntimacyView : EntityEventArgs
{
    /// <summary>The <see cref="Notice"/> that names whoever last changed the pace and strength.</summary>
    public const string TunedNotice = "wg-intimacy-tuned";

    public int Revision;
    public IntimacyPhase Phase;
    public string Viewer = string.Empty;
    public string Partner = string.Empty;
    public bool NoticeFromPartner;
    public bool Solo;
    public bool PartnerInitiated;
    public string? Action;
    /// <summary>Null when the list is the same as in the previous snapshot.</summary>
    public string[]? Choices;
    /// <summary>Seconds until this player may start again after their partner stopped.</summary>
    public int WaitSeconds;
    public byte Arousal;
    public byte Pleasure;
    public bool Released;
    public int ArousalSensitivity = 100;
    public int Stamina = -1;
    public int RecoverySeconds;
    public InteractionIntensity PreferredIntensity;
    public int Sensitivity = 100;
    public int Reserve;
    public int Capacity = -1;
    public InteractionPosture? Posture;
    public InteractionPosture PartnerPosture;
    public PositionChange[] Positions = Array.Empty<PositionChange>();
    public NetEntity Self;
    public NetEntity PartnerBody;
    public TimeSpan Started;
    public float SecondsLeft;
    public float StartDelay;
    public InteractionPace Pace;
    public InteractionIntensity Intensity;

    /// <summary>Whether the running action ends after its next beat.</summary>
    public bool Once;

    /// <summary>The running action ends with its next beat, so the panel keeps the list of actions open.</summary>
    public bool Single;
    public IntimacyGroup[] Blocked = Array.Empty<IntimacyGroup>();

    /// <summary>Players this one blocked for the round.</summary>
    public BlockedPlayer[] RoundBlocks = Array.Empty<BlockedPlayer>();
    public bool CanClimax;
    public float ClimaxIn;
    /// <summary>Climax outcomes are available for this action, before or at full pleasure.</summary>
    public bool MayClimax;
    /// <summary>The player's saved preference, and the outcome it currently resolves to.</summary>
    public InteractionFinish Finish;
    public InteractionFinish Planned;
    /// <summary>Stamina price of delaying the countdown, or zero when unavailable.</summary>
    public int HoldBackCost;
    /// <summary>The partner's stage, only when they share reactions.</summary>
    public ReactionStage? PartnerMood;
    public bool Discreet;
    public bool MineDiscreet;
    public bool MineShareNearby;
    public bool PartnerShareNearby;
    public bool CanTune;
    /// <summary>The one who started the action keeps its pace and strength to themselves.</summary>
    public bool TuneLocked;
    public bool CanSwitchKnot;
    public bool SkipKnot;
    public bool CanHoldHands;
    public bool MutualTouch;
    public bool CanWipe;
    public bool CanReleaseFluid;
    public bool Equipment;
    public bool WornBelt;
    public bool LockedBelt;
    public bool HoldingKey;
    public bool CanUnlockPartner;
    public int IntervalMs = 1000;
    public bool Continuity;
    public bool Paused;
    public bool MyPause;
    public bool Embrace;
    public PairPose Stance;
    public bool Posed => Stance != PairPose.Free || Embrace;
    public InteractionLayer? Layer;
    public bool KnotSource;
    public PartnerHold Hold;
    public PartnerHold[] Holds = Array.Empty<PartnerHold>();
    public bool StartedHold;
    public TimeSpan HeldSince;
    public NetEntity? HoldWall;
    public PairPose[] Stances = Array.Empty<PairPose>();
    public bool AllowEmbrace;
    public MotionState Motion;
    public MotionState PartnerMotion;
    public bool Reactions;
    public GenitalSlotFlags NextFocus;
    public GenitalSlotFlags NextPartnerFocus;
    public GenitalSlotFlags Focus;
    public GenitalSlotFlags PartnerFocus;
    public ConceptionRoute FinishRoutes;
    public InteractionVessel[] Vessels = Array.Empty<InteractionVessel>();
    public bool CanFinishExternal;
    public NetEntity Furniture;
    public bool CanFinishFace;
    public bool CanSelfFace;
    public int FloorUnits;
    public bool DepositsFluid;
    public int KnotSeconds;
    public ConceptionRoute Routes;
    public int EggsRemaining;
    public int NextEggSeconds;
    public int PregnancyStage;
    public string? Notice;
    public string? PartnerEmote;

    /// <summary>The action a tail does beside the main one, whether the partner's does it, and those it could start.</summary>
    public string? Side;
    public bool SideFromPartner;
    public string[] SideChoices = Array.Empty<string>();

    /// <summary>What this player can tell a partner under their gaze.</summary>
    public TranceOrder[] Orders = Array.Empty<TranceOrder>();

    /// <summary>The partner under this player's gaze was told not to climax, or this player was.</summary>
    public bool Denied;
    public bool PartnerDenied;

    /// <summary>Whether this player can lay eggs as they climax, and whether the partner is set to.</summary>
    public bool CanFinishEggs;
    public bool PartnerLays;

    /// <summary>Why someone with an ovipositor can't lay eggs now. A reason that lies with the partner is never named.</summary>
    public string? LayProblem;
}

/// <summary>A round block, with the character name from when it was set.</summary>
[Serializable, NetSerializable]
public readonly record struct BlockedPlayer(int Id, string Name);

/// <summary>One open, reachable refillable item.</summary>
[Serializable, NetSerializable]
public readonly record struct InteractionVessel(NetEntity Id, string Name, int Units);

/// <summary>Short-lived world effects, without action or physiology details.</summary>
[Serializable, NetSerializable]
public enum InteractionEffect : byte
{
    Start, Beat, Finish, Pour, Release, Spill, Stop, Tie, Untie, Dribble,
}

/// <summary>Sound family for one cue. No action IDs, names or stored settings are broadcast.</summary>
[Serializable, NetSerializable]
public enum InteractionSound : byte
{
    Default, Kiss, Manual, Pulse, Outer, Inner, Oral, InternalFinish, OralFinish,
    Motor, Chime, Paddle, Lash, Brush, Rub, Wings, Gel, Link, Click, Tap,
    MakeOut, Lick, Slick, Grind, Breasts, Skin, Spank,
}

/// <summary>Optional environmental layer for a beat.</summary>
[Serializable, NetSerializable]
public enum InteractionSurface : byte
{
    None, Seat, Bed, Table, Floor,
}

/// <summary>A single visible interaction, with identities resolved for this observer.</summary>
[Serializable, NetSerializable]
public sealed class NearbyInteractionLine(string key, string actor, string target, bool solo,
    InteractionIntensity intensity, string? manner = null) : EntityEventArgs
{
    public readonly string Key = key;
    public readonly string? Manner = manner;
    public readonly string Actor = actor;
    public readonly string Target = target;
    public readonly bool Solo = solo;
    public readonly InteractionIntensity Intensity = intensity;
}

/// <summary>Sent only to eligible participants and nearby opted-in viewers.</summary>
[Serializable, NetSerializable]
public sealed class InteractionCue(NetEntity from, NetEntity to, InteractionEffect effect,
    InteractionStyle style = InteractionStyle.Hold, InteractionIntensity intensity = InteractionIntensity.Normal,
    int voice = 0, InteractionSurface surface = InteractionSurface.None, bool bell = false, int bursts = 1, bool face = false,
    bool clear = false, InteractionSound sound = InteractionSound.Default,
    SpeciesReaction species = SpeciesReaction.None, bool water = false, bool stream = false,
    ConceptionRoute route = ConceptionRoute.None, bool quiet = false) : EntityEventArgs
{
    public readonly NetEntity From = from;
    public readonly NetEntity To = to;
    public readonly InteractionEffect Effect = effect;
    public readonly InteractionStyle Style = style;
    public readonly InteractionIntensity Intensity = intensity;
    public readonly int Voice = voice;
    public readonly InteractionSurface Surface = surface;
    public readonly InteractionSound Sound = sound;
    public readonly SpeciesReaction Species = species;
    public readonly bool Water = water;
    public readonly bool Stream = stream;
    public readonly ConceptionRoute Route = route;
    public readonly bool Bell = bell;
    public readonly int Bursts = bursts;
    public readonly bool Face = face;
    public readonly bool Clear = clear;

    /// <summary>Seen, not heard.</summary>
    public readonly bool Quiet = quiet;
}

/// <summary>Cosmetic appearance only, with no volume or reagent container.</summary>
[Serializable, NetSerializable]
public readonly record struct InteractionStain(bool Clear, float WetSeconds, bool Urine = false)
{
    public const int DrySeconds = 180;
    public bool Dry => WetSeconds <= 0f;
}

/// <summary>A wet spot on the floor. It is only a picture, sent to players who turned Bladder simulation on.</summary>
[Serializable, NetSerializable]
public sealed class BladderPuddle(NetCoordinates where, int units, int look, TimeSpan until) : EntityEventArgs
{
    /// <summary>How many shapes there are.</summary>
    public const int Looks = 6;

    public readonly NetCoordinates Where = where;
    public readonly int Units = units;
    public readonly int Look = look;
    public readonly TimeSpan Until = until;
}

/// <summary>Each exposed region can dry independently.</summary>
[Serializable, NetSerializable]
public sealed class InteractionResidue(NetEntity body, InteractionStain? skin, InteractionStain? face) : EntityEventArgs
{
    public readonly NetEntity Body = body;
    public readonly InteractionStain? Skin = skin;
    public readonly InteractionStain? Face = face;
}
