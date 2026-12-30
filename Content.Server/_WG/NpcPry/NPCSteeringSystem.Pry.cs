using Content.Server._WG.NpcPry;
using Content.Server._WG.Numob;
using Content.Shared.DoAfter;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Prying.Components;
using Robust.Shared.Prototypes;

namespace Content.Server.NPC.Systems;

/// <summary>Stops NPCs retrying a door they can't pry open.</summary>
public sealed partial class NPCSteeringSystem
{
    [Dependency] private SharedHandsSystem _wgHands = default!;
    [Dependency] private MobItemUseSystem _wgItems = default!;
    [Dependency] private MobNeedSystem _wgNeeds = default!;

    private static readonly ProtoId<MobNeedPrototype> WgPryNeed = "PryOpen";

    /// <summary>Pry starts on one door, without a long gap between them, before the NPC gives up on it.</summary>
    private const int PryMaxAttempts = 3;

    /// <summary>A gap this long between attempts starts the count again.</summary>
    private static readonly TimeSpan PryAttemptWindow = TimeSpan.FromSeconds(30);

    private static readonly TimeSpan PryGiveUpTime = TimeSpan.FromSeconds(60);

    /// <summary>Counts a pry start on <paramref name="door"/>; false once the NPC has given up on it.</summary>
    private bool TryNotePryAttempt(EntityUid uid, EntityUid door)
    {
        var memory = EnsureComp<WGNpcPryMemoryComponent>(uid);
        var now = _timing.CurTime;

        if (memory.Door != door)
        {
            memory.Door = door;
            memory.Attempts = 0;
            memory.GiveUpUntil = TimeSpan.Zero;
        }
        else if (now < memory.GiveUpUntil)
        {
            // Given up bare-handed, it tries again once it has a prying tool in hand.
            if (!memory.GaveUpBare || !WgHoldsPryTool(uid))
                return false;

            memory.Attempts = 0;
            memory.GiveUpUntil = TimeSpan.Zero;
        }
        else if (now - memory.LastAttempt > PryAttemptWindow)
            memory.Attempts = 0;

        memory.LastAttempt = now;
        if (++memory.Attempts <= PryMaxAttempts)
            return true;

        memory.Attempts = 0;
        memory.GiveUpUntil = now + PryGiveUpTime;
        memory.GaveUpBare = !WgHoldsPryTool(uid);
        return false;
    }
    /// <summary>
    /// Starts prying a door as the NPC can. A numob pries as a player does, by the cheapest means its need layer finds
    /// (<see cref="MobNeedSystem"/>): a prying tool it carries, taken into a hand; else one lying elsewhere aboard,
    /// which it leaves to fetch; else its bare hands, which only an unpowered door gives way to. Any other NPC pries
    /// with its own body, as before. False when the numob leaves the door to fetch a tool, so the move fails and its
    /// plan fetches it.
    /// </summary>
    private bool WgTryPry(EntityUid uid, EntityUid door, out DoAfterId? id)
    {
        id = null;
        if (!HasComp<NumobComponent>(uid))
        {
            _pryingSystem.TryPry(door, uid, out id, uid);
            return true;
        }

        // A fetch for a prying tool that leads through another dead door pries that one by hand.
        var fetch = !_wgNeeds.IsFetching(uid, WgPryNeed);
        if (_wgNeeds.TryMeet(uid, WgPryNeed, door, out var met, fetch) && met.Item is { } tool)
        {
            if (!met.Carried && _wgNeeds.Post(uid, WgPryNeed, door))
                return false;

            if (met.Carried && _wgItems.TryTake(uid, tool))
            {
                _pryingSystem.TryPry(door, uid, out id, tool);
                return true;
            }
        }

        // Bare hands: a body that pries, as a person's does, uses its own, else the plain hand pry.
        if (HasComp<PryingComponent>(uid))
            _pryingSystem.TryPry(door, uid, out id, uid);
        else
            _pryingSystem.TryPry(door, uid, out id);
        return true;
    }

    /// <summary>Whether the NPC holds a prying tool.</summary>
    private bool WgHoldsPryTool(EntityUid uid)
    {
        foreach (var held in _wgHands.EnumerateHeld(uid))
        {
            if (HasComp<PryingComponent>(held))
                return true;
        }

        return false;
    }
}
