using System.Linq;
using Content.Server.Power.Components;
using Content.Shared.Construction.Components;
using Content.Shared.Database;
using Content.Shared.IdentityManagement;
using Content.Shared.Popups;
using Content.Shared.Wires;

namespace Content.Server._WG.AiCoreCell;

public sealed partial class WGAiCoreCellSystem
{
    /// <summary>Least time between two warnings about one core being unwrenched.</summary>
    private static readonly TimeSpan WarningInterval = TimeSpan.FromSeconds(5);

    private void InitializeMoving()
    {
        SubscribeLocalEvent<WGAiCoreCellComponent, PanelChangedEvent>(OnPanelChanged);
        SubscribeLocalEvent<WGAiCoreCellComponent, UnanchorAttemptEvent>(OnUnanchorAttempt);
        SubscribeLocalEvent<WGAiCoreCellComponent, AnchorStateChangedEvent>(OnAnchorChanged);
    }

    /// <summary>The cell comes out only through the open panel, and the AI hears of it being opened.</summary>
    private void OnPanelChanged(Entity<WGAiCoreCellComponent> ent, ref PanelChangedEvent args)
    {
        _slots.SetLock(ent, WGAiCoreCellComponent.Slot, !args.Open);
        if (args.Open)
            Tell(ent, Loc.GetString("wg-ai-core-panel-open"), true);
    }

    /// <summary>
    /// The AI's bolts stop a wrench at once. Without them it takes longer than on any other machine, and the AI and everyone
    /// near are warned as it starts.
    /// </summary>
    private void OnUnanchorAttempt(Entity<WGAiCoreCellComponent> ent, ref UnanchorAttemptEvent args)
    {
        if (args.Cancelled)
            return;

        if (BoltsHold(ent))
        {
            args.Cancel();
            _popup.PopupEntity(Loc.GetString("wg-ai-core-bolts-hold"), ent, args.User, PopupType.MediumCaution);
            return;
        }

        if (ent.Comp.UnwrenchAccess.Count > 0 && !_access.FindAccessTags(args.User).Any(tag => ent.Comp.UnwrenchAccess.Contains(tag)))
        {
            args.Cancel();
            _popup.PopupEntity(Loc.GetString("wg-ai-core-no-access"), ent, args.User, PopupType.MediumCaution);
            return;
        }

        args.Delay += ent.Comp.ExtraUnwrenchTime;
        ent.Comp.Wrenches.Add((args.User, args.Tool));
        if (_timing.CurTime < ent.Comp.NextWarning)
            return;

        ent.Comp.NextWarning = _timing.CurTime + WarningInterval;
        _audio.PlayPvs(ent.Comp.UnwrenchSound, ent);
        Tell(ent, Loc.GetString("wg-ai-core-unwrenching", ("user", Identity.Name(args.User, EntityManager))), true);
        _adminLog.Add(LogType.Anchor, LogImpact.Medium, $"{ToPrettyString(args.User):user} started to unwrench the AI core {ToPrettyString(ent):core}");
    }

    private void OnAnchorChanged(Entity<WGAiCoreCellComponent> ent, ref AnchorStateChangedEvent args)
    {
        if (args.Detaching || args.Reanchoring || LifeStage(ent) != EntityLifeStage.MapInitialized)
            return;

        if (!args.Anchored)
        {
            ent.Comp.Wrenches.Clear();
            SetBolts(ent, false);
        }

        // The cell takes over at once, not at the next look.
        if (TryComp<ApcPowerReceiverComponent>(ent, out var power))
            Look(ent, power, 0f);

        Tell(ent, Loc.GetString(args.Anchored ? "wg-ai-core-wrenched-down" : "wg-ai-core-loose"));
    }
}
