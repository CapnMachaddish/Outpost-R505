using Content.Server._WG.InnateOrgans;
using Content.Server._WG.MeridianTraits.Hemophage;
using Content.Server.Body.Systems;
using Content.Shared._WG.CCVar;
using Content.Shared._WG.Genitals.Systems;
using Content.Shared._WG.InnateOrgans;
using Content.Shared._WG.Intimacy;
using Content.Shared._WG.MeridianTraits.Hemophage;
using Content.Shared.Body.Part;
using Content.Shared.Chemistry.Components;
using Content.Shared.Examine;
using Robust.Shared.Configuration;
using Robust.Shared.Timing;

namespace Content.Server._WG.Intimacy;

/// <summary>Which organs for private interactions work in a body, what they can reach, and the doses of its gland.</summary>
public sealed partial class IntimateOrganSystem : EntitySystem
{
    [Dependency] private BloodstreamSystem _blood = default!;
    [Dependency] private GenitalConsentSystem _consent = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _time = default!;
    [Dependency] private ProducerGlandSystem _producers = default!;
    [Dependency] private StrikeGlandSystem _strikes = default!;
    [Dependency] private WingedFlightSystem _suits = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGIntimateOrganComponent, InnateOrganWorkingEvent>(OnWorking);
        SubscribeLocalEvent<WGIntimateOrgansComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<WGDoseGlandComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<WGDoseGlandComponent, InnateOrganBuiltEvent>(OnBuilt);
        SubscribeLocalEvent<WGOvipositorComponent, InnateOrganBuiltEvent>(OnOvipositorBuilt);
    }

    private void OnWorking(Entity<WGIntimateOrganComponent> ent, ref InnateOrganWorkingEvent args)
    {
        if (args.Working)
            EnsureComp<WGIntimateOrgansComponent>(args.Body).Organs.Add(ent);
        else if (TryComp<WGIntimateOrgansComponent>(args.Body, out var organs) && organs.Organs.Remove(ent) && organs.Organs.Count == 0)
            RemCompDeferred(args.Body, organs);
    }

    /// <summary>A tail maw shows, but only those who may read about anatomy are told.</summary>
    private void OnExamined(Entity<WGIntimateOrgansComponent> ent, ref ExaminedEvent args)
    {
        if (args.IsInDetailsRange && Reaches(ent, InteractionOrgan.Maw)
            && _consent.CanExamine(args.Examiner, ent))
            args.PushMarkup(Loc.GetString("wg-intimate-organ-examine-maw", ("user", ent.Owner)));
    }

    private void OnMapInit(Entity<WGDoseGlandComponent> ent, ref MapInitEvent args)
    {
        ent.Comp.Doses = ent.Comp.Capacity;
    }

    private void OnBuilt(Entity<WGDoseGlandComponent> ent, ref InnateOrganBuiltEvent args)
    {
        if (args.Pick.Settings.TryGetValue(ent.Comp.Setting, out var reagent))
            ent.Comp.Reagent = reagent;
    }

    private void OnOvipositorBuilt(Entity<WGOvipositorComponent> ent, ref InnateOrganBuiltEvent args)
    {
        ent.Comp.InTail = args.Pick.Settings.GetValueOrDefault(ent.Comp.Setting) == "Tail";
    }

    /// <summary>Whether a body's ovipositor is in its tail, where clothes don't cover it.</summary>
    public bool OvipositorInTail(EntityUid body) => Find(body, InteractionOrgan.Ovipositor) is { } organ && InTail(organ);

    public bool InHardsuit(EntityUid body) => _suits.InHardsuit(body);

    public bool Has(EntityUid body, InteractionOrgan kind) => Find(body, kind) != null;

    private bool InTail(EntityUid ovipositor)
    {
        return CompOrNull<WGOvipositorComponent>(ovipositor)?.InTail == true
            || CompOrNull<BodyPartComponent>(Transform(ovipositor).ParentUid)?.PartType is BodyPartType.Tail or BodyPartType.Segment;
    }

    private EntityUid? Find(EntityUid body, InteractionOrgan kind)
    {
        if (!TryComp<WGIntimateOrgansComponent>(body, out var organs))
            return null;

        foreach (var organ in organs.Organs)
        {
            if (TryComp<WGIntimateOrganComponent>(organ, out var intimate) && intimate.Kind == kind)
                return organ;
        }

        return null;
    }

    /// <summary>
    /// Whether a body has an organ and nothing worn is in its way. A tongue and fangs also need a free mouth and an ovipositor
    /// outside a tail a bare groin, which the caller checks.
    /// </summary>
    /// <param name="dose">How a gland has to reach, from the part it is in.</param>
    public bool Reaches(EntityUid body, InteractionOrgan kind, WGStrike? dose = null)
    {
        if (kind == InteractionOrgan.None)
            return true;

        // A hemophage's, which come with the tumor and not as an organ for this.
        if (kind == InteractionOrgan.Fangs)
            return HasComp<WGHemophageDrainerComponent>(body) && CompOrNull<WGHemophageComponent>(body)?.Dormant != true;

        // Not one of the organs for this either.
        if (kind == InteractionOrgan.Producer)
            return _producers.Liquid(body) != null && !_suits.InHardsuit(body);

        if (Find(body, kind) is not { } organ)
            return false;

        return kind switch
        {
            InteractionOrgan.Gland => WolfgateCVars.AllowsAphrodisiacs(_cfg)
                && _strikes.Strike(organ, body) is var strike && strike == dose && !_strikes.IsBlocked(body, strike),
            InteractionOrgan.Tail or InteractionOrgan.Maw => _strikes.Strike(organ, body) == WGStrike.Sting && !_suits.InHardsuit(body),
            InteractionOrgan.Ovipositor when InTail(organ) => _strikes.Strike(organ, body) == WGStrike.Sting && !_suits.InHardsuit(body),
            _ => !_suits.InHardsuit(body),
        };
    }

    /// <summary>Doses a partner from a body's gland. Whether it does anything is up to their consent.</summary>
    /// <returns>Whether there was a dose to give.</returns>
    public bool TryDose(EntityUid body, EntityUid partner)
    {
        if (Find(body, InteractionOrgan.Gland) is not { } organ || !TryComp<WGDoseGlandComponent>(organ, out var gland))
            return false;

        Refill(gland);
        if (gland.Doses <= 0 || !_blood.TryAddToChemicals(partner, new Solution(gland.Reagent, gland.Units)))
            return false;

        if (gland.Doses == gland.Capacity)
            gland.NextDose = _time.CurTime + gland.RefillInterval;

        gland.Doses--;
        return true;
    }

    /// <summary>Whether a gland has a dose left.</summary>
    public bool HasDose(Entity<WGDoseGlandComponent> gland)
    {
        Refill(gland.Comp);
        return gland.Comp.Doses > 0;
    }

    /// <summary>Counts what it made since it was last asked.</summary>
    private void Refill(WGDoseGlandComponent gland)
    {
        while (gland.Doses < gland.Capacity && _time.CurTime >= gland.NextDose)
        {
            gland.Doses++;
            gland.NextDose += gland.RefillInterval;
        }
    }
}
