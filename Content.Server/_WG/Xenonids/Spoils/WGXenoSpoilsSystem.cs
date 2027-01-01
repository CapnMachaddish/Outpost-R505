using Content.Server._WG.Xenonids.Wild;
using Content.Shared._Shitmed.Medical.Surgery.Tools;
using Content.Shared._WG.Xenonids;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Mobs;
using Content.Shared._WG.Xenonids.Spoils;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.Mobs.Systems;
using Content.Shared.Nutrition.Components;
using Content.Shared.Popups;
using Content.Shared.Storage;
using Content.Shared.Tools.Systems;
using Content.Shared.Verbs;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Utility;

namespace Content.Server._WG.Xenonids.Spoils;

/// <summary>Makes dead xenos butcherable for chitin and dissectable for their hearts, one or the other.</summary>
public sealed partial class WGXenoSpoilsSystem : EntitySystem
{
    [Dependency] private WGWildHiveSystem _wild = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedToolSystem _tool = default!;

    private const string Slicing = "Slicing";

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGXenoSpoilsComponent, MobStateChangedEvent>(OnStateChanged);
        SubscribeLocalEvent<WGXenoSpoilsComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<WGXenoSpoilsComponent, GetVerbsEvent<InteractionVerb>>(OnGetVerbs);
        SubscribeLocalEvent<WGXenoSpoilsComponent, WGXenoDissectDoAfterEvent>(OnDissected);
        SubscribeLocalEvent<WGXenoSpoilsComponent, ExaminedEvent>(OnExamined);
    }

    private void OnStateChanged(Entity<WGXenoSpoilsComponent> ent, ref MobStateChangedEvent args)
    {
        ent.Comp.Immature = args.NewMobState == MobState.Dead && _wild.IsMaturingOnAerumna(ent);
    }

    private void OnMapInit(Entity<WGXenoSpoilsComponent> ent, ref MapInitEvent args)
    {
        var spawned = new List<EntitySpawnEntry>();
        var chitin = ChitinOf(ent);
        if (chitin > 0)
            spawned.Add(new EntitySpawnEntry { PrototypeId = ent.Comp.ChitinEntity, Amount = chitin, MaxAmount = chitin });

        foreach (var extra in ent.Comp.Extra)
        {
            spawned.Add(new EntitySpawnEntry { PrototypeId = extra });
        }

        if (spawned.Count == 0)
            return;

        var butcher = EnsureComp<ButcherableComponent>(ent);
        butcher.SpawnedEntities = spawned;
        butcher.ButcherDelay = ent.Comp.ButcherDelay;
        butcher.Type = ButcheringType.Knife;
    }

    /// <summary>How much chitin a xeno butchers into.</summary>
    private int ChitinOf(Entity<WGXenoSpoilsComponent> ent)
    {
        return ent.Comp.Chitin ?? ByTier(ent, ent.Comp.ChitinByTier);
    }

    /// <summary>What a xeno adds to a bounty on its hive while it is alive and a player has it; 0 otherwise.</summary>
    public int PlayedThreat(EntityUid xeno)
    {
        if (!TryComp<WGXenoSpoilsComponent>(xeno, out var spoils) || !HasComp<ActorComponent>(xeno) || _mobState.IsDead(xeno))
            return 0;

        return spoils.Threat ?? ByTier(xeno, spoils.ThreatByTier);
    }

    /// <summary>A xeno's entry in a by-tier list, the last for a tier past its end; 0 for an empty list.</summary>
    private int ByTier(EntityUid xeno, List<int> list)
    {
        if (list.Count == 0)
            return 0;

        var tier = Math.Max(0, CompOrNull<XenoComponent>(xeno)?.Tier ?? 0);
        return list[Math.Min(tier, list.Count - 1)];
    }

    /// <summary>The heart a dissection takes out of a xeno, if it has one worth taking.</summary>
    private EntProtoId? SpecimenOf(Entity<WGXenoSpoilsComponent> ent)
    {
        if (ent.Comp.Specimen is { } fixedSpecimen)
            return fixedSpecimen;

        var tier = CompOrNull<XenoComponent>(ent)?.Tier ?? 0;
        return ent.Comp.SpecimenByTier.TryGetValue(tier, out var specimen) ? specimen : (EntProtoId?) null;
    }

    private void OnGetVerbs(Entity<WGXenoSpoilsComponent> ent, ref GetVerbsEvent<InteractionVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract || args.Hands == null || ent.Comp.Dissected || !_mobState.IsDead(ent)
            || SpecimenOf(ent) == null)
            return;

        var user = args.User;
        var tool = args.Using is { } held && (HasComp<ScalpelComponent>(held) || _tool.HasQuality(held, Slicing))
            ? held
            : (EntityUid?) null;
        var target = ent.Owner;
        args.Verbs.Add(new InteractionVerb
        {
            Text = Loc.GetString("wg-xeno-dissect-verb"),
            Icon = new SpriteSpecifier.Texture(new ResPath("/Textures/Interface/VerbIcons/cutlery.svg.192dpi.png")),
            Disabled = tool == null,
            Message = tool == null ? Loc.GetString("wg-xeno-dissect-need-scalpel") : null,
            Act = () =>
            {
                if (tool is { } scalpel)
                    StartDissection(target, user, scalpel);
            },
        });
    }

    private void StartDissection(EntityUid xeno, EntityUid user, EntityUid tool)
    {
        if (!TryComp<WGXenoSpoilsComponent>(xeno, out var spoils))
            return;

        var args = new DoAfterArgs(EntityManager, user, spoils.DissectTime, new WGXenoDissectDoAfterEvent(), xeno, target: xeno, used: tool)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = true,
        };

        if (_doAfter.TryStartDoAfter(args))
            _popup.PopupEntity(Loc.GetString("wg-xeno-dissect-start", ("xeno", xeno)), xeno, user);
    }

    private void OnDissected(Entity<WGXenoSpoilsComponent> ent, ref WGXenoDissectDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled)
            return;

        args.Handled = true;
        if (Dissect(ent) is { } heart)
            _popup.PopupEntity(Loc.GetString("wg-xeno-dissect-done", ("xeno", ent.Owner), ("heart", heart)), ent, args.User);
    }

    /// <summary>Takes a dead xeno's heart out, leaving nothing to butcher; the heart, or null if it had none or is alive.</summary>
    public EntityUid? Dissect(Entity<WGXenoSpoilsComponent> ent)
    {
        // Butchering queues the body for deletion; a dissection finishing in the same tick takes nothing.
        if (ent.Comp.Dissected || TerminatingOrDeleted(ent) || EntityManager.IsQueuedForDeletion(ent) || !_mobState.IsDead(ent)
            || SpecimenOf(ent) is not { } specimen)
            return null;

        ent.Comp.Dissected = true;
        RemComp<ButcherableComponent>(ent);
        var heart = SpawnAttachedTo(specimen, Transform(ent).Coordinates.Offset(_random.NextVector2(0.3f)));
        if (TryComp<WGXenoHeartComponent>(heart, out var record))
        {
            record.Caste = CompOrNull<XenoComponent>(ent)?.Role.Id is { Length: > 0 } role
                ? role
                : MetaData(ent).EntityPrototype?.ID;
        }

        // The boss shares the Queen job, but has a distinct specimen.
        if (record != null && HasComp<Content.Shared._WG.Xenonids.Hive.WGBloodQueenComponent>(ent))
            record.Caste = "WGXenoHeartBloodQueen";

        var sample = SpawnAttachedTo("WGXenoBloodSample", Transform(ent).Coordinates);
        if (record != null)
            Comp<WGXenoHeartComponent>(sample).Caste = $"blood-{record.Caste}";
        if (ent.Comp.Immature)
        {
            ReduceYield(heart);
            ReduceYield(sample);
        }

        return heart;
    }

    /// <summary>Keep one tenth of the normal goo while preserving the original specimen for research.</summary>
    private void ReduceYield(EntityUid specimen)
    {
        if (!_solutions.TryGetSolution(specimen, "goo", out var solution, out var liquid))
            return;

        _solutions.SplitSolution(solution.Value, liquid.Volume * 9 / 10);
        _meta.SetEntityDescription(specimen, Loc.GetString("wg-xeno-immature-specimen",
            ("amount", liquid.Volume.ToString())));
    }

    private void OnExamined(Entity<WGXenoSpoilsComponent> ent, ref ExaminedEvent args)
    {
        if (ent.Comp.Dissected)
            args.PushMarkup(Loc.GetString("wg-xeno-dissected-examine"));
    }
}
