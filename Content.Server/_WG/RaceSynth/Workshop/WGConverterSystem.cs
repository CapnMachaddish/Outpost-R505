using System.Linq;
using Content.Server._WG.Synthetics;
using Content.Server.Body.Components;
using Content.Server.Lathe;
using Content.Server.Materials;
using Content.Server.Power.EntitySystems;
using Content.Server.Stack;
using Content.Shared._Onyx.Wounds;
using Content.Shared._WG.RaceSynth;
using Content.Shared._WG.RaceSynth.Workshop;
using Content.Shared._WG.Synthetics;
using Content.Shared._WG.Wolfmed.Body;
using Content.Shared.Administration.Logs;
using Content.Shared.Body.Events;
using Content.Shared.Body.Organ;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Damage;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.FixedPoint;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.IdentityManagement;
using Content.Shared.Materials;
using Content.Shared.Movement.Systems;
using Content.Shared.Popups;
using Content.Shared.Verbs;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._WG.RaceSynth.Workshop;

/// <summary>
/// The workshop in a Synth's or an IPC's chest. This file holds the converter in its body, its store and what tips it out; feeding is
/// in .Feed, and learning and printing are in .Print.
/// </summary>
public sealed partial class WGConverterSystem : EntitySystem
{
    [Dependency] private BatterySystem _battery = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private ISharedAdminLogManager _adminLog = default!;
    [Dependency] private LatheSystem _lathe = default!;
    [Dependency] private MaterialStorageSystem _materials = default!;
    [Dependency] private MovementSpeedModifierSystem _movement = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private StackSystem _stacks = default!;
    [Dependency] private WGChassisPanelSystem _chassis = default!;
    [Dependency] private WGSynthReadySystem _ready = default!;

    /// <summary>Units of a material in one sheet.</summary>
    private const int Sheet = 100;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGConverterComponent, OrganAddedToBodyEvent>(OnConverterAdded);
        SubscribeLocalEvent<WGConverterComponent, OrganRemovedFromBodyEvent>(OnConverterRemoved);
        SubscribeLocalEvent<WGConverterComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<WGConverterBodyComponent, BeforeGibbedEvent>(OnGibbed);
        SubscribeLocalEvent<WGConverterBodyComponent, GetVerbsEvent<InnateVerb>>(OnGetVerbs);
        SubscribeLocalEvent<WGConverterBodyComponent, WGChassisPanelBuildEvent>(OnBuildPanel);
        SubscribeLocalEvent<WGSynthFrameComponent, PartDamageAppliedEvent>(OnTorsoHit);

        InitializeFeed();
        InitializePrint();
    }

    #region Converter

    private void OnConverterAdded(Entity<WGConverterComponent> ent, ref OrganAddedToBodyEvent args)
    {
        if (!HasComp<WGSynthFrameComponent>(args.Part))
            return;

        var body = EnsureComp<WGConverterBodyComponent>(args.Body);
        body.Converter = ent;
        RefreshWeight((args.Body, body), ent);
    }

    /// <summary>A converter comes out empty: what it held is tipped out beside the body.</summary>
    private void OnConverterRemoved(Entity<WGConverterComponent> ent, ref OrganRemovedFromBodyEvent args)
    {
        if (TerminatingOrDeleted(args.OldBody) || !TryComp(args.OldBody, out WGConverterBodyComponent? body) || body.Converter != ent.Owner)
            return;

        StopPrinting(args.OldBody);
        Spill((args.OldBody, body), ent);
        RemComp(args.OldBody, body);
        _movement.RefreshMovementSpeedModifiers(args.OldBody);
    }

    /// <summary>The converter in a Synth's frame.</summary>
    public bool TryGetConverter(Entity<WGConverterBodyComponent> body, out Entity<WGConverterComponent> converter)
    {
        converter = default;
        if (!TryComp(body.Comp.Converter, out WGConverterComponent? comp) ||
            CompOrNull<OrganComponent>(body.Comp.Converter)?.Body != body.Owner)
            return false;

        converter = (body.Comp.Converter, comp);
        return true;
    }

    private bool HasFailed(EntityUid converter) =>
        TryComp(converter, out WolfmedOrganComponent? organ) && organ.Band == WolfmedOrganBand.Failed;

    /// <summary>Everything in store, in units.</summary>
    public static int Total(WGConverterComponent converter) => converter.Stock.Values.Sum();

    private void RefreshWeight(Entity<WGConverterBodyComponent> body, Entity<WGConverterComponent> converter)
    {
        var weight = Total(converter) / Math.Max(1, converter.Comp.WeightStep);
        if (weight == body.Comp.Weight)
            return;

        body.Comp.Weight = weight;
        Dirty(body);
        _movement.RefreshMovementSpeedModifiers(body);
    }

    private void OnExamined(Entity<WGConverterComponent> ent, ref ExaminedEvent args)
    {
        if (args.IsInDetailsRange)
            args.PushMarkup(Loc.GetString("wg-converter-examine", ("patterns", ent.Comp.Patterns.Count), ("max", ent.Comp.MaxPatterns)));
    }

    #endregion

    #region Store

    /// <summary>Tips every whole sheet out beside the body, and returns how many. What makes no whole sheet stays in store.</summary>
    public int Spill(Entity<WGConverterBodyComponent> body, Entity<WGConverterComponent> converter)
    {
        var coordinates = Transform(body).Coordinates;
        var sheets = 0;
        foreach (var (material, amount) in converter.Comp.Stock.ToArray())
        {
            if (amount < Sheet)
                continue;

            _materials.SpawnMultipleFromMaterial(amount, material, coordinates, out var left);
            converter.Comp.Stock[material] = left;
            sheets += (amount - left) / Sheet;
        }

        RefreshWeight(body, converter);
        return sheets;
    }

    private void OnGibbed(Entity<WGConverterBodyComponent> ent, ref BeforeGibbedEvent args)
    {
        StopPrinting(ent);
        if (TryGetConverter(ent, out var converter))
            Spill(ent, converter);
    }

    /// <summary>A hit on the torso with the bay open knocks the store out.</summary>
    private void OnTorsoHit(Entity<WGSynthFrameComponent> ent, ref PartDamageAppliedEvent args)
    {
        if (!args.InterruptsDoAfters || TerminatingOrDeleted(args.Body) ||
            !TryComp(args.Body, out WGConverterBodyComponent? body) ||
            !TryComp(args.Body, out WGChassisComponent? chassis) || !chassis.BayOpen ||
            !TryGetConverter((args.Body, body), out var converter) ||
            DamageSpecifier.GetPositive(args.Total).GetTotal() <= FixedPoint2.Zero ||
            Spill((args.Body, body), converter) == 0)
            return;

        _popup.PopupEntity(Loc.GetString("wg-converter-spill", ("target", Identity.Entity(args.Body, EntityManager))),
            args.Body, PopupType.MediumCaution);
    }

    #endregion

    #region Panel

    private void OnBuildPanel(Entity<WGConverterBodyComponent> ent, ref WGChassisPanelBuildEvent args)
    {
        if (!TryGetConverter(ent, out var converter))
            return;

        var entry = new WGConverterEntry
        {
            MaxStock = converter.Comp.MaxStock,
            MaxPatterns = converter.Comp.MaxPatterns,
            PrintCharge = converter.Comp.PrintCharge,
        };

        foreach (var material in converter.Comp.Accepts.Values.Distinct())
            entry.Stock.Add(Material(material, converter.Comp.Stock.GetValueOrDefault(material)));

        foreach (var pattern in converter.Comp.Patterns)
        {
            if (!_prototypes.TryIndex(pattern, out var recipe))
                continue;

            var shown = new WGConverterPattern
            {
                Recipe = recipe.ID,
                Name = _lathe.GetRecipeName(recipe),
                Seconds = (float) PrintTime(converter, recipe).TotalSeconds,
                CanPrint = HasMaterials(converter, recipe),
            };

            foreach (var (material, amount) in recipe.Materials)
                shown.Cost.Add(Material(material, amount));

            entry.Patterns.Add(shown);
        }

        if (TryComp(ent, out WGConverterPrintingComponent? printing) && _prototypes.TryIndex(printing.Recipe, out var running))
        {
            entry.Printing = _lathe.GetRecipeName(running);
            entry.Remaining = MathF.Max(0f, (float) (printing.EndsAt - _timing.CurTime).TotalSeconds);
        }

        args.Synth.Converter = entry;
    }

    private WGConverterMaterial Material(ProtoId<MaterialPrototype> material, int amount) => new()
    {
        Name = _prototypes.TryIndex(material, out var prototype) ? Loc.GetString(prototype.Name) : material.Id,
        Amount = amount,
    };

    #endregion

    private void OnGetVerbs(Entity<WGConverterBodyComponent> ent, ref GetVerbsEvent<InnateVerb> args)
    {
        if (!args.CanInteract || !args.CanAccess || args.Target == ent.Owner || !TryGetConverter(ent, out var converter))
            return;

        var target = args.Target;
        var held = _hands.GetActiveItem(ent.Owner) == target;

        // Whatever is in the active hand gets both, so a Synth can try anything and hear why not.
        if (held || FeedRefusal(converter, target) == null)
        {
            args.Verbs.Add(new InnateVerb
            {
                Text = Loc.GetString("wg-converter-verb-feed"),
                Message = Loc.GetString("wg-converter-verb-feed-message"),
                Icon = new SpriteSpecifier.Texture(new ResPath("/Textures/Interface/VerbIcons/cutlery.svg.192dpi.png")),
                Act = () => TryStartFeed(ent, target),
            });
        }

        if (!held)
            return;

        args.Verbs.Add(new InnateVerb
        {
            Text = Loc.GetString("wg-converter-verb-learn"),
            Message = Loc.GetString("wg-converter-verb-learn-message"),
            Icon = new SpriteSpecifier.Texture(new ResPath("/Textures/Interface/VerbIcons/examine.svg.192dpi.png")),
            Act = () => TryStartLearn(ent, target),
        });
    }
}
