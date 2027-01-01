using System.Linq;
using Content.Server._WG.BioAugments;
using Content.Server._WG.HeldBreath;
using Content.Server._WG.Intimacy;
using Content.Server._WG.RaceVulpkanin;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Body.Components;
using Content.Server.Body.Systems;
using Content.Shared._WG.Genitals.Systems;
using Content.Shared._WG.Liquids;
using Content.Shared._WG.Scents;
using Content.Shared.Bed.Sleep;
using Content.Shared.Chemistry;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Examine;
using Content.Shared.GameTicking;
using Content.Shared.Humanoid;
using Content.Shared.Interaction;
using Content.Shared.Localizations;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.Scents;

/// <summary>
/// What players' bodies smell of, for whoever comes close enough: a line when they are examined and, for a strong
/// scent, a rare short message. Notes come from YAML by reagent, from blood loss, perfume and other systems.
/// </summary>
public sealed partial class WGBodyScentSystem : EntitySystem
{
    [Dependency] private AtmosphereSystem _atmos = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private GenitalConsentSystem _consent = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private InternalsSystem _internals = default!;
    [Dependency] private IntimacySystem _intimacy = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGHeldBreathSystem _heldBreath = default!;
    [Dependency] private WGNoseSystem _nose = default!;
    [Dependency] private WGScentTrailSystem _trails = default!;

    /// <summary>How close anyone, and a keen nose, has to be, in tiles.</summary>
    public const float Range = 2f;
    public const float KeenRange = 4f;

    /// <summary>The weakest note anyone, and a keen nose, can tell.</summary>
    private const float Threshold = 0.25f;
    private const float KeenThreshold = 0.05f;

    /// <summary>A species' own scent.</summary>
    private const float SpeciesLevel = 0.2f;

    private const float FaintBelow = 0.35f;
    private const float StrongFrom = 0.75f;

    /// <summary>How strong a note has to be to be noticed in passing.</summary>
    private const float CarriesFrom = 0.6f;

    private const int MostNotes = 3;
    private const int MostKeenNotes = 5;

    /// <summary>Strength each unit of lost blood adds.</summary>
    private const float PerBlood = 0.04f;

    /// <summary>The least air a smell travels in, in kPa.</summary>
    private const float LeastPressure = 20f;

    private static readonly TimeSpan NoticeInterval = TimeSpan.FromSeconds(3);

    /// <summary>The least time between two messages to one player, and between two about the same body.</summary>
    private static readonly TimeSpan NoticeWait = TimeSpan.FromMinutes(3);
    private static readonly TimeSpan NoticeAgain = TimeSpan.FromMinutes(15);

    private static readonly ProtoId<WGScentNotePrototype> Blood = "WGScentBlood";

    private readonly Dictionary<string, WGScentNotePrototype> _reagents = new();
    private readonly Dictionary<string, WGScentNotePrototype> _flavors = new();
    private readonly Dictionary<string, WGScentNotePrototype> _species = new();
    private readonly Dictionary<EntityUid, TimeSpan> _nextNotice = new();
    private readonly HashSet<Entity<ActorComponent>> _near = new();
    private TimeSpan _next;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<PlayerAttachedEvent>(OnPlayerAttached);
        SubscribeLocalEvent<PrototypesReloadedEventArgs>(OnReloaded);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => _nextNotice.Clear());
        SubscribeLocalEvent<WGBodyScentComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<WGBodyScentComponent, ReactionEntityEvent>(OnReagent);
        SubscribeLocalEvent<WGBodyScentComponent, WGBloodLostEvent>(OnBloodLost);
        SubscribeLocalEvent<WGBodyScentComponent, WGScentWashedEvent>(OnWashed);
        SubscribeLocalEvent<WGBodyScentComponent, WGLiquidContactEvent>(OnLiquid);
        LoadNotes();
    }

    /// <summary>Adds a note to a body, or makes it stronger. Bodies no player has been in don't hold any.</summary>
    public void Add(EntityUid uid, ProtoId<WGScentNotePrototype> note, float strength)
    {
        if (strength <= 0f || !TryComp<WGBodyScentComponent>(uid, out var scent) || !_prototypes.TryIndex(note, out var proto)
            || proto.Consent != null && !MayHaveAdult(uid, proto))
            return;

        scent.Notes[note] = new WGScentLevel(Math.Min(1f, Level(scent, proto) + strength), _timing.CurTime);
    }

    /// <summary>How strong a note on a body is now, from 0 to 1.</summary>
    public float Level(EntityUid uid, ProtoId<WGScentNotePrototype> note)
    {
        return TryComp<WGBodyScentComponent>(uid, out var scent) ? Level(scent, _prototypes.Index(note)) : 0f;
    }

    /// <summary>Takes every note off a body.</summary>
    public void Wash(EntityUid uid)
    {
        if (!TryComp<WGBodyScentComponent>(uid, out var scent))
            return;

        scent.Notes.Clear();
        scent.Noticed.Clear();
    }

    /// <summary>The notes a viewer gets from a body, strongest first. Empty if nothing reaches them.</summary>
    public List<(WGScentNotePrototype Note, float Level)> Smell(EntityUid viewer, EntityUid target)
    {
        var found = new List<(WGScentNotePrototype Note, float Level)>();
        if (!TryComp<WGBodyScentComponent>(target, out var scent) || !CanSmell(viewer, target, out var keen))
            return found;

        var least = keen ? KeenThreshold : Threshold;
        var cover = 0f;
        foreach (var id in scent.Notes.Keys)
        {
            if (!_prototypes.TryIndex(id, out var note))
                continue;

            var level = Level(scent, note);
            if (level < least || note.Consent != null && !MaySmellAdult(viewer, target, note))
                continue;

            found.Add((note, level));
            if (note.Covers)
                cover = Math.Max(cover, level);
        }

        if (!keen)
            found.RemoveAll(pair => !pair.Note.Covers && pair.Level < cover);
        else if (TryComp<HumanoidAppearanceComponent>(target, out var looks) && _species.TryGetValue(looks.Species, out var own))
            found.Add((own, SpeciesLevel));

        found.Sort(static (a, b) => b.Level != a.Level ? b.Level.CompareTo(a.Level) : string.CompareOrdinal(a.Note.ID, b.Note.ID));
        var most = keen ? MostKeenNotes : MostNotes;
        if (found.Count > most)
            found.RemoveRange(most, found.Count - most);
        return found;
    }

    /// <summary>Whether smells get from one body to another's nose, and whether that nose is a keen one.</summary>
    public bool CanSmell(EntityUid viewer, EntityUid target, out bool keen)
    {
        keen = false;
        if (!_mobState.IsAlive(viewer) || HasComp<SleepingComponent>(viewer) || _nose.IsCovered(viewer)
            || _internals.AreInternalsWorking(viewer) || _heldBreath.IsHolding(viewer)
            || _trails.IsSealed(viewer) || _trails.IsSealed(target) || _trails.IsUnseen(target))
            return false;

        keen = _nose.CanSmell(viewer, popup: false);
        return _transform.InRange(viewer, target, keen ? KeenRange : Range)
               && _atmos.GetContainingMixture(viewer) is { } air && air.Pressure >= LeastPressure;
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        if (now < _next)
            return;

        _next = now + NoticeInterval;
        var bodies = EntityQueryEnumerator<WGBodyScentComponent, TransformComponent>();
        while (bodies.MoveNext(out var uid, out var scent, out var xform))
        {
            if (scent.Notes.Count == 0)
                continue;

            Tidy(scent);
            if (Carried(scent) is { } note)
                Spread((uid, scent), xform, note, now);
        }
    }

    /// <summary>Tells players close by, each at most once in a while. Adult notes never spread this way.</summary>
    private void Spread(Entity<WGBodyScentComponent> ent, TransformComponent xform, WGScentNotePrototype note, TimeSpan now)
    {
        _near.Clear();
        _lookup.GetEntitiesInRange(xform.Coordinates, Range, _near);
        foreach (var (viewer, _) in _near)
        {
            if (viewer == ent.Owner || now < _nextNotice.GetValueOrDefault(viewer)
                || now < ent.Comp.Noticed.GetValueOrDefault(viewer)
                || !CanSmell(viewer, ent, out _) || !_interaction.InRangeUnobstructed(viewer, ent.Owner, Range))
                continue;

            _nextNotice[viewer] = now + NoticeWait;
            ent.Comp.Noticed[viewer] = now + NoticeAgain;
            _popup.PopupEntity(Loc.GetString("wg-body-scent-noticed", ("note", Loc.GetString(note.Name))), viewer, viewer);
        }
    }

    private WGScentNotePrototype? Carried(WGBodyScentComponent scent)
    {
        WGScentNotePrototype? best = null;
        var most = CarriesFrom;
        foreach (var id in scent.Notes.Keys)
        {
            if (!_prototypes.TryIndex(id, out var note) || !note.Carries || note.Consent != null)
                continue;

            var level = Level(scent, note);
            if (level < most)
                continue;

            best = note;
            most = level;
        }

        return best;
    }

    private void Tidy(WGBodyScentComponent scent)
    {
        foreach (var id in scent.Notes.Keys.ToArray())
        {
            if (!_prototypes.TryIndex(id, out var note) || Level(scent, note) <= 0f)
                scent.Notes.Remove(id);
        }
    }

    private float Level(WGBodyScentComponent scent, WGScentNotePrototype note)
    {
        return scent.Notes.TryGetValue(note.ID, out var held)
            ? Math.Max(0f, held.Level - (float) ((_timing.CurTime - held.At) / note.Lasts))
            : 0f;
    }

    private bool MayHaveAdult(EntityUid uid, WGScentNotePrototype note)
    {
        return note.Consent is { } toggle && _intimacy.OptedIn(uid) && _consent.HasStrictConsent(uid, toggle);
    }

    /// <summary>Both have to opt in, now and not only when it got there, with no block between them.</summary>
    private bool MaySmellAdult(EntityUid viewer, EntityUid target, WGScentNotePrototype note)
    {
        return MayHaveAdult(target, note) && (viewer == target || MayHaveAdult(viewer, note) && _intimacy.MayContact(target, viewer));
    }

    private void OnPlayerAttached(PlayerAttachedEvent args)
    {
        if (HasComp<MobStateComponent>(args.Entity) && HasComp<BloodstreamComponent>(args.Entity) && !_trails.IsSpirit(args.Entity))
            EnsureComp<WGBodyScentComponent>(args.Entity);
    }

    private void OnExamined(Entity<WGBodyScentComponent> ent, ref ExaminedEvent args)
    {
        var notes = Smell(args.Examiner, ent);
        if (notes.Count == 0)
            return;

        var names = notes.Select(pair => Describe(pair.Note, pair.Level)).ToList();
        args.PushMarkup(Loc.GetString("wg-body-scent-line", ("target", ent.Owner), ("notes", ContentLocalizationManager.FormatList(names))), -2);
    }

    private string Describe(WGScentNotePrototype note, float level)
    {
        var name = Loc.GetString(note.Name);
        if (level < FaintBelow)
            return Loc.GetString("wg-body-scent-faint", ("note", name));

        return level >= StrongFrom ? Loc.GetString("wg-body-scent-strong", ("note", name)) : name;
    }

    private void OnReagent(Entity<WGBodyScentComponent> ent, ref ReactionEntityEvent args)
    {
        if (args.Method == ReactionMethod.Injection
            || !_reagents.TryGetValue(args.Reagent.ID, out var note)
            && (args.Reagent.Flavor is not { } flavor || !_flavors.TryGetValue(flavor, out note)))
            return;

        Add(ent, note.ID, args.ReagentQuantity.Quantity.Float() * note.PerUnit);
    }

    private void OnBloodLost(Entity<WGBodyScentComponent> ent, ref WGBloodLostEvent args)
    {
        Add(ent, Blood, args.Volume.Float() * PerBlood);
    }

    private void OnWashed(Entity<WGBodyScentComponent> ent, ref WGScentWashedEvent args)
    {
        Wash(ent);
    }

    private void OnLiquid(Entity<WGBodyScentComponent> ent, ref WGLiquidContactEvent args)
    {
        if (ent.Comp.Notes.Count > 0 && args.Column.Depth >= WGScentTrailSystem.WadeDepth)
            Wash(ent);
    }

    private void OnReloaded(PrototypesReloadedEventArgs args)
    {
        if (args.WasModified<WGScentNotePrototype>())
            LoadNotes();
    }

    private void LoadNotes()
    {
        _reagents.Clear();
        _flavors.Clear();
        _species.Clear();
        foreach (var note in _prototypes.EnumeratePrototypes<WGScentNotePrototype>())
        {
            foreach (var reagent in note.Reagents)
                _reagents[reagent] = note;
            foreach (var flavor in note.Flavors)
                _flavors[flavor] = note;
            foreach (var species in note.Species)
                _species[species] = note;
        }
    }
}
