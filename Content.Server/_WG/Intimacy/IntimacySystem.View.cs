using System.Linq;
using Content.Shared._WG.CCVar;
using Content.Shared._WG.Genitals;
using Content.Shared._WG.Genitals.Components;
using Content.Shared._WG.Intimacy;
using Content.Shared.Damage.Components;
using Content.Shared.IdentityManagement;
using Robust.Shared.Enums;
using Robust.Shared.Player;

namespace Content.Server._WG.Intimacy;

public sealed partial class IntimacySystem
{
    private void Publish(Session s, Participant? actor = null, string? notice = null, string? other = null)
    {
        UpdateDeadline(s, s.First);
        if (!s.Solo)
            UpdateDeadline(s, s.Second);
        Send(s, s.First, s.First == actor ? notice : other, actor == s.Second && !s.Solo);
        if (!s.Solo)
            Send(s, s.Second, s.Second == actor ? notice : other, actor == s.First);
    }

    /// <summary>Send only the viewer's own physiology. Keep the panel out of replay events.</summary>
    private void Send(Session s, Participant who, string? notice, bool fromPartner = false)
    {
        if (who.Player.Status != SessionStatus.InGame)
            return;

        var view = new IntimacyView { Revision = s.Revision, Phase = s.Phase };
        if (s.Phase != IntimacyPhase.Closed)
        {
            view.NoticeFromPartner = fromPartner;
            view.KnotSource = s.Phase == IntimacyPhase.Attached && s.Finisher == who.Body;
            view.Viewer = Identity.Name(who.Body, EntityManager, who.Body);
            view.Partner = Identity.Name(s.Other(who).Body, EntityManager, who.Body);
            view.Solo = s.Solo;
            DescribeControls(s, who, view);
            DescribeSession(s, who, view);
            if (s.Phase == IntimacyPhase.Idle)
                _gear.Describe(who.Body, s.Other(who).Body, view);
            var settings = Settings(who.Body);
            view.PreferredIntensity = settings.PreferredIntensity;
            view.ArousalSensitivity = settings.Sensitivity;
            view.Sensitivity = _drinkEffects.Sensitivity(who.Body);
            view.Pleasure = who.Pleasure.Value;
            view.Released = who.Released;
            who.Released = false;
            if (_cfg.GetCVar(WolfgateCVars.IntimacyPositions))
                DescribePosition(s, who, view);
            view.Arousal = Comp<GenitalsComponent>(who.Body).Arousal;
            view.SecondsLeft = s.Phase == IntimacyPhase.Idle ? 0 : MathF.Round((float) (s.Deadline - (s.PausedAt ?? _time.CurTime)).TotalSeconds, 2);
            view.WaitSeconds = s.Solo ? 0 : Math.Max(0, (int) Math.Ceiling((_contactAfter.GetValueOrDefault(
                (who.Player.UserId, s.Other(who).Player.UserId)) - _time.CurTime).TotalSeconds));
            view.RecoverySeconds = Math.Max(0, (int) Math.Ceiling(
                (_recoverUntil.GetValueOrDefault(who.Body) - _time.CurTime).TotalSeconds));
            if (TryComp<StaminaComponent>(who.Body, out var stamina) && stamina.CritThreshold > 0)
                view.Stamina = Math.Clamp((int) MathF.Round(100 * (1 - _stamina.GetStaminaDamage(who.Body, stamina)
                    / stamina.CritThreshold)), 0, 100);

            view.Pace = s.Pace;
            view.Intensity = s.Intensity;
            view.Once = s.Once;
            view.Single = IsSingle(s);
            view.Action = s.Action?.ID;
            view.Notice = notice;
            view.PartnerEmote = who.PartnerEmote;
            view.Reactions = Reactions;
            if (s.Phase is IntimacyPhase.Active or IntimacyPhase.Attached)
            {
                view.Started = s.Started;
                view.Side = s.Side?.ID;
                view.SideFromPartner = s.SideLead != who;
                view.Motion = MotionFor(s, who.Body);
                if (!s.Solo)
                {
                    var partner = s.Other(who).Body;
                    view.PartnerMotion = MotionFor(s, partner, partner: true);
                    if (Reactions && !s.Discreet && Preferences(partner).Emotes)
                        view.PartnerMood = view.PartnerMotion.Stage;
                }
            }
            _reproduction.Describe(who.Body, view);
            view.RoundBlocks = BlockedBy(who.Player);
            view.Orders = Orders(s, who);
            view.Denied = Denied(s, who);
            if (!s.Solo)
            {
                view.PartnerDenied = Denied(s, s.Other(who));
                if (_organs.Has(who.Body, InteractionOrgan.Ovipositor))
                    view.LayProblem = _reproduction.LayProblem(who.Body) ?? (LayReaches(who.Body)
                        ? "wg-intimacy-lay-problem-partner" : "wg-intimacy-lay-problem-covered");
                if (s.Phase == IntimacyPhase.Active)
                {
                    view.PartnerLays = s.Other(who).Finish.Command == IntimacyCommand.FinishEggs
                        && CanFinishEggs(s, s.Other(who));
                }
            }
            view.PartnerInitiated = !s.Solo && who != s.Initiator;
            view.Focus = view.PartnerInitiated ? s.PartnerFocus : s.Focus;
            view.PartnerFocus = view.PartnerInitiated ? s.Focus : s.PartnerFocus;
            view.KnotSeconds = s.Phase == IntimacyPhase.Attached
                ? Math.Max(0, (int) Math.Ceiling((s.Deadline - _time.CurTime).TotalSeconds)) : s.KnotSeconds;
            _fluids.Describe(who.Body, view);
            if (Ejaculates(who.Body))
                _fluids.DescribeReserve(who.Body, view);
            if (s.Phase == IntimacyPhase.Idle)
            {
                view.Blocked = Enum.GetValues<IntimacyGroup>().Where(who.Blocks).ToArray();
                view.StartDelay = MathF.Round(Math.Max(0, (float) (s.NextInput - _time.CurTime).TotalSeconds), 2);
                (view.Focus, view.PartnerFocus) = FocusFor(s, who);
            }
            SendChoices(s, who, view);
            if (s.Phase == IntimacyPhase.Active && !s.Paused)
                DescribeClimax(s, who, view);
        }

        RaiseNetworkEvent(view, Filter.SinglePlayer(who.Player), recordReplay: false);
    }

    private void DescribeClimax(Session s, Participant who, IntimacyView view)
    {
        view.MayClimax = MayClimax(s, who);
        view.CanClimax = CanClimax(s, who);
        view.HoldBackCost = who.ClimaxAt != null && HasEnergy(who.Body, HoldBackCost(who)) ? HoldBackCost(who) : 0;
        if (who.ClimaxAt is { } deadline)
            view.ClimaxIn = Math.Max(0, MathF.Round((float) (deadline - _time.CurTime).TotalSeconds, 2));
        if (view.MayClimax)
        {
            view.Finish = who.Finish;
            view.Planned = Planned(s, who);
        }
        view.CanFinishEggs = CanFinishEggs(s, who);
        var bare = Accessible(who.Body, ContactSite.Groin);
        view.Routes = Routes(s, who);
        view.FinishRoutes = FinishRoutes(s, who);
        if (view.MayClimax && bare && Ejaculates(who.Body) && _fluids.Allowed(who.Body))
        {
            view.FloorUnits = _fluids.FloorUnits(who.Body, spill: false);
            view.Vessels = Vessels(who.Body);
        }
        view.CanFinishExternal = !s.Solo && view.MayClimax && CanExternal(s, who);
        view.CanFinishFace = view.CanFinishExternal && Accessible(s.Other(who).Body, ContactSite.Mouth);
        view.DepositsFluid = view.MayClimax && bare && Ejaculates(who.Body) && _fluids.CanDeposit(who.Body, who.Body);
        view.CanSelfFace = view.DepositsFluid && Accessible(who.Body, ContactSite.Mouth);
        if ((view.FinishRoutes != ConceptionRoute.None || view.Routes != ConceptionRoute.None) && WantsKnot(s, who))
            view.KnotSeconds = KnotDuration(who.Body, s.Other(who).Body);
    }
}
