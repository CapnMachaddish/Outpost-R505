using System.Diagnostics.CodeAnalysis;
using Content.Server.Body.Components;
using Content.Server.Body.Systems;
using Content.Server.Forensics;
using Content.Shared._WG.MeridianTraits.Hemophage;
using Content.Shared._WG.RaceSlime;
using Content.Shared.Administration.Logs;
using Content.Shared.Body.Organ;
using Content.Shared.Chemistry;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Damage;
using Content.Shared.Database;
using Content.Shared.DoAfter;
using Content.Shared.FixedPoint;
using Content.Shared.Fluids.Components;
using Content.Shared.IdentityManagement;
using Content.Shared.Inventory;
using Content.Shared.Popups;
using Content.Shared.Verbs;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Player;
using Robust.Shared.Utility;

namespace Content.Server._WG.RaceSlime;

/// <summary>
/// Soaking up a puddle: a bare hand on the floor drinks it into the stomach, whatever it is, and it acts as any drink
/// does. Evidence in the liquid ends up on the slime.
/// </summary>
public sealed partial class WGSoakUpSystem : EntitySystem
{
    [Dependency] private BodySystem _body = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private ForensicsSystem _forensics = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private ISharedAdminLogManager _adminLog = default!;
    [Dependency] private ReactiveSystem _reactive = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private StomachSystem _stomach = default!;
    [Dependency] private WGSlimeReadySystem _ready = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGSoakUpComponent, GetVerbsEvent<InnateVerb>>(OnGetVerbs);
        SubscribeLocalEvent<WGSoakUpComponent, WGSoakUpDoAfterEvent>(OnSoaked);
    }

    private void OnGetVerbs(Entity<WGSoakUpComponent> ent, ref GetVerbsEvent<InnateVerb> args)
    {
        if (!args.CanInteract || !args.CanAccess || !HasComp<PuddleComponent>(args.Target))
            return;

        var target = args.Target;
        args.Verbs.Add(new InnateVerb
        {
            Act = () => TrySoak(ent, target),
            Text = Loc.GetString("wg-slime-soak-verb"),
            Message = Loc.GetString("wg-slime-soak-verb-message"),
            Icon = new SpriteSpecifier.Texture(new ResPath("/Textures/Interface/VerbIcons/drink.svg.192dpi.png")),
            Priority = 1,
        });
    }

    /// <summary>Presses a hand to a puddle, or says why not.</summary>
    public bool TrySoak(Entity<WGSoakUpComponent> ent, EntityUid puddle)
    {
        if (!CanSoak(ent, puddle, out _, out _, out _))
            return false;

        return _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, ent, ent.Comp.Delay, new WGSoakUpDoAfterEvent(), ent, target: puddle)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = true,
            MultiplyDelay = false,
        });
    }

    private bool CanSoak(
        Entity<WGSoakUpComponent> ent,
        EntityUid puddle,
        [NotNullWhen(true)] out Entity<SolutionComponent>? liquid,
        out Entity<StomachComponent> stomach,
        out FixedPoint2 room)
    {
        liquid = null;
        stomach = default;
        room = FixedPoint2.Zero;

        if (_ready.RefusesInSight(ent) || !TryComp<PuddleComponent>(puddle, out var spill) ||
            !_solutions.TryGetSolution(puddle, spill.SolutionName, out liquid, out var contents) || contents.Volume <= 0)
            return false;

        if (_inventory.TryGetSlotEntity(ent, "gloves", out _))
        {
            _ready.Tell(ent, "wg-slime-soak-gloves");
            return false;
        }

        if (_body.TryGetBodyOrganEntityComps<StomachComponent>(ent.Owner, out var stomachs))
            FindRoom(stomachs, out stomach, out room);

        if (room > 0)
            return true;

        _ready.Tell(ent, "wg-slime-soak-full");
        return false;
    }

    /// <summary>The stomach with the most room in it.</summary>
    private void FindRoom(List<Entity<StomachComponent, OrganComponent>> stomachs, out Entity<StomachComponent> stomach, out FixedPoint2 room)
    {
        stomach = default;
        room = FixedPoint2.Zero;
        foreach (var candidate in stomachs)
        {
            if (!_solutions.TryGetSolution(candidate.Owner, StomachSystem.DefaultSolutionName, out _, out var held) ||
                held.AvailableVolume <= room)
                continue;

            stomach = (candidate.Owner, candidate.Comp1);
            room = held.AvailableVolume;
        }
    }

    private void OnSoaked(Entity<WGSoakUpComponent> ent, ref WGSoakUpDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || args.Target is not { } puddle ||
            !CanSoak(ent, puddle, out var liquid, out var stomach, out var room))
            return;

        args.Handled = true;
        var drunk = _solutions.SplitSolution(liquid.Value, FixedPoint2.Min(ent.Comp.Amount, room));
        if (drunk.Volume <= 0)
            return;

        _adminLog.Add(LogType.Ingestion, LogImpact.Low,
            $"{ToPrettyString(ent):target} soaked up {SharedSolutionContainerSystem.ToPrettyString(drunk)} from the floor");
        TakeTraces(ent, puddle, drunk);

        _reactive.DoEntityReaction(ent, drunk, ReactionMethod.Ingestion);
        var drank = new WGDrankEvent(puddle, drunk);
        RaiseLocalEvent(ent, ref drank);

        var stings = drunk.GetTotalPrototypeQuantity(ent.Comp.Water) > drunk.Volume * ent.Comp.StingShare;
        _stomach.TryTransferSolution(stomach.Owner, drunk, stomach.Comp);

        _audio.PlayPvs(ent.Comp.Sound, ent);
        _popup.PopupEntity(Loc.GetString("wg-slime-soak-done-others", ("user", Identity.Entity(ent, EntityManager))), ent,
            Filter.PvsExcept(ent), true);
        if (!stings)
        {
            _ready.Tell(ent, "wg-slime-soak-done");
            return;
        }

        _ready.Tell(ent, "wg-slime-soak-sting");
        _damageable.TryChangeDamage(ent, ent.Comp.Sting, ignoreResistances: true, interruptsDoAfters: false);
    }

    /// <summary>What a scanner would have found in the puddle is found on the slime instead, until it is cleaned off.</summary>
    private void TakeTraces(EntityUid uid, EntityUid puddle, Solution drunk)
    {
        if (TryComp<ForensicsComponent>(puddle, out var traces))
            _forensics.CopyForensicsFrom(traces, uid);

        foreach (var dna in _forensics.GetSolutionsDNA(drunk))
        {
            EnsureComp<ForensicsComponent>(uid).DNAs.Add(dna);
        }
    }
}
