using Content.Shared._WG.CCVar;
using Content.Shared._WG.Genitals.Components;
using Content.Shared._WG.Intimacy;
using Content.Shared._WG.Liquids;
using Content.Shared.Damage.Components;
using Content.Shared.Humanoid;

namespace Content.Server._WG.Intimacy;

public sealed partial class IntimacySystem
{
    [Dependency] private WGLiquidSystem _liquids = default!;

    private bool Reactions => _cfg.GetCVar(WolfgateCVars.IntimacyReactions);
    private bool SpeciesEnabled => _cfg.GetCVar(WolfgateCVars.IntimacySpecies);

    private ReactionOptions Preferences(EntityUid uid) =>
        Comp<GenitalsComponent>(uid).SourceProfile?.Physiology.Reactions.Normalized() ?? default;

    private SpeciesReaction SpeciesFor(EntityUid uid)
    {
        if (!Reactions || !SpeciesEnabled || !Preferences(uid).Species)
            return SpeciesReaction.None;
        return Comp<HumanoidAppearanceComponent>(uid).Species.Id switch
        {
            "Felinid" => SpeciesReaction.Feline,
            "Vulpkanin" or "WGCanine" or "Kitsune" => SpeciesReaction.Canine,
            "Moth" => SpeciesReaction.Moth,
            "Reptilian" => SpeciesReaction.Reptile,
            "Harpy" or "Avali" or "Resomi" or "Vox" => SpeciesReaction.Avian,
            "SlimePerson" => SpeciesReaction.Slime,
            "IPC" => SpeciesReaction.Synthetic,
            "Arachnid" or "Chitinid" => SpeciesReaction.Insect,
            _ => SpeciesReaction.None,
        };
    }

    private ReactionStage Stage(Session s, EntityUid uid)
    {
        if (s.Paused || s.Action?.Group == IntimacyGroup.Aftercare || s.Phase == IntimacyPhase.Attached
            || _recoverUntil.GetValueOrDefault(uid) > _time.CurTime)
            return ReactionStage.Recovery;
        if (s.Action?.Group == IntimacyGroup.Friendly)
            return _time.CurTime - s.Started < TimeSpan.FromSeconds(4) ? ReactionStage.Starting : ReactionStage.Steady;
        var pleasure = Pleasure(uid)?.Value ?? 0;
        if (pleasure >= 90)
            return ReactionStage.Peak;
        if (pleasure >= 55 || Comp<GenitalsComponent>(uid).Arousal >= 55)
            return ReactionStage.Building;
        return _time.CurTime - s.Started < TimeSpan.FromSeconds(4) ? ReactionStage.Starting : ReactionStage.Steady;
    }

    private MotionState MotionFor(Session s, EntityUid uid, bool partner = false)
    {
        if (!Reactions)
            return new MotionState(default, ReactionStage.Steady);
        var options = Preferences(uid);
        var stage = partner && (s.Discreet || !options.Emotes) ? ReactionStage.Steady : Stage(s, uid);
        return new MotionState(options.Motion, stage);
    }

    private bool Wet(EntityUid uid) => _liquids.Contact(uid).Depth > 0.02f;

    /// <summary>Pick from the current physical context and avoid the last four lines per character.</summary>
    private string Reaction(Session s, Participant who, IntimacyActionPrototype action)
    {
        var uid = who.Body;
        var options = Preferences(uid);
        var stage = Stage(s, uid);
        var pool = new List<string>
        {
            $"reaction-{action.Style}", $"stage-{stage}-1", $"stage-{stage}-2",
            $"style-{options.Style}", $"strength-{s.Pace}-{s.Intensity}",
        };
        if (TryComp<StaminaComponent>(uid, out var stamina)
            && _stamina.GetStaminaDamage(uid, stamina) > stamina.CritThreshold * 0.6f)
            pool.Add("winded");
        if (_drinkEffects.Sensitivity(uid) >= 130 && action.Gain > 0)
            pool.Add("sensitive");
        if (Wet(uid))
            pool.Add("water");
        if (_cfg.GetCVar(WolfgateCVars.IntimacyPositions))
            pool.Add($"shift-{Posture(uid)}");
        if (_gear.Bell(uid))
            pool.Add("chime");
        var species = SpeciesFor(uid);
        if (species != SpeciesReaction.None)
            pool.Add($"species-{species}");
        if (action.Group == IntimacyGroup.Aftercare)
            pool.Add("resting");
        if (!s.Solo)
            pool.Add(s.Initiator == who ? "lead" : "follow");
        if (s.Embrace)
            pool.Add("held");
        pool.RemoveAll(who.Recent.Contains);
        var opening = $"detail-{action.ID}";
        var specific = action.SpeciesAction || action.Stance != PairPose.Free || action.Group == IntimacyGroup.Aftercare;
        var key = who.OpeningReaction && specific && !who.Recent.Contains(opening)
            ? opening : pool[_random.Next(pool.Count)];
        who.OpeningReaction = false;
        who.Recent.Enqueue(key);
        if (who.Recent.Count > 4)
            who.Recent.Dequeue();
        return $"wg-intimacy-{key}";
    }

    private void React(Session s, IntimacyActionPrototype action, TimeSpan now)
    {
        if (!Reactions)
        {
            var key = $"wg-intimacy-reaction-{action.Style}";
            Publish(s, s.Initiator, key, key);
            s.NextReaction = now + TimeSpan.FromSeconds(_random.Next(8, 15));
            return;
        }

        void UpdateParticipant(Participant who)
        {
            if (now < who.NextReaction)
                return;
            var options = Preferences(who.Body);
            var delay = options.Expression switch
            {
                Expression.Reserved => 15,
                Expression.Expressive => 5,
                _ => 9,
            };
            who.NextReaction = now + TimeSpan.FromSeconds(delay + _random.Next(4));
            who.PendingReaction = Reaction(s, who, action);
            if (!s.Solo && options.Emotes && !s.Discreet)
            {
                var prefix = who.AlternateEmote ? "gesture" : "emote";
                s.Other(who).PartnerEmote = $"wg-intimacy-{prefix}-{options.Style}";
                who.AlternateEmote = !who.AlternateEmote;
            }
        }

        UpdateParticipant(s.First);
        if (!s.Solo)
            UpdateParticipant(s.Second);
        Publish(s, s.First, s.First.PendingReaction, s.Second.PendingReaction);
        s.First.PendingReaction = s.Second.PendingReaction = null;
        s.First.PartnerEmote = s.Second.PartnerEmote = null;
        s.NextReaction = s.Solo || s.First.NextReaction < s.Second.NextReaction
            ? s.First.NextReaction : s.Second.NextReaction;
    }
}
