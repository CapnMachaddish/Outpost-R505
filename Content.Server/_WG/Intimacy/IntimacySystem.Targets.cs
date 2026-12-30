using System.Linq;
using Content.Shared._WG.CCVar;
using Content.Shared._WG.Genitals.Components;
using Content.Shared.Humanoid;
using Content.Shared._WG.Genitals;
using Content.Shared._WG.Intimacy;
using Content.Shared.Chemistry.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.IdentityManagement;
using Content.Shared.Item;
using Content.Shared.Mobs.Components;
using Content.Shared.Nutrition.EntitySystems;
using Robust.Shared.Containers;
using Robust.Shared.Player;

namespace Content.Server._WG.Intimacy;

public sealed partial class IntimacySystem
{
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private OpenableSystem _openable = default!;

    private GenitalSlotFlags FocusOptions(EntityUid body)
    {
        var options = GenitalSlotFlags.None;
        if (Accessible(body, ContactSite.Penis))
            options |= GenitalSlotFlags.Penis;
        if (Accessible(body, ContactSite.Vagina))
            options |= GenitalSlotFlags.Vagina;
        return options;
    }

    private bool ValidFocus(EntityUid body, GenitalSlotFlags focus) => focus switch
    {
        GenitalSlotFlags.None => true,
        GenitalSlotFlags.Penis => Accessible(body, ContactSite.Penis),
        GenitalSlotFlags.Vagina => Accessible(body, ContactSite.Vagina),
        _ => false,
    };

    /// <summary>Infer a single available site. Ambiguous starts require an explicit choice.</summary>
    private bool ChooseFocus(EntityUid body, bool needed, GenitalSlotFlags requested, out GenitalSlotFlags focus)
    {
        focus = requested;
        if (!needed)
            return requested == GenitalSlotFlags.None;

        if (focus == GenitalSlotFlags.None)
            focus = FocusOptions(body);
        return focus != GenitalSlotFlags.None && ValidFocus(body, focus);
    }

    /// <summary>An ordinary internal finish never opt the recipient into reproduction.</summary>
    private ConceptionRoute FinishRoutes(Session s, Participant who)
    {
        var recipient = s.Other(who);
        if (s.Solo || recipient.Blocks(IntimacyGroup.Internal) || !MayClimax(s, who) || !Accessible(who.Body, ContactSite.Groin))
            return ConceptionRoute.None;

        // Preserve the action's non-fluid outcome when physical deposits are unavailable.
        if (!CanDeposit(s, who))
            return (who == s.Initiator) != s.Action!.Reverse ? s.Action.Route : ConceptionRoute.None;

        var routes = ConceptionRoute.None;
        if (Accessible(recipient.Body, ContactSite.Vagina))
            routes |= ConceptionRoute.Vaginal;
        if (Accessible(recipient.Body, ContactSite.Rear))
            routes |= ConceptionRoute.Anal;
        if (Accessible(recipient.Body, ContactSite.Mouth))
            routes |= ConceptionRoute.Oral;
        if (_organs.Reaches(recipient.Body, InteractionOrgan.Maw))
            routes |= ConceptionRoute.Maw;
        return routes;
    }

    private bool CanFinishInside(Session s, Participant who, ConceptionRoute route)
    {
        return route is ConceptionRoute.Vaginal or ConceptionRoute.Anal or ConceptionRoute.Oral or ConceptionRoute.Maw
            && (FinishRoutes(s, who) & route) != 0;
    }

    /// <summary>Accept open items in the user's hands or within unobstructed reach outside inventories.</summary>
    internal bool ReachableVessel(EntityUid user, EntityUid item)
    {
        return !TerminatingOrDeleted(item) && HasComp<ItemComponent>(item)
            && HasComp<RefillableSolutionComponent>(item) && !HasComp<ActorComponent>(item)
            && !HasComp<MobStateComponent>(item)
            && !_openable.IsClosed(item) && _blocker.CanInteract(user, item)
            && (_hands.IsHolding(user, item) || !_containers.IsEntityInContainer(item)
                && _interaction.InRangeUnobstructed(user, item, 1.5f, popup: false));
    }

    private InteractionVessel[] Vessels(EntityUid user)
    {
        var nearby = _lookup.GetEntitiesInRange<RefillableSolutionComponent>(Transform(user).Coordinates, 1.5f);
        return _hands.EnumerateHeld(user).Concat(nearby.Select(ent => ent.Owner)).Distinct()
            .Where(item => ReachableVessel(user, item))
            .Select(item => new InteractionVessel(GetNetEntity(item), Identity.Name(item, EntityManager, user),
                _fluids.TransferUnits(user, item, false)))
            .Where(item => item.Units > 0).OrderBy(item => item.Id).ToArray();
    }

    /// <summary>Only nearby adults with clear sight of both endpoints receive incidental cues.</summary>
    internal bool NearbyViewer(EntityUid viewer, EntityUid from, EntityUid to)
    {
        return Eligible(viewer) && _consent.HasStrictConsent(viewer, "WGIntimacyNearby")
            && _interaction.InRangeUnobstructed(viewer, from, 4f, popup: false)
            && (from == to || _interaction.InRangeUnobstructed(viewer, to, 4f, popup: false));
    }

    /// <summary>Chat uses center distance independent of interaction reach or extended tool range.</summary>
    internal bool CanReadNearbyChat(EntityUid viewer, EntityUid participant)
    {
        if (!_sessions.TryGetValue(participant, out var s) || !s.SharesChat
            || viewer == s.First.Body || viewer == s.Second.Body
            || !TryComp<ActorComponent>(viewer, out var actor) || actor.PlayerSession.AttachedEntity != viewer
            || !Eligible(viewer) || !_consent.HasStrictConsent(viewer, "WGIntimacyNearbyChat"))
            return false;

        var user = actor.PlayerSession.UserId;
        bool Visible(Participant person) =>
            !_blocked.ContainsKey((user, person.Player.UserId)) && !_blocked.ContainsKey((person.Player.UserId, user))
            && _interaction.InRangeUnobstructed(viewer, person.Body, 3f, popup: false);

        var here = _transform.GetMapCoordinates(viewer);
        bool Adjacent(EntityUid body)
        {
            var there = _transform.GetMapCoordinates(body);
            // MapCoordinates.InRange excludes characters exactly one tile apart.
            return here.MapId == there.MapId && (here.Position - there.Position).LengthSquared() <= 1f;
        }

        return (Adjacent(s.First.Body) || Adjacent(s.Second.Body)) && Visible(s.First) && (s.Solo || Visible(s.Second));
    }

    /// <summary>Send just this transition, never a participant view, past messages or replay data.</summary>
    private void ShareLine(Session s, Participant actor, string key)
    {
        if (!s.SharesChat)
            return;

        var other = s.Other(actor);
        var manner = key.StartsWith("wg-intimacy-describe-", StringComparison.Ordinal)
            && key.EndsWith($"-{s.Action?.ID}", StringComparison.Ordinal) ? s.Action?.Manner(s.Pace, s.Intensity) : null;
        // The pair can stand 1.5 tiles apart. Scan once and check exact distance to both above.
        foreach (var (uid, observer) in _lookup.GetEntitiesInRange<ActorComponent>(Transform(actor.Body).Coordinates, 3f))
        {
            if (!CanReadNearbyChat(uid, actor.Body))
                continue;

            var line = new NearbyInteractionLine(key, Identity.Name(actor.Body, EntityManager, uid),
                Identity.Name(other.Body, EntityManager, uid), s.Solo, s.Intensity, manner);
            RaiseNetworkEvent(line, Filter.SinglePlayer(observer.PlayerSession), recordReplay: false);
        }
    }

    /// <summary>Only the item is identified when stained clothing lies on the ground.</summary>
    internal void LooseStain(EntityUid item, EntityUid recipient, CosmeticStain stain)
    {
        if (_containers.IsEntityInContainer(item) || !Eligible(recipient))
            return;

        var discreet = stain.Discreet || _sessions.TryGetValue(recipient, out var s) && s.Discreet;
        foreach (var (uid, actor) in _lookup.GetEntitiesInRange<ActorComponent>(Transform(item).Coordinates, 4f))
        {
            if (!_fluids.Allowed(uid) || (uid == recipient
                ? !_interaction.InRangeUnobstructed(uid, item, 4f, popup: false)
                : discreet || !NearbyViewer(uid, item, item)))
                continue;
            var hint = new InteractionResidue(GetNetEntity(item), stain.Appearance(_time.CurTime, uid == recipient), null);
            RaiseNetworkEvent(hint, Filter.SinglePlayer(actor.PlayerSession), recordReplay: false);
        }
    }

    /// <summary>Brief hints expire locally if consent, sight or range is lost.</summary>
    internal void Residue(EntityUid body, bool leak)
    {
        if (!Eligible(body) || !_fluids.Allowed(body))
            return;

        var torso = _fluids.VisibleStain(body, false);
        var head = _fluids.VisibleStain(body, true);
        if (!leak && torso == null && head == null)
            return;

        var net = GetNetEntity(body);
        var retained = leak ? CompOrNull<PrivateFluidComponent>(body) : null;
        var drop = new InteractionCue(net, net, InteractionEffect.Spill, clear: retained?.LastClear == true);
        var ownDrop = new InteractionCue(net, net, InteractionEffect.Spill, clear: drop.Clear,
            route: retained?.LastRoute ?? ConceptionRoute.None);
        void SendTo(ICommonSession viewer, bool owner)
        {
            var skin = torso?.Appearance(_time.CurTime, owner);
            var face = head?.Appearance(_time.CurTime, owner);
            if (skin != null || face != null)
                RaiseNetworkEvent(new InteractionResidue(net, skin, face), Filter.SinglePlayer(viewer), recordReplay: false);
            if (leak)
                RaiseNetworkEvent(owner ? ownDrop : drop, Filter.SinglePlayer(viewer), recordReplay: false);
        }

        SendTo(Comp<ActorComponent>(body).PlayerSession, true);
        if (_sessions.TryGetValue(body, out var s) && s.Discreet)
            return;

        foreach (var (uid, actor) in _lookup.GetEntitiesInRange<ActorComponent>(Transform(body).Coordinates, 4f))
        {
            if (uid != body && _fluids.Allowed(uid) && (s != null && (s.First.Body == uid || s.Second.Body == uid)
                || NearbyViewer(uid, body, body)))
                SendTo(actor.PlayerSession, false);
        }
    }

    private bool CanVocalize(Participant speaker) => _time.CurTime >= speaker.NextVoice
        && _consent.HasStrictConsent(speaker.Body, "WGIntimacyVoice")
        && Preferences(speaker.Body).Voice != VocalRate.Silent && !_food.IsMouthBlocked(speaker.Body);

    /// <summary>Choose from eligible speakers before rolling the frequency once for this beat.</summary>
    private bool Vocal(Session s, ref Participant speaker)
    {
        if (s.Action?.Group == IntimacyGroup.Friendly)
            return false;
        if (!CanVocalize(speaker))
        {
            if (s.Solo || !CanVocalize(s.Other(speaker)))
                return false;
            speaker = s.Other(speaker);
        }

        var rate = Reactions ? Preferences(speaker.Body).Voice : VocalRate.Normal;
        var frequency = rate switch { VocalRate.Occasional => 6, VocalRate.Frequent => 2, _ => 3 };
        if (Reactions && speaker.Pleasure.Value >= 80)
            frequency--;
        if (_random.Next(frequency) != 0)
            return false;
        speaker.NextVoice = _time.CurTime + TimeSpan.FromSeconds(frequency * 2 + _random.Next(1, 7));
        return true;
    }

    private InteractionSurface Surface(EntityUid from, EntityUid to)
    {
        if (!_cfg.GetCVar(WolfgateCVars.IntimacyPositions))
            return InteractionSurface.None;

        var first = Posture(from);
        var second = from == to ? first : Posture(to);
        if (first == InteractionPosture.Elevated || second == InteractionPosture.Elevated)
            return InteractionSurface.Table;
        if (first == InteractionPosture.Reclining || second == InteractionPosture.Reclining)
            return InteractionSurface.Bed;
        return first == InteractionPosture.Seated || second == InteractionPosture.Seated
            ? InteractionSurface.Seat : InteractionSurface.None;
    }

    private void Cue(Session s, EntityUid from, EntityUid to, InteractionEffect effect, int units = 0,
        ConceptionRoute destination = ConceptionRoute.None, bool floor = false, bool quiet = false)
    {
        if (s.Discreet)
            return;

        var beat = effect == InteractionEffect.Beat;
        var speaker = s.Solo || _random.Next(2) == 0 ? s.First : s.Second;
        var voice = beat && Vocal(s, ref speaker)
            ? Comp<HumanoidAppearanceComponent>(speaker.Body).Sex == Sex.Female ? 2 : 1 : 0;
        var surface = floor ? InteractionSurface.Floor : beat ? Surface(from, to) : InteractionSurface.None;
        var sound = effect switch
        {
            InteractionEffect.Start or InteractionEffect.Beat when s.Phase == IntimacyPhase.Active
                => s.Action!.Sound,
            InteractionEffect.Dribble when destination is ConceptionRoute.Oral or ConceptionRoute.Maw => InteractionSound.OralFinish,
            InteractionEffect.Dribble => InteractionSound.InternalFinish,
            _ => InteractionSound.Default,
        };
        var bell = beat && (_gear.Bell(from) || _gear.Bell(to));
        var style = s.Phase == IntimacyPhase.Attached ? InteractionStyle.Hold : s.Action?.Style ?? InteractionStyle.Hold;
        var production = effect is InteractionEffect.Pour or InteractionEffect.Dribble
            ? IntimacyFluidSystem.Production(Comp<GenitalsComponent>(from)) : default;
        var released = effect == InteractionEffect.Release ? CompOrNull<PrivateFluidComponent>(from) : null;
        var cue = new InteractionCue(GetNetEntity(from), GetNetEntity(to), effect, style, s.Intensity,
            voice, surface, bell, Math.Clamp(1 + units / 3, 1, 3), s.Face, released?.LastClear ?? (production.Id == "WGClearFluid"), sound,
            voice == 0 ? SpeciesReaction.None : SpeciesFor(speaker.Body), beat && Reactions && (Wet(from) || Wet(to)),
            route: effect == InteractionEffect.Dribble ? destination : released?.LastRoute ?? ConceptionRoute.None, quiet: quiet);
        // Observers see the finish without learning the selected internal route.
        var nearby = effect == InteractionEffect.Dribble
            ? new InteractionCue(cue.From, cue.To, InteractionEffect.Finish, style, s.Intensity)
            : effect == InteractionEffect.Release ? new InteractionCue(cue.From, cue.To, effect, clear: cue.Clear) : cue;
        void SendCue(EntityUid viewer, ICommonSession player, InteractionCue message)
        {
            if (effect is InteractionEffect.Pour or InteractionEffect.Dribble or InteractionEffect.Release or InteractionEffect.Spill
                && !_fluids.Allowed(viewer))
            {
                if (effect is InteractionEffect.Pour or InteractionEffect.Dribble)
                    RaiseNetworkEvent(new InteractionCue(cue.From, cue.From, InteractionEffect.Finish),
                        Filter.SinglePlayer(player), recordReplay: false);
                return;
            }

            RaiseNetworkEvent(message, Filter.SinglePlayer(player), recordReplay: false);
        }

        SendCue(s.First.Body, s.First.Player, cue);
        if (!s.Solo)
            SendCue(s.Second.Body, s.Second.Player, cue);
        foreach (var (uid, actor) in _lookup.GetEntitiesInRange<ActorComponent>(Transform(from).Coordinates, 4f))
        {
            if (uid != s.First.Body && uid != s.Second.Body && NearbyViewer(uid, from, to))
                SendCue(uid, actor.PlayerSession, nearby);
        }
    }
}
