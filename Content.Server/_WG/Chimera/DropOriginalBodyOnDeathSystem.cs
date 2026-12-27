using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Content.Server._NF.Medical.Components;
using Content.Server.Body.Components;
using Content.Server.Chat.Managers;
using Content.Server.Polymorph.Components;
using Content.Shared.Body.Systems;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Examine;
using Content.Shared.FixedPoint;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.IdentityManagement;
using Content.Shared.Inventory;
using Content.Shared.Mind;
using Content.Shared.Mind.Components;
using Content.Shared.Mobs;
using Content.Shared.Polymorph;
using Content.Shared.Popups;
using Content.Shared.Storage;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.Chimera;

/// <summary>
/// Drops the original body out of a dead polymorph with <see cref="DropOriginalBodyOnDeathComponent"/>.
/// </summary>
public sealed partial class DropOriginalBodyOnDeathSystem : EntitySystem
{
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedBodySystem _body = default!;
    [Dependency] private IChatManager _chat = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private ISharedPlayerManager _player = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedMindSystem _mind = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedSolutionContainerSystem _solution = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<DropOriginalBodyOnDeathComponent, MobStateChangedEvent>(OnMobStateChanged);
        SubscribeLocalEvent<DropOriginalBodyOnDeathComponent, BeforeGibbedEvent>(OnBeforeGibbed);
        SubscribeLocalEvent<DropOriginalBodyOnDeathComponent, PolymorphedEvent>(OnPolymorphed);
        SubscribeLocalEvent<DropOriginalBodyOnDeathComponent, MindRemovedMessage>(OnMindRemoved);
        SubscribeLocalEvent<ChimeraTurnCooldownComponent, ExaminedEvent>(OnCooldownExamined);
    }

    /// <summary>
    /// Whether Letoferol may turn this body; false for a medical bounty patient, whose body comes back from every
    /// fleshbeast it becomes, and while its turn cooldown runs.
    /// </summary>
    public bool CanTurn(EntityUid uid)
    {
        if (HasComp<MedicalBountyComponent>(uid))
            return false;

        return !TryComp<ChimeraTurnCooldownComponent>(uid, out var cooldown) || _timing.CurTime >= cooldown.ReadyAt;
    }

    private void OnCooldownExamined(Entity<ChimeraTurnCooldownComponent> ent, ref ExaminedEvent args)
    {
        var left = ent.Comp.ReadyAt - _timing.CurTime;
        if (left <= TimeSpan.Zero)
            return;

        args.PushMarkup(Loc.GetString("wg-chimera-turn-cooldown-examine", ("time", FormatTime(left))));
    }

    private string FormatTime(TimeSpan time)
    {
        return Loc.GetString("wg-chimera-turn-cooldown-time",
            ("minutes", (int) time.TotalMinutes),
            ("seconds", time.Seconds));
    }

    private void OnMobStateChanged(Entity<DropOriginalBodyOnDeathComponent> ent, ref MobStateChangedEvent args)
    {
        if (args.NewMobState == MobState.Dead)
            DropOriginal(ent, false);
    }

    /// <summary>Gibbing a living mob skips its death, so the body drops before the gib instead.</summary>
    private void OnBeforeGibbed(Entity<DropOriginalBodyOnDeathComponent> ent, ref BeforeGibbedEvent args)
    {
        DropOriginal(ent, true);
    }

    /// <summary>
    /// A cure reverts the mob and deletes it. Its polymorph keeps the victim's gear on the body instead of dropping
    /// anything, so what the mob carries is dropped here rather than deleted with it.
    /// </summary>
    private void OnPolymorphed(Entity<DropOriginalBodyOnDeathComponent> ent, ref PolymorphedEvent args)
    {
        // DropOriginal removes the polymorph before raising this and drops the corpse's items itself.
        if (!args.IsRevert || !HasComp<PolymorphedEntityComponent>(ent))
            return;

        DropCarried(ent);
    }

    /// <summary>Drops what the mob wears, holds and keeps in its internal storage to the floor.</summary>
    private void DropCarried(EntityUid ent)
    {
        if (_inventory.TryGetContainerSlotEnumerator(ent, out var slots))
        {
            while (slots.MoveNext(out var slot))
            {
                _inventory.TryUnequip(ent, slot.ID, true, true);
            }
        }

        foreach (var held in _hands.EnumerateHeld(ent))
        {
            _hands.TryDrop(ent, held, checkActionBlocker: false);
        }

        if (TryComp<StorageComponent>(ent, out var storage))
            _container.EmptyContainer(storage.Container, true);
    }

    private void OnMindRemoved(Entity<DropOriginalBodyOnDeathComponent> ent, ref MindRemovedMessage args)
    {
        ent.Comp.LastMind = args.Mind.Owner;
    }

    /// <summary>The mob's mind, also when it went along with the brain of a severed head.</summary>
    private bool TryGetMind(Entity<DropOriginalBodyOnDeathComponent> ent, out EntityUid mindId, [NotNullWhen(true)] out MindComponent? mind)
    {
        if (_mind.TryGetMind(ent, out mindId, out mind))
            return true;

        if (ent.Comp.LastMind is not { } last || !TryComp(last, out mind) || !HasComp<BrainComponent>(mind.OwnedEntity))
            return false;

        mindId = last;
        return true;
    }

    /// <summary>
    /// Puts the body the mob was polymorphed from next to it, purged and holding the mob's mind, then collapses the
    /// husk so a body that can be turned again doesn't farm a corpse each time.
    /// </summary>
    private void DropOriginal(Entity<DropOriginalBodyOnDeathComponent> ent, bool gibbing)
    {
        if (!TryComp<PolymorphedEntityComponent>(ent, out var polymorphed))
            return;

        var original = polymorphed.Parent;
        var config = polymorphed.Configuration;

        // Removed first: a revert-on-death polymorph would otherwise swap the corpse for the body next update.
        RemComp(ent, polymorphed);

        // What the fleshbeast carried falls out with the body instead of staying locked on the corpse.
        DropCarried(ent);

        if (TerminatingOrDeleted(original))
            return;

        Purge(original, ent.Comp.PurgedReagents);
        _transform.DropNextTo(original, ent.Owner);

        if (ent.Comp.TurnCooldown > TimeSpan.Zero)
            EnsureComp<ChimeraTurnCooldownComponent>(original).ReadyAt = _timing.CurTime + ent.Comp.TurnCooldown;

        if (TryGetMind(ent, out var mindId, out var mind))
        {
            _mind.TransferTo(mindId, original, mind: mind);

            if (ent.Comp.TurnCooldown > TimeSpan.Zero && _player.TryGetSessionById(mind.UserId, out var session))
            {
                _chat.DispatchServerMessage(session,
                    Loc.GetString("wg-chimera-turn-cooldown-message", ("time", FormatTime(ent.Comp.TurnCooldown))));
            }
        }

        var ev = new PolymorphedEvent(ent, original, true);
        RaiseLocalEvent(ent, ref ev);

        _audio.PlayPvs(config.ExitPolymorphSound, original);
        _popup.PopupEntity(Loc.GetString(ent.Comp.Popup, ("body", Identity.Entity(original, EntityManager))),
            original,
            PopupType.Medium);

        Collapse(ent, gibbing);
    }

    /// <summary>
    /// Deletes the husk's organs so nothing can be harvested or sold from it, then bursts it unless a gib is already
    /// under way.
    /// </summary>
    private void Collapse(EntityUid husk, bool gibbing)
    {
        foreach (var organ in _body.GetBodyOrgans(husk).ToList())
        {
            Del(organ.Id);
        }

        if (!gibbing)
            _body.GibBody(husk);
    }

    /// <summary>Removes the reagents from the body's own solutions and those of its organs, such as the stomach.</summary>
    private void Purge(EntityUid body, List<ProtoId<ReagentPrototype>> reagents)
    {
        if (reagents.Count == 0)
            return;

        PurgeSolutions(body, reagents);
        foreach (var organ in _body.GetBodyOrgans(body))
        {
            PurgeSolutions(organ.Id, reagents);
        }
    }

    private void PurgeSolutions(EntityUid uid, List<ProtoId<ReagentPrototype>> reagents)
    {
        foreach (var (_, soln) in _solution.EnumerateSolutions(uid))
        {
            var solution = soln.Comp.Solution;
            var removed = false;
            foreach (var reagent in reagents)
            {
                var quantity = solution.GetTotalPrototypeQuantity(reagent);
                if (quantity <= FixedPoint2.Zero)
                    continue;

                // Blood-borne copies carry DNA data, so match on the prototype alone.
                solution.RemoveReagent(reagent, quantity, ignoreReagentData: true);
                removed = true;
            }

            if (removed)
                _solution.UpdateChemicals(soln);
        }
    }
}
