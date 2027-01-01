using System.Linq;
using Content.Server._WG.WolfChem.Narcotics;
using Content.Server.Administration.Logs;
using Content.Server.Popups;
using Content.Server.Stack;
using Content.Shared._NF.Contraband.BUI;
using Content.Shared._NF.Contraband.Events;
using Content.Shared._WG.Bench;
using Content.Shared.Contraband;
using Content.Shared.Database;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Mobs.Components;
using Content.Shared.Tag;
using Robust.Server.GameObjects;

namespace Content.Server._WG.Bench;

/// <summary>The court's evidence console: judges are paid cash for drugs and smuggling crates, by the UN exchange's rates.</summary>
public sealed partial class WGEvidenceConsoleSystem : EntitySystem
{
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private StackSystem _stacks = default!;
    [Dependency] private TagSystem _tags = default!;
    [Dependency] private UserInterfaceSystem _ui = default!;
    [Dependency] private WGNarcoticGoodsSystem _narcotics = default!;

    private const string Cash = "SpaceCash";

    public override void Initialize()
    {
        base.Initialize();
        Subs.BuiEvents<WGEvidenceConsoleComponent>(WGEvidenceConsoleUiKey.Key, subs =>
        {
            subs.Event<BoundUIOpenedEvent>(OnOpened);
            subs.Event<ContrabandPalletAppraiseMessage>(OnAppraise);
            subs.Event<ContrabandPalletSellMessage>(OnHandIn);
        });
    }

    private void OnOpened(Entity<WGEvidenceConsoleComponent> ent, ref BoundUIOpenedEvent args) => UpdateUi(ent);

    private void OnAppraise(Entity<WGEvidenceConsoleComponent> ent, ref ContrabandPalletAppraiseMessage args) => UpdateUi(ent);

    private void UpdateUi(Entity<WGEvidenceConsoleComponent> ent)
    {
        var (pay, evidence) = Appraise(ent);
        _ui.SetUiState(ent.Owner, WGEvidenceConsoleUiKey.Key, new ContrabandPalletConsoleInterfaceState(pay, evidence.Count, true));
    }

    /// <summary>What the evidence lying by a console pays, and the evidence itself.</summary>
    public (int Pay, HashSet<EntityUid> Evidence) Appraise(Entity<WGEvidenceConsoleComponent> ent)
    {
        var evidence = new HashSet<EntityUid>();
        var credits = 0;
        var street = 0.0;
        foreach (var item in _lookup.GetEntitiesInRange(ent.Owner, ent.Comp.Range, LookupFlags.Dynamic | LookupFlags.Sundries))
        {
            var narcotic = _tags.HasTag(item, WGNarcoticGoodsSystem.Tag);
            if (evidence.Contains(item) || EntityManager.IsQueuedForDeletion(item) || Transform(item).Anchored
                || !narcotic && (MetaData(item).EntityPrototype?.ID is not { } id || !ent.Comp.Crates.Contains(id))
                || !TryComp<ContrabandComponent>(item, out var contraband) || !contraband.TurnInValues.TryGetValue(ent.Comp.Rate, out var value)
                || HoldsMob(item))
                continue;

            // Drugs are weighed together by their street value, as at the exchange.
            value = _narcotics.TurnIn(item, value, ref street, evidence);
            if (value <= 0)
                continue;

            credits += value;
            evidence.Add(item);
        }

        return (credits * ent.Comp.CashEach, evidence);
    }

    /// <summary>Whether someone is inside a thing, however deep.</summary>
    private bool HoldsMob(EntityUid uid)
    {
        var children = Transform(uid).ChildEnumerator;
        while (children.MoveNext(out var child))
        {
            if (HasComp<MobStateComponent>(child) || HoldsMob(child))
                return true;
        }

        return false;
    }

    private void OnHandIn(Entity<WGEvidenceConsoleComponent> ent, ref ContrabandPalletSellMessage args)
    {
        HandIn(ent, args.Actor);
        UpdateUi(ent);
    }

    /// <summary>Takes in the evidence by a console and pays for it. Drugs too few to earn anything are left where they lie.</summary>
    public int HandIn(Entity<WGEvidenceConsoleComponent> ent, EntityUid judge)
    {
        var (pay, evidence) = Appraise(ent);
        if (pay <= 0)
        {
            _popup.PopupEntity(Loc.GetString("wg-evidence-none"), ent, judge);
            return 0;
        }

        _adminLog.Add(LogType.Action, LogImpact.Medium,
            $"{ToPrettyString(judge):player} handed in evidence at {ToPrettyString(ent)} for {pay}: {string.Join(", ", evidence.Select(item => ToPrettyString(item).ToString()))}");
        // Gone before anything is paid, so a second hand-in the same tick finds nothing.
        foreach (var item in evidence)
            Del(item);

        foreach (var stack in _stacks.SpawnMultiple(Cash, pay, Transform(judge).Coordinates))
            _hands.PickupOrDrop(judge, stack);

        _popup.PopupEntity(Loc.GetString("wg-evidence-paid", ("pay", pay)), ent, judge);
        return pay;
    }
}
