using System.Linq;
using System.Numerics;
using Content.Server._Mono.Body.Systems;
using Content.Server._WG.Augments;
using Content.Server._WG.BodyRig;
using Content.Server.Polymorph.Components;
using Content.Shared._Onyx.Wounds;
using Content.Shared._WG.Augments;
using Content.Shared._WG.Biotype;
using Content.Shared._WG.BodyRig;
using Content.Shared._WG.InnateOrgans;
using Content.Shared._WG.Traits;
using Content.Shared._WG.Wolfmed.Body;
using Content.Shared.Body.Components;
using Content.Shared.Body.Organ;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Cloning;
using Content.Shared.Humanoid;
using Content.Shared.Polymorph;
using Content.Shared.Rejuvenate;
using Robust.Shared.Configuration;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.InnateOrgans;

/// <summary>
/// Puts the organs picked in the character studio in a body, and keeps them there while its limbs are refitted. An
/// organ lost in play stays lost, but for a rejuvenation.
/// </summary>
public sealed partial class InnateOrganSystem : EntitySystem
{
    [Dependency] private BodyRigSystem _bodyRig = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private SharedBodySystem _body = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedWGBiotypeSystem _biotype = default!;
    [Dependency] private WGAugmentSystem _augments = default!;
    [Dependency] private WGDamageBuffSystem _buffs = default!;
    [Dependency] private WingedFlightSystem _wings = default!;

    private static readonly ProtoId<WoundPrototype> ChassisWound = "IpcMechanicalDamageWound";

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<BodyComponent, WGApplyInnateOrgansEvent>(OnApply);
        SubscribeLocalEvent<WGInnateOrgansComponent, BodyRigPresentEvent>(OnBodyRigPresent);
        SubscribeLocalEvent<WGInnateOrgansComponent, CloningEvent>(OnCloned);
        SubscribeLocalEvent<WGInnateOrgansComponent, PolymorphedEvent>(OnPolymorphed);
        SubscribeLocalEvent<WGInnateOrgansComponent, RejuvenateEvent>(OnRejuvenate,
            after: new[] { typeof(BodyRejuvenateSystem), typeof(BodyRigSystem) });
        InitializeGrants();
    }

    private void OnApply(Entity<BodyComponent> ent, ref WGApplyInnateOrgansEvent args)
    {
        if (LifeStage(ent) < EntityLifeStage.MapInitialized || TerminatingOrDeleted(ent))
            return;

        SetPicks(ent, args.Profile.InnateOrgans);
    }

    /// <summary>The organs picked for a body, for its clones.</summary>
    public List<WGOrganPick>? GetPicks(EntityUid uid)
    {
        return CompOrNull<WGInnateOrgansComponent>(uid)?.Picks;
    }

    /// <summary>The gas the lungs picked for a body breathe, or null for its species'.</summary>
    public WGBreath? Breathes(EntityUid uid)
    {
        return GetPicks(uid) is { } picks ? InnateOrganRules.Breathes(picks, _proto) : null;
    }

    /// <summary>
    /// Gives a body picked organs. The ones it was given before are only put back where the body was rebuilt around
    /// them; other picks replace them all.
    /// </summary>
    public void SetPicks(EntityUid uid, IReadOnlyList<WGOrganPick> picks)
    {
        if (!TryComp<BodyComponent>(uid, out var body))
            return;

        if (!TryComp<WGInnateOrgansComponent>(uid, out var organs))
        {
            if (picks.Count == 0)
                return;

            organs = AddComp<WGInnateOrgansComponent>(uid);
        }
        else if (!WGOrganPick.Same(organs.Picks, picks))
        {
            foreach (var pick in organs.Picks)
            {
                TakeOut((uid, body), pick);
            }

            organs.Organs.Clear();
            organs.Lost.Clear();
        }

        organs.Picks = picks.ToList();
        Restore((uid, organs));
    }

    private void OnBodyRigPresent(Entity<WGInnateOrgansComponent> ent, ref BodyRigPresentEvent args)
    {
        // Raised for a single limb that came off as well, whose organs are lost and stay so.
        Restore(ent);
        UpdateWings(ent);
    }

    private void OnCloned(Entity<WGInnateOrgansComponent> ent, ref CloningEvent args)
    {
        SetPicks(args.Target, ent.Comp.Picks);
    }

    /// <summary>A transformed body that still looks like its owner keeps the organs its owner had.</summary>
    private void OnPolymorphed(Entity<WGInnateOrgansComponent> ent, ref PolymorphedEvent args)
    {
        if (args.IsRevert
            || !TryComp<PolymorphedEntityComponent>(args.NewEntity, out var polymorphed)
            || !polymorphed.Configuration.TransferHumanoidAppearance
            || !HasComp<HumanoidAppearanceComponent>(args.NewEntity))
            return;

        SetPicks(args.NewEntity,
            ent.Comp.Picks.Where(pick => _proto.TryIndex(pick.Option, out var option) && !ent.Comp.Lost.Contains(option.Slot)).ToList());
    }

    private void OnRejuvenate(Entity<WGInnateOrgansComponent> ent, ref RejuvenateEvent args)
    {
        ent.Comp.Lost.Clear();
        Restore(ent);
    }

    /// <summary>Puts in the picked organs that aren't where they belong, but for those lost in play.</summary>
    private void Restore(Entity<WGInnateOrgansComponent> ent)
    {
        if (!TryComp<BodyComponent>(ent, out var body) || TerminatingOrDeleted(ent))
            return;

        foreach (var pick in ent.Comp.Picks)
        {
            if (!_proto.TryIndex(pick.Option, out var option)
                || option.Adult && !InnateOrganRules.AdultEnabled(_cfg)
                || ent.Comp.Lost.Contains(option.Slot)
                || Host((ent, body), pick, option) is not { } host)
                continue;

            if (ent.Comp.Organs.TryGetValue(option.Slot, out var there)
                && !TerminatingOrDeleted(there)
                && CompOrNull<OrganComponent>(there)?.Body == ent.Owner
                && Transform(there).ParentUid is var part
                && (part == host || !Attached((ent, body), part)))
                continue;

            if (Build((ent, body), pick, option, host) is { } organ)
                ent.Comp.Organs[option.Slot] = organ;
        }
    }

    /// <summary>Whether a part is on the body. One that is just coming off isn't, though its organs still count as the body's.</summary>
    private bool Attached(Entity<BodyComponent> body, EntityUid part)
    {
        return _body.GetBodyChildren(body, body.Comp).Any(child => child.Id == part);
    }

    /// <summary>The part an organ goes in: the one picked, else its home, as a custom body may turn out to lack the first.</summary>
    private EntityUid? Host(Entity<BodyComponent> body, WGOrganPick pick, WGOrganOptionPrototype option)
    {
        return PartAt(body, pick.Host) ?? PartAt(body, option.Home);
    }

    private EntityUid? PartAt(Entity<BodyComponent> body, WGAugmentPlace place)
    {
        if (WGAugmentLayout.IsLimb(place.Slot))
            return _augments.FindLimb(body, place)?.Id;

        var part = _body.GetBodyChildrenOfType(body, InnateOrganRules.PartType(place), body.Comp).FirstOrDefault().Id;
        return part.Valid ? part : null;
    }

    /// <summary>Makes a picked organ and puts it in, in place of what the body had in its slot anywhere.</summary>
    private EntityUid? Build(Entity<BodyComponent> body, WGOrganPick pick, WGOrganOptionPrototype option, EntityUid host)
    {
        // Without an organ of its own the option takes the body's, or the one it is made with if a refit deleted that.
        var proto = option.Organ?.Id
                    ?? (InSlot(body, option.Slot) is { } own ? MetaData(own).EntityPrototype?.ID : null)
                    ?? Native(body.Comp, option.Slot);
        if (proto == null)
            return null;

        ClearSlot(body, option.Slot);
        if (!TryComp<BodyPartComponent>(host, out var part)
            || !_body.TryCreateOrganSlot(host, option.Slot, out _, part))
            return null;

        Dirty(host, part);
        var organ = SpawnAttachedTo(proto, new EntityCoordinates(body, Vector2.Zero));
        var innate = EnsureComp<WGInnateOrganComponent>(organ);
        innate.Option = option.ID;
        if (option.Grants.Count > 0)
            innate.Grants = option.Grants;

        // A chassis takes no internal bleeding, so a flesh organ destroyed in one would leave no wound.
        if (_biotype.GetBiotype(body) == WGBiotype.Synthetic && TryComp<WolfmedOrganComponent>(organ, out var hurt))
            hurt.DestructionWound = ChassisWound;

        EntityManager.AddComponents(organ, option.OrganComponents, removeExisting: false);
        var built = new InnateOrganBuiltEvent(pick);
        RaiseLocalEvent(organ, ref built);
        if (_body.InsertOrgan(host, organ, option.Slot, part))
            return organ;

        Log.Error($"Could not put {ToPrettyString(organ)} in {ToPrettyString(host)} of {ToPrettyString(body)}");
        Del(organ);
        return null;
    }

    /// <summary>
    /// The part of a synthetic that a module it wasn't made with goes in, or null if this is no such module or it has a
    /// place for one.
    /// </summary>
    public EntityUid? ModuleHost(EntityUid uid, EntityUid organ)
    {
        if (!TryComp<BodyComponent>(uid, out var body)
            || !TryComp<OrganComponent>(organ, out var comp)
            || !HasComp<WGInnateOrganComponent>(organ)
            || _body.GetBodyChildren(uid, body).Any(part => part.Component.Organs.ContainsKey(comp.SlotId)))
            return null;

        foreach (var option in _proto.EnumeratePrototypes<WGOrganOptionPrototype>())
        {
            if (option.Slot == comp.SlotId && !option.Adult && option.Biotypes.Contains(WGBiotype.Synthetic) && InnateOrganRules.IsAdded(option.Slot))
                return PartAt((uid, body), option.Home);
        }

        return null;
    }

    /// <summary>Takes a picked organ out of a body that no longer has the pick, and gives back the species' own.</summary>
    private void TakeOut(Entity<BodyComponent> body, WGOrganPick pick)
    {
        if (!_proto.TryIndex(pick.Option, out var option))
            return;

        ClearSlot(body, option.Slot);
        if (Native(body.Comp, option.Slot) is not { } native
            || PartAt(body, option.Home) is not { } home
            || !TryComp<BodyPartComponent>(home, out var part)
            || !_body.TryCreateOrganSlot(home, option.Slot, out _, part))
            return;

        Dirty(home, part);
        var organ = SpawnAttachedTo(native, new EntityCoordinates(body, Vector2.Zero));
        if (!_body.InsertOrgan(home, organ, option.Slot, part))
            Del(organ);
    }

    /// <summary>The organ a body has in a slot, whichever part that is in.</summary>
    private EntityUid? InSlot(Entity<BodyComponent> body, string slot)
    {
        foreach (var (part, comp) in _body.GetBodyChildren(body, body.Comp))
        {
            if (comp.Organs.ContainsKey(slot)
                && _containers.TryGetContainer(part, SharedBodySystem.GetOrganContainerId(slot), out var container)
                && container.ContainedEntities.Count > 0)
                return container.ContainedEntities[0];
        }

        return null;
    }

    /// <summary>The organ a body is made with in a slot.</summary>
    public string? Native(BodyComponent body, string slot)
    {
        if (body.Prototype is not { } id || !_proto.TryIndex(id, out var made))
            return null;

        foreach (var part in made.Slots.Values)
        {
            if (part.Organs.TryGetValue(slot, out var organ))
                return organ;
        }

        return null;
    }

    /// <summary>
    /// Deletes what a body has in a slot, without it reading as an injury, and the slot: a surgeon and the health
    /// analyzer would take an empty one for a missing organ.
    /// </summary>
    private void ClearSlot(Entity<BodyComponent> body, string slot)
    {
        foreach (var (part, comp) in _body.GetBodyChildren(body, body.Comp).ToList())
        {
            if (!comp.Organs.ContainsKey(slot))
                continue;

            if (_containers.TryGetContainer(part, SharedBodySystem.GetOrganContainerId(slot), out var container))
            {
                foreach (var organ in container.ContainedEntities.ToList())
                {
                    _body.WgDeleteOrgan(body, organ);
                }
            }

            comp.Organs.Remove(slot);
            Dirty(part, comp);
        }
    }

    /// <summary>Tells a winged flyer whether its custom body has a wing left.</summary>
    private void UpdateWings(EntityUid uid)
    {
        if (!TryComp<WGWingedFlyerComponent>(uid, out var flyer))
            return;

        var wingless = false;
        if (_bodyRig.BodyOf(uid) is { } rig && TryComp<HumanoidAppearanceComponent>(uid, out var humanoid))
        {
            var showing = BodyRigRules.Showing(rig, humanoid.BodyRigPresent);
            wingless = !Enumerable.Range(0, rig.Parts.Count)
                .Any(i => showing[i] && (rig.Parts[i].Abilities & BodyRigAbility.Wing) != 0);
        }

        _wings.SetWingless((uid, flyer), wingless);
    }
}
