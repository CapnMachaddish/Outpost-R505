using System.Linq;
using System.Threading.Tasks;
using Content.Server._NF.CryoSleep;
using Content.Server._WG.Crossing;
using Content.Server.Chat.Managers;
using Content.Server.Mind;
using Content.Server.Preferences.Managers;
using Content.Server.Traits;
using Content.Shared._Shitmed.BodyEffects.Subsystems;
using Content.Shared._WG.Augments;
using Content.Shared._WG.BioAugments;
using Content.Shared.Body.Components;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.GameTicking;
using Content.Shared.Ghost;
using Content.Shared.Humanoid;
using Content.Shared.Mobs.Systems;
using Content.Shared.Preferences;
using Robust.Server.Player;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Augments;

/// <summary>
/// Keeps a character's augments in step with its body. When it goes into cryo or the round ends with it alive in the
/// body it spawned in, the paid-for cyberware still in that body is written to its profile, so what was lost is gone
/// and what the round put in without being paid for ends with the round. A character that respawns, is dead at the
/// end or ends up in another body loses all of it; one asleep in cryo is out of play until it wakes, so nothing
/// after takes them. A pick that never reached the body was never there to lose, so it and its unlock stay. Which
/// of it sells back in the creator is in <c>WGAugmentSystem.Paid.cs</c>.
/// </summary>
public sealed partial class WGAugmentSystem
{
    [Dependency] private IServerPreferencesManager _preferences = default!;
    [Dependency] private IChatManager _chat = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private CryoSleepSystem _cryoSleep = default!;
    [Dependency] private MindSystem _mind = default!;
    [Dependency] private MobStateSystem _mobState = default!;

    /// <summary>The character a player spawned as this round: its slot, its mind, its body and the augments it spawned with.</summary>
    internal sealed record PlayedCharacter(int Slot,
        EntityUid Mind,
        EntityUid Body,
        Dictionary<WGAugmentPlace, WGAugmentChoice> Spawned,
        HashSet<WGAugmentPick> SpawnedImplants)
    {
        /// <summary>The picks that never reached the body: it had no part or organ to take them.</summary>
        public HashSet<WGAugmentPick> Unfitted { get; init; } = new();

        /// <summary>The picks its body spawned with.</summary>
        public HashSet<WGAugmentPick> Fitted()
        {
            return Spawned.Select(s => new WGAugmentPick(s.Value.Augment, s.Key.Index))
                .Concat(SpawnedImplants)
                .Where(pick => !Unfitted.Contains(pick))
                .ToHashSet();
        }
    }

    private readonly Dictionary<NetUserId, PlayedCharacter> _played = new();

    /// <summary>Characters asleep in cryo: saved going in, and back in play only if they wake.</summary>
    private readonly Dictionary<NetUserId, PlayedCharacter> _asleep = new();

    private void InitializePersistence()
    {
        // After traits, so augments under a trait's limbs are put back before the paid marks go on.
        SubscribeLocalEvent<PlayerSpawnCompleteEvent>(OnPlayerSpawnComplete, after: new[] { typeof(TraitSystem) });
        SubscribeLocalEvent<BodyComponent, CryosleepBeforeMindRemovedEvent>(OnCryosleep);
        SubscribeLocalEvent<BodyComponent, CryosleepWakeUpEvent>(OnCryoWakeUp);
        SubscribeLocalEvent<BodyComponent, EntityTerminatingEvent>(OnSleepingBodyDeleted);
        SubscribeLocalEvent<RoundEndedEvent>(OnRoundEnded);
        SubscribeLocalEvent<WGCrossingCameEvent>(OnCameOver);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ =>
        {
            _played.Clear();
            _asleep.Clear();
            RaiseNetworkEvent(new WGBioDeploymentEvent(null, null));
        });
    }

    private void OnPlayerSpawnComplete(PlayerSpawnCompleteEvent args)
    {
        // A job that spawns its own entity (a borg, the station AI) never wears the character's body or its augments.
        if (!HasComp<HumanoidAppearanceComponent>(args.Mob))
            return;

        // Selection is locked once a player joins, so the selected slot is the one that spawned.
        WGAugmentSpawnSlot? slot = null;
        if (_preferences.GetPreferencesOrNull(args.Player.UserId) is { SelectedCharacter: HumanoidCharacterProfile selected } prefs
            && selected.Name == args.Profile.Name
            && _mind.TryGetMind(args.Mob, out var mind, out _))
            slot = new WGAugmentSpawnSlot(prefs.SelectedCharacterIndex, mind);

        ReapplyOverTraits(args.Mob, args.Profile);
        OnSpawned(args.Mob, args.Player.UserId, args.Profile, slot);
    }

    [Dependency] private Content.Server._WG.SideServer.WGSideServerManager _side = default!;

    /// <summary>Notes which augments a character spawned with, and marks the paid-for ones as its own.</summary>
    internal void OnSpawned(EntityUid mob, NetUserId user, HumanoidCharacterProfile profile, WGAugmentSpawnSlot? spawnSlot)
    {
        var unfitted = Unfitted(mob, profile);
        if (unfitted.Count > 0)
            Log.Warning($"User {user}'s {profile.Name} spawned without picked augments: {string.Join(", ", unfitted)}.");

        if (spawnSlot is not { } slot)
            return;

        if (profile.BioAugments.Length > 0 && WGBioOrder.Organic(profile, _proto)
            && !WGBioOrder.HasCyberware(profile, _proto))
            Bio.Restore(mob, profile.BioAugments, newRound: true);

        // On a side server the body has them for the round, and nothing that becomes of them is the character's.
        if (_side.IsSide)
            return;

        Track(user, new PlayedCharacter(slot.Slot,
            slot.Mind,
            mob,
            new(profile.Augments),
            new(profile.AugmentImplants)) { Unfitted = unfitted });

        if (_preferences.GetPreferencesOrNull(user)?.Characters.GetValueOrDefault(slot.Slot) is HumanoidCharacterProfile stored)
            MarkPaid(mob, stored, new WGAugmentOwner(user, slot.Slot));
    }

    /// <summary>
    /// Somebody is back from the other server, which was a sleep for their augments. From here on they can lose them again.
    /// What the body came back without stays with the character, as nobody can tell whether it was ever in it.
    /// </summary>
    private void OnCameOver(ref WGCrossingCameEvent args)
    {
        Bio.SetSleeping(args.Body, false);
        if (_side.IsSide
            || _preferences.GetPreferencesOrNull(args.User) is not { SelectedCharacter: HumanoidCharacterProfile profile } prefs
            || !_mind.TryGetMind(args.Body, out var mind, out _))
            return;

        var slot = prefs.SelectedCharacterIndex;
        Track(args.User, new PlayedCharacter(slot, mind, args.Body, new(profile.Augments), new(profile.AugmentImplants)) { Unfitted = Unfitted(args.Body, profile) });
        MarkPaid(args.Body, profile, new WGAugmentOwner(args.User, slot));
    }

    internal void Track(NetUserId user, PlayedCharacter character)
    {
        _played[user] = character;
        _asleep.Remove(user);
        SendBioDeployment(user);
    }

    /// <summary>The profile's picks a freshly spawned body doesn't carry.</summary>
    internal HashSet<WGAugmentPick> Unfitted(EntityUid uid, HumanoidCharacterProfile profile)
    {
        var unfitted = new HashSet<WGAugmentPick>();
        if (!TryComp<BodyComponent>(uid, out var comp))
            return unfitted;

        Entity<BodyComponent> body = (uid, comp);
        foreach (var (place, choice) in profile.Augments)
        {
            if (!_proto.TryIndex(choice.Augment, out var augment))
                continue;

            var fitted = augment.Kind switch
            {
                WGAugmentKind.Limb => FindLimb(body, place) is { } limb && Prototype(limb.Id) == augment.Part?.Id,
                WGAugmentKind.Organ => OrganIn(body, place.Slot) is { } organ && Prototype(organ) == augment.Organ?.Id,
                WGAugmentKind.Missing => FindLimb(body, place) == null,
                _ => true,
            };
            if (!fitted)
                unfitted.Add(new WGAugmentPick(choice.Augment, place.Index));
        }

        var carried = ReadImplants(uid);
        unfitted.UnionWith(profile.AugmentImplants.Where(i => !carried.Contains(i)));
        return unfitted;
    }

    private void OnCryosleep(EntityUid uid, BodyComponent body, CryosleepBeforeMindRemovedEvent args)
    {
        if (args.User is { } user
            && _played.TryGetValue(user, out var played)
            && _mind.TryGetMind(uid, out var mind, out _)
            && mind == played.Mind)
        {
            // A clone going to sleep is not the body the augments were in.
            if (uid != played.Body)
            {
                Forfeit(user, played, "wg-augments-forfeit-dead");
                return;
            }

            // Out of play from here: the stored body is deleted when its player goes to the lobby or it expires.
            Bio.SetSleeping(uid, true);
            SaveBody(user, played, uid);
            _played.Remove(user);
            _asleep[user] = played;
        }
    }

    private void OnCryoWakeUp(EntityUid uid, BodyComponent body, CryosleepWakeUpEvent args)
    {
        if (args.User is { } user && _asleep.Remove(user, out var played) && uid == played.Body)
        {
            Bio.SetSleeping(uid, false);
            _played[user] = played;
        }
    }

    /// <summary>Cryo discards the saved body on expiry or lobby return without sending a wake-up event.</summary>
    private void OnSleepingBodyDeleted(Entity<BodyComponent> body, ref EntityTerminatingEvent args)
    {
        foreach (var (user, asleep) in _asleep)
        {
            if (asleep.Body != body.Owner)
                continue;

            _asleep.Remove(user);
            SendBioDeployment(user);
            return;
        }
    }

    private void OnRoundEnded(RoundEndedEvent args)
    {
        SaveAllAtRoundEnd();
    }

    /// <summary>Saves or forfeits every character in play. One asleep in cryo was saved going in.</summary>
    internal Task SaveAllAtRoundEnd()
    {
        return Task.WhenAll(_played.ToList().Select(p => SaveAtRoundEnd(p.Key, p.Value)).OfType<Task>().ToList());
    }

    /// <summary>
    /// Keeps a character's paid-for augments if it ends the round alive in its own body, or alive with its player
    /// ghosted out of it, and takes them all if it is a corpse, a clone, a ghost role or a new character. One in cryo
    /// kept them going in.
    /// </summary>
    internal Task? SaveAtRoundEnd(NetUserId user, PlayedCharacter played)
    {
        if (_mind.TryGetMind(user, out var mind)
            && mind.Value.Owner == played.Mind
            && !Deleted(played.Body)
            && !_mobState.IsDead(played.Body)
            && (mind.Value.Comp.OwnedEntity == played.Body
                || HasComp<GhostComponent>(mind.Value.Comp.OwnedEntity) && !_mind.TryGetMind(played.Body, out _, out _)))
            return SaveBody(user, played, played.Body);

        // A character its player gave to another mind lives on, and keeps what is still in it.
        if (!Deleted(played.Body) && !_mobState.IsDead(played.Body) && EntityManager.System<RaceDiona.WGBorrowedBodySystem>().BelongsTo(played.Body, user))
            return SaveBody(user, played, played.Body);

        return _cryoSleep.HasCryosleepingBody(user) ? null : Forfeit(user, played, "wg-augments-forfeit-dead");
    }

    /// <summary>Writes the cyberware in a body to the profile of the character it belongs to.</summary>
    /// <returns>The profile save, or null if nothing changed.</returns>
    internal Task? SaveBody(NetUserId user, PlayedCharacter played, EntityUid body)
    {
        if (!_players.TryGetSessionById(user, out _))
            return SaveBodyOffline(user, played, body);

        if (!_preferences.TryGetCachedPreferences(user, out var prefs)
            || prefs.Characters.GetValueOrDefault(played.Slot) is not HumanoidCharacterProfile profile)
            return null;

        // A character it was taken from no longer owns it.
        var updated = Reconcile(user, played, body, profile, out var taken, out var released);
        var saves = taken.Select(t => Revoke(t.Key, t.Value)).ToList();
        if (updated != null || released.Count > 0)
        {
            saves.Add(Save(user, played.Slot,
                latest => Carried(latest, profile, updated, released, user, played, body),
                GiveUp(new WGAugmentOwner(user, played.Slot), released)));
        }

        return saves.Count == 0 ? null : Task.WhenAll(saves);
    }

    /// <summary>
    /// The profile as it is now with the cyberware read from the body, which had to wait for a payment. If its cyberware was
    /// changed since then, it is counted with the body again. Null if there is nothing to change.
    /// </summary>
    private HumanoidCharacterProfile? Carried(HumanoidCharacterProfile latest, HumanoidCharacterProfile before, HumanoidCharacterProfile? updated,
        List<ProtoId<WGAugmentPrototype>> released, NetUserId user, PlayedCharacter played, EntityUid body)
    {
        if (ReferenceEquals(latest, before))
            return updated;

        if (latest.BioAugments != before.BioAugments
            || !WGAugmentRules.SameCopies(latest.AugmentUnlocks, before.AugmentUnlocks)
            || latest.Augments.Count != before.Augments.Count
            || latest.Augments.Except(before.Augments).Any()
            || !latest.AugmentImplants.SetEquals(before.AugmentImplants))
            return Deleted(body) ? null : Reconcile(user, played, body, latest, out _, out _, released);

        return updated == null ? null : latest.WithBioAugments(updated.BioAugments)
            .WithAugments(updated.Augments)
            .WithAugmentImplants(updated.AugmentImplants)
            .WithAugmentUnlocks(updated.AugmentUnlocks)
            .WithAugmentFound(updated.AugmentFound);
    }

    /// <summary>Writes the cyberware in the body of a player who has left to their stored profile.</summary>
    internal async Task SaveBodyOffline(NetUserId user, PlayedCharacter played, EntityUid body)
    {
        // Cryo may expire while this write waits for the profile or a previous save.
        var mutations = Bio.CaptureDna(body);
        var revokes = new List<Task>();
        await Queued(user, async () =>
        {
            try
            {
                var name = string.Empty;
                if (await _preferences.EditHardware(user, played.Slot, profile =>
                    {
                        name = profile.Name;
                        if (mutations.Length > 0)
                            return mutations == profile.BioAugments ? null : profile.WithBioAugments(mutations);

                        if (Deleted(body))
                            return null;

                        var updated = Reconcile(user, played, body, profile, out var taken, out _);
                        revokes.AddRange(taken.Select(t => Revoke(t.Key, t.Value)));
                        return updated;
                    }))
                {
                    Log.Info($"Offline user {user}'s {name} kept the augments in their body.");
                    // They may be back by now, with the profile as it was.
                    _preferences.ResendPreferences(user);
                }
            }
            catch (Exception e)
            {
                Log.Error($"Failed to save the augments of offline user {user}'s character {played.Slot}: {e}");
            }
        });

        // Not awaited inside the queue: a victim's queue may be waiting on this player's.
        await Task.WhenAll(revokes);
    }

    /// <summary>
    /// The profile with the paid-for cyberware the body carries, and the characters it was taken from in
    /// <paramref name="taken"/>; null if the profile is already in step. <paramref name="released"/> has the character's own
    /// paid-for copies that aren't in the body.
    /// </summary>
    private HumanoidCharacterProfile? Reconcile(NetUserId user,
        PlayedCharacter played,
        EntityUid body,
        HumanoidCharacterProfile profile,
        out Dictionary<WGAugmentOwner, HashSet<WGAugmentPick>> taken,
        out List<ProtoId<WGAugmentPrototype>> released,
        List<ProtoId<WGAugmentPrototype>>? gone = null)
    {
        released = new();
        var mutations = Bio.CaptureDna(body);
        if (mutations.Length > 0)
        {
            // DNA cannot inherit a paid mark from a donor, even after forced surgery.
            taken = new();
            return mutations == profile.BioAugments ? null : profile.WithBioAugments(mutations);
        }

        var installed = ReadBody(body, played.Spawned, profile.Augments);
        var augments = new Dictionary<WGAugmentPlace, WGAugmentChoice>();
        foreach (var place in profile.Augments.Keys.Concat(played.Spawned.Keys).Concat(installed.Keys).Distinct())
        {
            var picked = profile.Augments.TryGetValue(place, out var p) ? p : (WGAugmentChoice?) null;
            var spawned = played.Spawned.TryGetValue(place, out var s) ? s : (WGAugmentChoice?) null;

            // A place changed in the creator since the spawn keeps the new pick; it reaches the body next round.
            if (picked != spawned)
            {
                if (picked is { } kept)
                    augments[place] = kept;
            }
            else if (installed.TryGetValue(place, out var found))
            {
                augments[place] = found;
            }
            else if (picked is { } unfitted && played.Unfitted.Contains(new WGAugmentPick(unfitted.Augment, place.Index)))
            {
                augments[place] = unfitted;
            }
        }

        // Implants changed in the creator since the spawn are kept as picked; else the body's are, with the ones
        // that never went in.
        var carried = ReadImplants(body);
        var candidates = profile.AugmentImplants.SetEquals(played.SpawnedImplants)
            ? carried.Concat(played.SpawnedImplants.Where(played.Unfitted.Contains)).ToHashSet()
            : profile.AugmentImplants.ToHashSet();
        var implants = FitImplants(body, profile, played, augments, candidates);

        // Only paid-for hardware outlasts the round, whoever paid for it; what the round put in unpaid ends with it.
        var owner = new WGAugmentOwner(user, played.Slot);
        var unlocks = ClaimPaid(body,
            played,
            owner,
            profile,
            augments.Select(a => new WGAugmentPick(a.Value.Augment, a.Key.Index)).Concat(implants),
            installed.Select(i => new WGAugmentPick(i.Value.Augment, i.Key.Index)).Concat(carried).ToHashSet(),
            out var backed,
            out taken,
            gone);
        released = ReleasePaid(body, owner);

        bool Kept(WGAugmentPick pick) => backed.Contains(pick) || _proto.TryIndex(pick.Augment, out var a) && a.Price == 0;
        foreach (var place in augments.Where(a => !Kept(new WGAugmentPick(a.Value.Augment, a.Key.Index))).Select(a => a.Key).ToList())
            augments.Remove(place);
        implants = FitImplants(body, profile, played, augments, implants.Where(Kept).ToHashSet());

        if (mutations == profile.BioAugments
            && augments.Count == profile.Augments.Count
            && augments.All(a => profile.Augments.TryGetValue(a.Key, out var c) && c == a.Value)
            && implants.SetEquals(profile.AugmentImplants)
            && WGAugmentRules.SameCopies(unlocks, profile.AugmentUnlocks)
            && profile.AugmentFound.Count == 0)
            return null;

        return profile.WithBioAugments(mutations)
            .WithAugments(augments)
            .WithAugmentImplants(implants)
            .WithAugmentUnlocks(unlocks)
            .WithAugmentFound(new List<ProtoId<WGAugmentPrototype>>());
    }

    /// <summary>
    /// The implants that fit the parts the choices leave. The character's own come first and what the round put in
    /// unpaid comes last, so a kit's autosurgeon never takes the place of an implant that was paid for.
    /// </summary>
    private HashSet<WGAugmentPick> FitImplants(EntityUid body,
        HumanoidCharacterProfile profile,
        PlayedCharacter played,
        Dictionary<WGAugmentPlace, WGAugmentChoice> augments,
        HashSet<WGAugmentPick> candidates)
    {
        HashSet<WGAugmentPick> Valid(IEnumerable<WGAugmentPick> implants)
        {
            return WGAugmentRules.ValidateImplants(profile.Species,
                augments,
                implants,
                profile.TraitPreferences,
                _proto,
                _factory,
                profile.Biotype,
                profile.BodyRig != null);
        }

        bool Marked(WGAugmentPick pick)
        {
            return TryComp<WGAugmentPaidComponent>(Holder(body, pick), out var paid)
                   && paid.Augments.ContainsKey(pick.Augment);
        }

        bool Own(WGAugmentPick pick)
        {
            return played.SpawnedImplants.Contains(pick) || profile.AugmentImplants.Contains(pick);
        }

        var fitted = Valid(candidates.Where(Own));
        foreach (var id in candidates.Where(c => !Own(c)).OrderByDescending(Marked).ThenBy(c => c.Augment.Id).ThenBy(c => c.Index).ToList())
        {
            var grown = Valid(fitted.Append(id));
            if (grown.Count > fitted.Count)
                fitted = grown;
        }

        return fitted;
    }

    /// <summary>
    /// The augments a body carries in its slots: each slot's part or organ that is one. A limb keeps the style it was
    /// picked with, else gets the one trait limbs wear. Missing limbs and plating are kept as picked.
    /// </summary>
    internal Dictionary<WGAugmentPlace, WGAugmentChoice> ReadBody(EntityUid uid,
        IReadOnlyDictionary<WGAugmentPlace, WGAugmentChoice> spawned,
        IReadOnlyDictionary<WGAugmentPlace, WGAugmentChoice> picked)
    {
        var found = new Dictionary<WGAugmentPlace, WGAugmentChoice>();
        if (!TryComp<BodyComponent>(uid, out var bodyComp))
            return found;

        Entity<BodyComponent> body = (uid, bodyComp);
        foreach (var augment in _proto.EnumeratePrototypes<WGAugmentPrototype>().OrderBy(a => a.Order).ThenBy(a => a.ID))
        {
            if (augment.Kind == WGAugmentKind.Upgrade)
                continue;

            var count = Count(body, augment.Slot);
            for (var i = 0; i < count; i++)
            {
                var place = new WGAugmentPlace(augment.Slot, (byte) i);
                if (found.ContainsKey(place))
                    continue;

                var present = augment.Kind switch
                {
                    WGAugmentKind.Limb => FindLimb(body, place) is { } limb
                                          && Prototype(limb.Id) == augment.Part?.Id
                                          && !IsStockChild(limb.Id),
                    WGAugmentKind.Organ => OrganIn(body, place.Slot) is { } organ && Prototype(organ) == augment.Organ?.Id,
                    WGAugmentKind.Missing => FindLimb(body, place) == null && Picked(spawned, place, augment) != null,
                    _ => Picked(spawned, place, augment) != null,
                };
                if (!present)
                    continue;

                var style = Picked(spawned, place, augment)?.Style ?? Picked(picked, place, augment)?.Style;
                if (style == null && augment.Styled && _proto.TryIndex(WGAugmentRules.TraitLimbStyle, out var traitStyle)
                    && WGAugmentRules.StyleFits(traitStyle, place.Slot))
                    style = WGAugmentRules.TraitLimbStyle;
                found[place] = new WGAugmentChoice(augment.ID, style);
            }
        }

        return found;
    }

    /// <summary>The implants a body carries: every upgrade whose components a part or organ for it has.</summary>
    internal HashSet<WGAugmentPick> ReadImplants(EntityUid uid)
    {
        var found = new HashSet<WGAugmentPick>();
        if (!TryComp<BodyComponent>(uid, out var bodyComp))
            return found;

        Entity<BodyComponent> body = (uid, bodyComp);
        foreach (var augment in _proto.EnumeratePrototypes<WGAugmentPrototype>())
        {
            if (augment.Kind != WGAugmentKind.Upgrade || Surgeon(augment) is not { } surgeon)
                continue;

            var count = Count(body, augment.Slot);
            for (var i = 0; i < count; i++)
            {
                if (UpgradeTarget(body, augment, i) is { } target && _autoSurgeon.WgHasUpgrade(target, surgeon))
                    found.Add(new WGAugmentPick(augment.ID, (byte) i));
            }
        }

        return found;
    }

    /// <summary>Every augment in a body, in slot order with a part's implants after it: what a scan shows.</summary>
    public List<ProtoId<WGAugmentPrototype>> ReadInstalled(EntityUid uid)
    {
        return ReadPicks(uid).Select(pick => pick.Augment).ToList();
    }

    /// <summary>Every augment in a body and the limb it is in, in slot order with a part's implants after it.</summary>
    private List<WGAugmentPick> ReadPicks(EntityUid uid)
    {
        var none = new Dictionary<WGAugmentPlace, WGAugmentChoice>();
        return ReadBody(uid, none, none).Select(found => new WGAugmentPick(found.Value.Augment, found.Key.Index))
            .Concat(ReadImplants(uid))
            .Select(pick => (Pick: pick, Augment: _proto.Index(pick.Augment)))
            .OrderBy(a => a.Augment.Slot)
            .ThenBy(a => a.Pick.Index)
            .ThenBy(a => a.Augment.Kind == WGAugmentKind.Upgrade)
            .ThenBy(a => a.Augment.ID)
            .Select(a => a.Pick)
            .ToList();
    }

    private static WGAugmentChoice? Picked(IReadOnlyDictionary<WGAugmentPlace, WGAugmentChoice> choices,
        WGAugmentPlace place,
        WGAugmentPrototype augment)
    {
        return choices.TryGetValue(place, out var choice) && choice.Augment == augment.ID ? choice : null;
    }

    private string? Prototype(EntityUid uid) => MetaData(uid).EntityPrototype?.ID;

    /// <summary>Whether a hand or foot is the one its limb comes with, so it isn't an augment of its own.</summary>
    private bool IsStockChild(EntityUid part)
    {
        return _body.GetParentPartOrNull(part) is { } parent
               && TryComp<GenerateChildPartComponent>(parent, out var generate)
               && generate.Id.Id == Prototype(part);
    }

    /// <summary>The organ in an organ slot, if the body has one there.</summary>
    private EntityUid? OrganIn(Entity<BodyComponent> body, WGAugmentSlot slot)
    {
        if (WGAugmentRules.OrganSlot(slot) is not { } organSlot)
            return null;

        var partType = WGAugmentRules.PartSlot(slot) == "head" ? BodyPartType.Head : BodyPartType.Torso;
        if (_body.GetBodyChildrenOfType(body, partType, body.Comp).FirstOrDefault() is not { Id.Valid: true } part
            || !_containers.TryGetContainer(part.Id, SharedBodySystem.GetOrganContainerId(organSlot), out var container))
            return null;

        return container.ContainedEntities.FirstOrDefault() is { Valid: true } organ ? organ : null;
    }

    /// <summary>
    /// A player respawning with <c>ghostrespawn</c> instead of cryo leaves their character behind, as if cloned: it
    /// loses its augments and their unlocks, so priced ones have to be bought again.
    /// </summary>
    /// <returns>The profile save, or null if nothing was taken.</returns>
    public Task? ForfeitAugments(ICommonSession session)
    {
        if (_cryoSleep.HasCryosleepingBody(session.UserId) || !_played.TryGetValue(session.UserId, out var played))
            return null;

        return Forfeit(session.UserId, played, "wg-augments-forfeit");
    }

    /// <summary>
    /// Takes the augments a character spawned with and their unlocks off it, online or not. Whoever takes its
    /// hardware off the body it left owns it. What was picked in the creator since the spawn never reached the body,
    /// so it stays.
    /// </summary>
    /// <returns>The profile save, or null if nothing was taken.</returns>
    internal Task? Forfeit(NetUserId user, PlayedCharacter played, string message)
    {
        _played.Remove(user);
        SendBioDeployment(user);
        var owner = new WGAugmentOwner(user, played.Slot);
        var givenUp = GiveUp(owner, ReleasePaid(null, owner));
        if (!_players.TryGetSessionById(user, out var session))
            return Queued(user, () => ForfeitOffline(user, played, givenUp));

        if (_preferences.GetPreferencesOrNull(user)?.Characters.GetValueOrDefault(played.Slot) is not HumanoidCharacterProfile profile
            || Stripped(profile, played) == null)
        {
            givenUp.Dispose();
            return null;
        }

        _chat.DispatchServerMessage(session, Loc.GetString(message, ("name", profile.Name)));
        Log.Info($"User {user}'s {profile.Name} lost their augments ({message}).");
        return Save(user, played.Slot, latest => Stripped(latest, played), givenUp);
    }

    internal Task ForfeitOffline(NetUserId user, PlayedCharacter played)
    {
        var owner = new WGAugmentOwner(user, played.Slot);
        return ForfeitOffline(user, played, GiveUp(owner, ReleasePaid(null, owner)));
    }

    private async Task ForfeitOffline(NetUserId user, PlayedCharacter played, GivenUpCopies givenUp)
    {
        using var _ = givenUp;
        try
        {
            if (!await _preferences.EditHardware(user, played.Slot, profile =>
                {
                    givenUp.Dispose();
                    return Stripped(profile, played);
                }))
                return;

            Log.Info($"Offline user {user}'s character {played.Slot} lost their augments.");
            // They may be back by now, with the profile as it was.
            _preferences.ResendPreferences(user);
        }
        catch (Exception e)
        {
            Log.Error($"Failed to take the augments off offline user {user}'s character {played.Slot}: {e}");
        }
    }

    /// <summary>
    /// The profile without the augments and implants the character's body spawned with, or their unlocks; null if it
    /// has none of them to lose.
    /// </summary>
    private HumanoidCharacterProfile? Stripped(HumanoidCharacterProfile profile, PlayedCharacter played)
    {
        var spawned = played.Fitted();
        var ids = spawned.Select(pick => pick.Augment).ToHashSet();
        return profile.BioAugments.Length > 0 || WGAugmentRules.Picked(profile).Any(spawned.Contains) || profile.AugmentUnlocks.Any(ids.Contains)
            ? WGAugmentRules.Without(profile, spawned, _proto).WithBioAugments("")
            : null;
    }

    /// <param name="givenUp">What the edit takes off the character that its body no longer has.</param>
    private async Task Save(NetUserId user, int slot, Func<HumanoidCharacterProfile, HumanoidCharacterProfile?> edit, GivenUpCopies? givenUp = null)
    {
        using var _ = givenUp;
        try
        {
            await _preferences.EditHardware(user, slot, latest =>
            {
                var changed = edit(latest);
                givenUp?.Dispose();
                return changed;
            });
            _preferences.ResendPreferences(user);
        }
        catch (Exception e)
        {
            Log.Error($"Failed to save the augments of {user}'s character {slot}: {e}");
        }
    }
}
