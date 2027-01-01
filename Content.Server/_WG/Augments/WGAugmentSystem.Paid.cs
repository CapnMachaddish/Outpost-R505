using System.Linq;
using System.Threading.Tasks;
using Content.Server.Cargo.Systems;
using Content.Server.GameTicking;
using Content.Shared._WG.Augments;
using Content.Shared.Body.Components;
using Content.Shared.Body.Organ;
using Content.Shared.Body.Part;
using Content.Shared.Humanoid;
using Content.Shared.Preferences;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Server._WG.Augments;

/// <summary>
/// Follows paid-for hardware through a round. A part bought in the creator is marked when its character spawns, and
/// the mark is what it is worth. Cut out of its body, the part is priced at what its augments sell back for, so it
/// sells at a depot like other loot; whoever ends a round with it in their body instead owns the augment as paid
/// for. Either way the character it was taken from loses it. A purchase has one mark and a copy of the part has
/// none, so nothing sells twice.
/// </summary>
public sealed partial class WGAugmentSystem
{
    [Dependency] private GameTicker _ticker = default!;

    /// <summary>Each player's last queued profile write.</summary>
    private readonly Dictionary<NetUserId, Task> _profileWrites = new();

    private void InitializePaid()
    {
        SubscribeLocalEvent<WGAugmentPaidComponent, PriceCalculationEvent>(OnPaidPrice);
        SubscribeLocalEvent<WGAugmentPaidComponent, EntityTerminatingEvent>(OnPaidTerminating);
        // BodyComponent's removal event is taken by SharedBodySystem; paid augments are only marked on humanoids.
        SubscribeLocalEvent<HumanoidAppearanceComponent, BodyPartRemovedEvent>(OnPartSevered);
    }

    /// <summary>Warns each character whose paid-for augments leave its body with a severed part.</summary>
    private void OnPartSevered(Entity<HumanoidAppearanceComponent> ent, ref BodyPartRemovedEvent args)
    {
        if (_ticker.RunLevel != GameRunLevel.InRound || TerminatingOrDeleted(ent) || TerminatingOrDeleted(args.Part))
            return;

        foreach (var (owner, ids) in SeveredMarks(ent, args.Part))
            WarnSevered(owner, ids);
    }

    /// <summary>The paid-for augments counted in a body that a part and everything under it carry, by owner.</summary>
    internal Dictionary<WGAugmentOwner, HashSet<ProtoId<WGAugmentPrototype>>> SeveredMarks(EntityUid body, Entity<BodyPartComponent> part)
    {
        var marks = new Dictionary<WGAugmentOwner, HashSet<ProtoId<WGAugmentPrototype>>>();
        foreach (var (child, childComp) in _body.GetBodyPartChildren(part, part.Comp))
        {
            Collect(child);
            foreach (var (organ, _) in _body.GetPartOrgans(child, childComp))
                Collect(organ);
        }

        return marks;

        void Collect(EntityUid uid)
        {
            if (!TryComp<WGAugmentPaidComponent>(uid, out var paid))
                return;

            foreach (var (id, mark) in paid.Augments)
            {
                if (mark.Owner is { } owner && mark.Body == body)
                    marks.GetOrNew(owner).Add(id);
            }
        }
    }

    private void WarnSevered(WGAugmentOwner owner, HashSet<ProtoId<WGAugmentPrototype>> ids, string message = "wg-augments-severed")
    {
        if (!_players.TryGetSessionById(owner.User, out var session)
            || _preferences.GetPreferencesOrNull(owner.User)?.Characters.GetValueOrDefault(owner.Slot) is not HumanoidCharacterProfile profile)
            return;

        var names = string.Join(", ", ids.Select(id => _proto.TryIndex(id, out var augment) ? WGAugmentRules.Name(augment, _proto) : id.Id));
        _chat.DispatchServerMessage(session, Loc.GetString(message, ("name", profile.Name), ("augments", names)));
    }

    /// <summary>A marked part outside the body it was counted in is worth what its augments sell back for.</summary>
    private void OnPaidPrice(Entity<WGAugmentPaidComponent> ent, ref PriceCalculationEvent args)
    {
        var body = BodyOf(ent);
        foreach (var (id, mark) in ent.Comp.Augments)
        {
            if (mark.Body != body && _proto.TryIndex(id, out var augment))
                args.Price += WGAugmentRules.Refund(augment);
        }
    }

    private void OnPaidTerminating(Entity<WGAugmentPaidComponent> ent, ref EntityTerminatingEvent args)
    {
        // Round cleanup deletes everything; only a part sold or destroyed during the round is lost.
        if (_ticker.RunLevel == GameRunLevel.InRound)
            LoseDestroyed(ent);
    }

    /// <summary>
    /// A marked part sold or destroyed outside its owner's body is lost to that character. One that goes with the
    /// body it is in, or with a body being deleted in the same breath, is not.
    /// </summary>
    internal Task LoseDestroyed(Entity<WGAugmentPaidComponent> ent)
    {
        var body = BodyOf(ent);
        var lost = ent.Comp.Augments
            .Where(a => a.Value.Owner != null && a.Value.Body != body && !BeingDeleted(a.Value.Body))
            .GroupBy(a => a.Value.Owner!.Value, a => new WGAugmentPick(a.Key, a.Value.Index));
        return Task.WhenAll(lost.Select(owned => Revoke(owned.Key, owned.ToHashSet(), "wg-augments-destroyed")).ToList());
    }

    private bool BeingDeleted(EntityUid uid)
    {
        return !Deleted(uid) && (LifeStage(uid) >= EntityLifeStage.Terminating || EntityManager.IsQueuedForDeletion(uid));
    }

    /// <summary>The part or organ of a body that carries an augment, in the limb it is picked for.</summary>
    private EntityUid? Holder(EntityUid uid, WGAugmentPick pick)
    {
        if (!_proto.TryIndex(pick.Augment, out var augment) || !TryComp<BodyComponent>(uid, out var comp))
            return null;

        Entity<BodyComponent> body = (uid, comp);
        return augment.Kind switch
        {
            WGAugmentKind.Limb => FindLimb(body, new WGAugmentPlace(augment.Slot, pick.Index))?.Id,
            WGAugmentKind.Organ => OrganIn(body, augment.Slot),
            WGAugmentKind.Upgrade => UpgradeTarget(body, augment, pick.Index),
            _ => null,
        };
    }

    /// <summary>The body a part or organ is in.</summary>
    private EntityUid? BodyOf(EntityUid uid)
    {
        return CompOrNull<BodyPartComponent>(uid)?.Body ?? CompOrNull<OrganComponent>(uid)?.Body;
    }

    /// <summary>The character's marks on copies of an augment, wherever they are.</summary>
    private List<(WGAugmentPaidComponent Paid, EntityUid Part, WGAugmentMark Mark)> Marks(WGAugmentOwner owner, ProtoId<WGAugmentPrototype> id)
    {
        var marks = new List<(WGAugmentPaidComponent, EntityUid, WGAugmentMark)>();
        var query = AllEntityQuery<WGAugmentPaidComponent>();
        while (query.MoveNext(out var uid, out var paid))
        {
            if (paid.Augments.TryGetValue(id, out var mark) && mark.Owner == owner)
                marks.Add((paid, uid, mark));
        }

        return marks;
    }

    /// <summary>Marks the paid-for augments a body spawned with as its character's, in place of last life's marks.</summary>
    internal void MarkPaid(EntityUid body, HumanoidCharacterProfile profile, WGAugmentOwner owner)
    {
        var unmarked = WGAugmentRules.Copies(WGAugmentRules.Less(profile.AugmentUnlocks, profile.AugmentFound));
        var cleared = new HashSet<ProtoId<WGAugmentPrototype>>();
        foreach (var pick in ReadPicks(body))
        {
            var id = pick.Augment;
            if (unmarked.GetValueOrDefault(id) <= 0 || Holder(body, pick) is not { } holder)
                continue;

            if (cleared.Add(id))
            {
                foreach (var old in Marks(owner, id))
                {
                    old.Paid.Augments.Remove(id);
                }
            }

            unmarked[id]--;
            EnsureComp<WGAugmentPaidComponent>(holder).Augments[id] = new WGAugmentMark(owner, body, pick.Index);
        }
    }

    /// <summary>
    /// A copy of a paid-for augment sold in the creator is sold with its hardware, which is worth nothing after.
    /// Hardware that has left the character's body can't be sold: the mark stays on it for whoever has it.
    /// </summary>
    /// <param name="index">Which of the limbs in its slot the copy was picked for; null if it was picked for none.</param>
    /// <param name="copies">How many copies the character has paid for, this one among them.</param>
    /// <returns>Whether the sale pays.</returns>
    public bool SellPaid(NetUserId user, int slot, ProtoId<WGAugmentPrototype> id, byte? index, int copies)
    {
        var marks = Marks(new WGAugmentOwner(user, slot), id)
            .OrderBy(m => m.Mark.Index != index)
            .ThenBy(m => BodyOf(m.Part) != m.Mark.Body)
            .ToList();

        // The hardware of these is gone from the character already.
        var givenUp = _givenUp.GetValueOrDefault((new WGAugmentOwner(user, slot), id));
        if (copies <= givenUp)
            return false;

        // One that never reached a body has no mark. With none of those, it is a copy moved to this limb.
        if (marks.Count == 0 || marks[0].Mark.Index != index && marks.Count + givenUp < copies)
            return true;

        // A dead body's hardware is the forfeit the respawn takes; selling it first would make dying cost half.
        var (paid, part, mark) = marks[0];
        if (BodyOf(part) == mark.Body && !_mobState.IsDead(mark.Body))
        {
            paid.Augments.Remove(id);
            return true;
        }

        paid.Augments[id] = mark with { Owner = null };
        return false;
    }

    /// <summary>
    /// The unlocks of a character that keeps these picks after the round, and in <paramref name="backed"/> the picks
    /// that are paid for. One whose part in its body is marked is, and becomes the character's; another character's
    /// mark is noted in <paramref name="taken"/>. Else it takes a copy the profile owns that has no mark, as one with
    /// a mark on a part elsewhere isn't there to take, or whose marked part is in another limb it was moved from.
    /// Those in <paramref name="gone"/> were elsewhere when the body was read before, and have lost their marks since.
    /// </summary>
    private List<ProtoId<WGAugmentPrototype>> ClaimPaid(EntityUid body,
        PlayedCharacter played,
        WGAugmentOwner owner,
        HumanoidCharacterProfile profile,
        IEnumerable<WGAugmentPick> picks,
        HashSet<WGAugmentPick> carried,
        out HashSet<WGAugmentPick> backed,
        out Dictionary<WGAugmentOwner, HashSet<WGAugmentPick>> taken,
        List<ProtoId<WGAugmentPrototype>>? gone = null)
    {
        backed = new HashSet<WGAugmentPick>();
        taken = new Dictionary<WGAugmentOwner, HashSet<WGAugmentPick>>();
        var unlocks = new List<ProtoId<WGAugmentPrototype>>();
        var owned = WGAugmentRules.Copies(WGAugmentRules.Less(profile.AugmentUnlocks, profile.AugmentFound));

        // Marked hardware still in the body that no pick below is for.
        var idle = owned.Keys.ToDictionary(id => id, id => Marks(owner, id).Count(m => BodyOf(m.Part) == body));

        foreach (var copies in picks.OrderBy(pick => pick.Index).GroupBy(pick => pick.Augment))
        {
            var id = copies.Key;
            if (!_proto.TryIndex(id, out var augment) || augment.Price <= 0)
                continue;

            var marks = Marks(owner, id);
            var unmarked = owned.GetValueOrDefault(id) - marks.Count - (gone?.Count(copy => copy == id) ?? 0);
            var claimed = new HashSet<EntityUid>();
            foreach (var pick in copies)
            {
                if (!carried.Contains(pick)
                    || Holder(body, pick) is not { } holder
                    || !TryComp<WGAugmentPaidComponent>(holder, out var paid)
                    || !paid.Augments.TryGetValue(id, out var mark))
                    continue;

                if (mark.Owner is { } victim && victim != owner)
                    taken.GetOrNew(victim).Add(new WGAugmentPick(id, mark.Index));
                paid.Augments[id] = new WGAugmentMark(owner, body, pick.Index);
                claimed.Add(holder);
                backed.Add(pick);
            }

            var moved = marks.Count(m => BodyOf(m.Part) == body && !claimed.Contains(m.Part));
            foreach (var pick in copies)
            {
                if (backed.Contains(pick))
                    continue;

                if (unmarked > 0)
                {
                    unmarked--;
                    if (carried.Contains(pick) && Holder(body, pick) is { } holder)
                        EnsureComp<WGAugmentPaidComponent>(holder).Augments[id] = new WGAugmentMark(owner, body, pick.Index);
                }
                else if (moved > 0)
                {
                    moved--;
                }
                else
                {
                    continue;
                }

                backed.Add(pick);
            }

            unlocks.AddRange(copies.Where(backed.Contains).Select(pick => pick.Augment));
            if (idle.ContainsKey(id))
                idle[id] = moved;
        }

        // Copies neither picked nor spawned with, as of an augment the species can't take, are still there to be sold.
        // So is one the body still carries though its pick was taken off or no longer fits.
        var picked = WGAugmentRules.Copies(WGAugmentRules.Picked(profile).Select(pick => pick.Augment));
        var spawned = WGAugmentRules.Copies(played.Fitted().Select(pick => pick.Augment));
        foreach (var (id, copies) in owned)
        {
            var spare = Math.Max(0, copies - Math.Max(picked.GetValueOrDefault(id), spawned.GetValueOrDefault(id)));
            spare += Math.Clamp(copies - spare - backed.Count(pick => pick.Augment == id), 0, idle[id]);
            for (var i = 0; i < spare; i++)
            {
                unlocks.Add(id);
            }
        }

        return unlocks;
    }

    /// <summary>
    /// Gives up the character's marks on parts its body no longer carries, so whoever keeps one owns it without
    /// taking anything more from this character.
    /// </summary>
    /// <returns>The copies given up.</returns>
    private List<ProtoId<WGAugmentPrototype>> ReleasePaid(EntityUid? body, WGAugmentOwner owner)
    {
        var released = new List<ProtoId<WGAugmentPrototype>>();
        var query = AllEntityQuery<WGAugmentPaidComponent>();
        while (query.MoveNext(out var uid, out var paid))
        {
            foreach (var (id, mark) in paid.Augments.Where(a => a.Value.Owner == owner).ToList())
            {
                if (body != null && BodyOf(uid) == body)
                    continue;

                paid.Augments[id] = mark with { Owner = null };
                released.Add(id);
            }
        }

        return released;
    }

    /// <summary>
    /// Takes augments off the profile of the character they were taken from, online or not, once someone else has
    /// kept or sold the hardware, telling them with <paramref name="message"/>.
    /// </summary>
    internal Task Revoke(WGAugmentOwner victim, HashSet<WGAugmentPick> picks, string message = "wg-augments-stolen")
    {
        // The victim's body is read like any other: these slots no longer count as changed in the creator.
        if (_played.TryGetValue(victim.User, out var played) && played.Slot == victim.Slot)
        {
            foreach (var place in played.Spawned.Where(s => picks.Contains(new(s.Value.Augment, s.Key.Index))).Select(s => s.Key).ToList())
                played.Spawned.Remove(place);
            played.SpawnedImplants.ExceptWith(picks);
        }

        var givenUp = GiveUp(victim, picks.Select(pick => pick.Augment).ToList());
        return Queued(victim.User, () => RevokeProfile(victim, picks, message, givenUp));
    }

    private async Task RevokeProfile(WGAugmentOwner victim, HashSet<WGAugmentPick> picks, string message, GivenUpCopies givenUp)
    {
        using var _ = givenUp;
        try
        {
            var name = string.Empty;
            var names = string.Empty;
            if (!await _preferences.EditHardware(victim.User, victim.Slot, profile =>
                {
                    name = profile.Name;
                    names = string.Join(", ", picks.Where(pick => profile.AugmentUnlocks.Contains(pick.Augment))
                        .Select(pick => WGAugmentRules.Name(_proto.Index(pick.Augment), _proto)));
                    givenUp.Dispose();
                    return Without(profile, picks);
                }))
                return;

            Log.Info($"{name} of user {victim.User} lost augments ({message}): {string.Join(", ", picks)}.");
            if (_players.TryGetSessionById(victim.User, out var session))
                _chat.DispatchServerMessage(session, Loc.GetString(message, ("name", name), ("augments", names)));
            _preferences.ResendPreferences(victim.User);
        }
        catch (Exception e)
        {
            Log.Error($"Failed to take stolen augments off {victim.User}'s character {victim.Slot}: {e}");
        }
    }

    /// <summary>
    /// Runs a write to a player's profiles after the ones queued before it, so two that read the stored profile
    /// first don't save over each other's change.
    /// </summary>
    private Task Queued(NetUserId user, Func<Task> write)
    {
        var task = After(_profileWrites.GetValueOrDefault(user) ?? Task.CompletedTask, write);
        _profileWrites[user] = task;
        return task;
    }

    /// <summary>Runs another system's write to a player's profiles in turn with the augments' own. It logs its own failure.</summary>
    internal Task QueueProfileWrite(NetUserId user, Func<Task> write)
    {
        return Queued(user, write);
    }

    private static async Task After(Task previous, Func<Task> write)
    {
        // Every queued write logs its own failure.
        await previous.ContinueWith(_ => { }, TaskContinuationOptions.ExecuteSynchronously);
        await write();
    }

    /// <summary>The profile without the augments, their picks and a copy of each unlock; null if it owns none of them.</summary>
    private HumanoidCharacterProfile? Without(HumanoidCharacterProfile profile, HashSet<WGAugmentPick> picks)
    {
        var owned = picks.Where(pick => profile.AugmentUnlocks.Contains(pick.Augment)).ToList();
        return owned.Count == 0 ? null : WGAugmentRules.Without(profile, owned, _proto);
    }
}
