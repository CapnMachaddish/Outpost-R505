using Content.Server.Chat.Systems;
using Content.Server.Nutrition.Components;
using Content.Shared._WG.RaceVulpkanin;
using Content.Shared.Bed.Sleep;
using Content.Shared.Cuffs.Components;
using Content.Shared.Inventory;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Standing;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._WG.RaceVulpkanin;

/// <summary>Whether a nose works right now, and what takes it away: a mask, a sealed helmet or a harsh smell.</summary>
public sealed partial class WGNoseSystem : EntitySystem
{
    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private StandingStateSystem _standing = default!;

    private static readonly string[] CoveringSlots = { "mask", "head" };

    /// <summary>Whether the nose works, telling its owner why not if asked to.</summary>
    public bool CanSmell(EntityUid uid, bool popup = true)
    {
        return TryComp<WGNoseComponent>(uid, out var nose) && Allow(uid, BodyRefusal(uid) ?? NoseRefusal((uid, nose)), popup);
    }

    /// <summary>Whether the body is up and has the use of its hands, telling its owner why not if asked to.</summary>
    public bool CanAct(EntityUid uid, bool popup = true)
    {
        return Allow(uid, BodyRefusal(uid), popup);
    }

    /// <summary>The sound of a sniff, for those close by.</summary>
    public void PlaySniff(EntityUid uid)
    {
        if (TryComp<WGNoseComponent>(uid, out var nose))
            _audio.PlayPvs(nose.SniffSound, uid);
    }

    /// <summary>A harsh smell: a sneeze, and no sense of smell for a while.</summary>
    public void Numb(Entity<WGNoseComponent> ent)
    {
        ent.Comp.NumbUntil = _timing.CurTime + ent.Comp.NumbFor;
        _chat.TryEmoteWithChat(ent, ent.Comp.Sneeze.Id, forceEmote: true);
    }

    /// <summary>Shows wisps of one kind to a nose's own player, in place of the last ones. None clears them.</summary>
    public void SendWisps(EntityUid uid, WGWispKind kind, EntityUid grid, List<WGWisp> wisps, float seconds)
    {
        if (!TryComp<ActorComponent>(uid, out var actor))
            return;

        RaiseNetworkEvent(new WGNoseWispsEvent
        {
            Kind = kind,
            Grid = grid.IsValid() ? GetNetEntity(grid) : NetEntity.Invalid,
            Wisps = wisps,
            Seconds = seconds,
        }, actor.PlayerSession);
    }

    private bool Allow(EntityUid uid, string? refusal, bool popup)
    {
        if (refusal == null)
            return true;

        if (popup)
            _popup.PopupEntity(Loc.GetString(refusal), uid, uid);
        return false;
    }

    private string? BodyRefusal(EntityUid uid)
    {
        if (!_mobState.IsAlive(uid) || HasComp<SleepingComponent>(uid))
            return "wg-nose-refuse-out";

        if (_standing.IsDown(uid))
            return "wg-nose-refuse-down";

        return TryComp<CuffableComponent>(uid, out var cuffs) && !cuffs.CanStillInteract ? "wg-nose-refuse-cuffed" : null;
    }

    /// <summary>Whether a mask or a sealed helmet is over the nose, whatever nose it is.</summary>
    public bool IsCovered(EntityUid uid)
    {
        foreach (var slot in CoveringSlots)
        {
            if (_inventory.TryGetSlotEntity(uid, slot, out var worn)
                && TryComp<IngestionBlockerComponent>(worn, out var blocker)
                && blocker.Enabled)
                return true;
        }

        return false;
    }

    private string? NoseRefusal(Entity<WGNoseComponent> ent)
    {
        if (IsCovered(ent))
            return "wg-nose-refuse-covered";

        return _timing.CurTime < ent.Comp.NumbUntil ? "wg-nose-refuse-numb" : null;
    }
}
