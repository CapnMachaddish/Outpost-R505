using System.Linq;
using Content.Shared._WG.CCVar;
using Content.Shared._WG.Genitals;
using Content.Shared._WG.Genitals.Components;
using Content.Shared._WG.Intimacy;
using Content.Shared.Tag;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Intimacy;

public sealed partial class IntimacySystem
{
    [Dependency] private TagSystem _tags = default!;
    private static readonly ProtoId<TagPrototype> Wall = "Wall";
    private bool Pairing => _cfg.GetCVar(WolfgateCVars.IntimacyPairing)
        && _cfg.GetCVar(WolfgateCVars.IntimacyPositions);
    private bool Continuity => _cfg.GetCVar(WolfgateCVars.IntimacyContinuity);

    /// <summary>Stances describe consensual presentation only. Real seats and surfaces remain authoritative.</summary>
    internal bool Fits(EntityUid actor, EntityUid target, PairPose pose)
    {
        if (pose == PairPose.Free)
            return true;
        if (!Pairing || actor == target)
            return false;
        var a = Posture(actor);
        var b = Posture(target);
        var standing = a == InteractionPosture.Standing;
        var resting = a is InteractionPosture.Lying or InteractionPosture.Reclining;
        var otherResting = b is InteractionPosture.Lying or InteractionPosture.Reclining;
        return pose switch
        {
            PairPose.Facing or PairPose.Embrace => standing && b == InteractionPosture.Standing,
            PairPose.Behind => standing && b is InteractionPosture.Standing or InteractionPosture.Seated,
            PairPose.Alongside => standing && b == InteractionPosture.Standing || resting && otherResting,
            PairPose.Lap => standing && b == InteractionPosture.Seated,
            PairPose.Kneeling => standing && b is InteractionPosture.Standing or InteractionPosture.Seated,
            PairPose.Reclining => resting || otherResting,
            PairPose.Spooning => resting && otherResting,
            PairPose.Leaning => a == InteractionPosture.Elevated || standing && NearWall(actor),
            PairPose.AllFours => a == InteractionPosture.Lying || a == InteractionPosture.Reclining,
            _ => false,
        };
    }

    private bool NearWall(EntityUid body) => NearestWall(body, 1.15f) != null;

    private static bool CanHold(Session s, PairPose pose) => !s.Solo
        && !s.First.Blocks(IntimacyGroup.Affection) && !s.Second.Blocks(IntimacyGroup.Affection)
        && pose is PairPose.Free or PairPose.Facing or PairPose.Behind or PairPose.Alongside
            or PairPose.Embrace or PairPose.Lap or PairPose.Reclining or PairPose.Spooning;

    private bool CanArrange(Session s, PairPose pose, bool hold)
    {
        var lead = s.Initiator.Body;
        return Pairing && !s.Solo && s.Action != null && (s.Action.Stance == PairPose.Free || s.Action.Stance == pose)
            && Fits(lead, s.Other(s.Initiator).Body, pose)
            && (!hold && pose != PairPose.Embrace || CanHold(s, pose));
    }

    private void Arrange(Session s, IntimacyRequest ev)
    {
        var hold = ev.Embrace || ev.Stance == PairPose.Embrace;
        if (s.Paused || _time.CurTime < s.NextArrange || s.Stance == ev.Stance && s.Embrace == hold
            || !CanArrange(s, ev.Stance, hold))
            return;

        var notice = s.Stance == ev.Stance
            ? hold ? "wg-intimacy-stance-held" : "wg-intimacy-stance-open"
            : $"wg-intimacy-stance-{ev.Stance}";
        s.Stance = ev.Stance;
        s.Embrace = hold;
        s.NextArrange = _time.CurTime + TimeSpan.FromSeconds(1);
        s.Revision = ++_revision;
        Publish(s, s.Initiator, notice, notice);
        ShareLine(s, s.Initiator, notice);
    }

    /// <summary>Pause as pleasure crosses the player's own limit.</summary>
    private void CheckThreshold(Participant who, byte before)
    {
        var threshold = Preferences(who.Body).PauseAt;
        if (before < threshold && who.Pleasure.Value >= threshold)
            who.Paused = true;
    }

    /// <summary>No accumulated gains on resume. A participant may clear only their own pause.</summary>
    private void InterruptRhythm(Session s)
    {
        var now = _time.CurTime;
        if (s.Paused)
            s.PausedAt ??= now;
        else if (s.PausedAt is { } since)
        {
            s.Deadline += now - since;
            s.PausedAt = null;
        }
        s.Started = now;
        s.NextEffect = s.Started + s.Period;
        s.NextCue = s.NextEffect;
        s.NextReaction = s.Started + TimeSpan.FromSeconds(4);
        s.Revision = ++_revision;
        var key = s.Paused ? "wg-intimacy-paused" : "wg-intimacy-resumed";
        Publish(s, s.First, key, key);
    }

    private void DescribeSession(Session s, Participant who, IntimacyView view)
    {
        view.Continuity = Continuity;
        view.Stance = s.Stance;
        view.Embrace = s.Embrace;
        view.Paused = s.Paused;
        view.MyPause = who.Paused;
        if (s.Phase != IntimacyPhase.Active)
            return;

        if (!s.Solo && Pairing && !s.Paused)
        {
            view.Stances = Enum.GetValues<PairPose>().Where(p => CanArrange(s, p, false)).ToArray();
            view.AllowEmbrace = CanHold(s, PairPose.Free);
        }
        if (!Continuity || s.Paused)
            return;
        view.StartDelay = MathF.Round(Math.Max(0, (float) (s.NextInput - _time.CurTime).TotalSeconds), 2);
        (view.NextFocus, view.NextPartnerFocus) = FocusFor(s, who);
        if (_organs.Has(who.Body, InteractionOrgan.Tail) || _organs.Has(who.Body, InteractionOrgan.Maw))
            view.SideChoices = SideChoices(s, who);
    }

    /// <summary>Recheck the catalogue once a second or on a new revision, and send it only when it changes.</summary>
    private string[] Choices(Session s, Participant who)
    {
        // One done once leaves the list as it is.
        var single = IsSingle(s);
        if (s.Phase != IntimacyPhase.Idle && !single && (s.Phase != IntimacyPhase.Active || !Continuity || s.Paused))
            return Array.Empty<string>();

        var now = _time.CurTime;
        if (who.ChoicesFrom.Revision == s.Revision && now < who.ChoicesFrom.At + TimeSpan.FromSeconds(1))
            return who.Choices;

        who.ChoicesFrom = (s.Revision, now);
        return who.Choices = _proto.EnumeratePrototypes<IntimacyActionPrototype>()
            .Where(a => (single || a.ID != s.Action?.ID) && MayStart(s, who, a))
            .OrderBy(a => a.Group.Rank()).ThenBy(a => a.Gain).ThenBy(a => a.ID).Select(a => a.ID).ToArray();
    }

    private void SendChoices(Session s, Participant who, IntimacyView view)
    {
        var choices = Choices(s, who);
        if (who.SentChoices != null && who.SentChoices.SequenceEqual(choices))
            return;
        who.SentChoices = view.Choices = choices;
    }

    /// <summary>Anatomy the player can pick for an available action.</summary>
    private (GenitalSlotFlags Mine, GenitalSlotFlags Partner) FocusFor(Session s, Participant who)
    {
        var mine = false;
        var partner = false;
        foreach (var id in Choices(s, who))
        {
            var action = _proto.Index<IntimacyActionPrototype>(id);
            mine |= action.Source == ContactSite.Groin || s.Solo && action.Target == ContactSite.Groin;
            partner |= !s.Solo && action.Target == ContactSite.Groin;
        }
        return (mine ? FocusOptions(who.Body) : GenitalSlotFlags.None,
            partner ? FocusOptions(s.Other(who).Body) : GenitalSlotFlags.None);
    }
}
