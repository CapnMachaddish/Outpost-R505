using Content.Shared._WG.CCVar;
using Content.Shared._WG.Genitals;
using Content.Shared._WG.Intimacy;
using Content.Shared.Database;
using Robust.Shared.Physics.Dynamics.Joints;
using Robust.Shared.Player;

namespace Content.Server._WG.Intimacy;

public sealed partial class IntimacySystem
{
    private sealed record Participant(EntityUid Body, ICommonSession Player)
    {
        public int Boundaries;
        public bool Blocks(IntimacyGroup group) => (Boundaries & (1 << (int) group)) != 0;
        public int GainRemainder;
        public readonly PleasureMeter Pleasure = new();
        public bool Released;
        public TimeSpan? ClimaxAt;
        public TimeSpan? LastClimax;
        public InteractionFinish Finish;
        public int HeldBack;
        public TimeSpan NextHoldBack;
        public string[]? SentChoices;
        public string[] Choices = Array.Empty<string>();
        public (int Revision, TimeSpan At) ChoicesFrom;
        public bool Discreet;
        public bool ShareNearby;
        public bool SkipKnot;
        public TimeSpan HoldAfter;
        public TimeSpan NextVoice;
        public TimeSpan NextReaction;
        public bool OpeningReaction;
        public bool AlternateEmote;
        public string? PendingReaction;
        public string? PartnerEmote;
        public readonly Queue<string> Recent = new();
        public bool Paused;
    }

    /// <summary>One private panel shared by two players or opened for personal settings.</summary>
    private sealed class Session(Participant first, Participant second)
    {
        public readonly Participant First = first;
        public readonly Participant Second = second;
        public Participant Initiator = first;
        public DistanceJoint? Joint;
        public int KnotSeconds;
        public EntityUid Finisher;
        public bool Face;
        public bool SharesChat => !Discreet && First.ShareNearby && (Solo || Second.ShareNearby);
        public bool Discreet => First.Discreet || Second.Discreet;
        public bool Paused => First.Paused || Second.Paused;
        public PairPose Stance;
        public bool Posed => Stance != PairPose.Free || Embrace;
        public Participant? Front;
        public HeldPosition? Hold;
        public TimeSpan NextHold;
        public bool HoldingHands;
        public bool Embrace;
        public TimeSpan NextTune;
        public TimeSpan? MannerAt;
        public string? Manner;
        public TimeSpan NextArrange;
        public TimeSpan NextReaction;
        public GenitalSlotFlags Focus;
        public GenitalSlotFlags PartnerFocus;
        public TimeSpan NextCue;
        public int Revision;
        public int FirstRevision;
        public IntimacyPhase Phase;
        public IntimacyActionPrototype? Action;
        public InteractionPace Pace;
        public InteractionIntensity Intensity;
        public TimeSpan Period => Phase == IntimacyPhase.Active
            ? TimeSpan.FromMilliseconds(Action!.Interval(Pace))
            : TimeSpan.FromSeconds(1);
        public TimeSpan Deadline;
        public TimeSpan? PausedAt;
        public TimeSpan NextEffect;
        public TimeSpan NextInput;
        public TimeSpan Started;
        public TimeSpan NextPosition;
        public bool Solo => First.Body == Second.Body;
        public Participant Other(Participant who) => who == First ? Second : First;
    }

    private void End(Session s, Participant? actor = null)
    {
        if (!s.Solo)
        {
            var first = actor ?? s.First;
            _adminLog.Add(LogType.WGAnatomy, LogImpact.Low,
                $"{first.Player:actor} and {s.Other(first).Player:target} ended a private interaction session");
        }
        _sessions.Remove(s.First.Body);
        _sessions.Remove(s.Second.Body);
        SetPhase(s, IntimacyPhase.Closed);
    }

    private void SetPhase(Session s, IntimacyPhase phase, Participant? actor = null, string? notice = null,
        string? other = null, bool keepStance = false)
    {
        s.First.Paused = s.Second.Paused = false;
        s.PausedAt = null;
        s.First.HeldBack = s.Second.HeldBack = 0;
        s.First.ClimaxAt = s.Second.ClimaxAt = null;
        if (phase == IntimacyPhase.Idle && (s.Phase == IntimacyPhase.Attached
            || s.Phase == IntimacyPhase.Active && notice is null or "wg-intimacy-stopped"
                or "wg-intimacy-timeout" or "wg-intimacy-settled"))
            Cue(s, s.First.Body, s.Second.Body, s.Phase == IntimacyPhase.Attached
                ? InteractionEffect.Untie : InteractionEffect.Stop);
        s.MannerAt = null;
        s.Revision = ++_revision;
        if (s.FirstRevision == 0)
            s.FirstRevision = s.Revision;

        if (phase is IntimacyPhase.Closed or IntimacyPhase.Idle)
        {
            if (s.Phase == IntimacyPhase.Attached)
                notice = other = "wg-intimacy-released";

            Detach(s);
            s.Action = null;
            if (phase == IntimacyPhase.Closed || s.Phase == IntimacyPhase.Active && !keepStance)
            {
                s.Stance = PairPose.Free;
                s.Embrace = false;
            }
            s.Pace = InteractionPace.Steady;
            s.Intensity = InteractionIntensity.Normal;
            s.KnotSeconds = 0;
            s.Face = false;
            s.HoldingHands = false;
            s.First.SkipKnot = s.Second.SkipKnot = false;
            s.Focus = s.PartnerFocus = GenitalSlotFlags.None;
        }

        s.Phase = phase;
        ValidateHold(s);
        if (phase == IntimacyPhase.Attached)
        {
            s.Started = _time.CurTime;
            Cue(s, s.First.Body, s.Second.Body, InteractionEffect.Tie);
            ShareLine(s, s.Finisher == s.First.Body ? s.First : s.Second, "wg-intimacy-knot-chat");
        }
        if (phase == IntimacyPhase.Active)
        {
            s.Started = _time.CurTime;
            s.NextReaction = s.Started + TimeSpan.FromSeconds(Reactions ? 3 : 6);
            s.First.NextReaction = s.Second.NextReaction = s.NextReaction;
            s.First.OpeningReaction = s.Second.OpeningReaction = true;
            s.NextTune = s.Started;
            s.Manner = s.Action!.MannerKey(s.Pace, s.Intensity);
            Cue(s, s.Initiator.Body, s.Other(s.Initiator).Body, InteractionEffect.Start);
            s.NextCue = s.Started + s.Period;
            if (!s.Solo && _cfg.GetCVar(WolfgateCVars.IntimacyPositions))
            {
                Face(s.First.Body, s.Second.Body);
                Face(s.Second.Body, s.First.Body);
            }
        }

        var duration = phase switch
        {
            IntimacyPhase.Idle => 600,
            IntimacyPhase.Active => s.Action!.Duration,
            IntimacyPhase.Attached => s.KnotSeconds,
            _ => 0,
        };
        s.Deadline = _time.CurTime + TimeSpan.FromSeconds(duration);
        s.NextEffect = _time.CurTime + s.Period;
        if (phase == IntimacyPhase.Active)
        {
            var description = $"wg-intimacy-describe-{s.Action!.ID}";
            Publish(s, s.Initiator, description, description);
            ShareLine(s, s.Initiator, description);
        }
        else
            Publish(s, actor, notice, other);
    }
}
