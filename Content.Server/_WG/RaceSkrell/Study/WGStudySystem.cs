using System.Linq;
using Content.Server._WG.RaceSkrell.Depth;
using Content.Shared._Onyx.Wounds;
using Content.Shared._WG.RaceSkrell.Study;
using Content.Shared._WG.Wolfmed.Examine;
using Content.Shared.ActionBlocker;
using Content.Shared.Cuffs.Components;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.Interaction;
using Content.Shared.Popups;
using Content.Shared.Verbs;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Server._WG.RaceSkrell.Study;

/// <summary>
/// Lets someone who studied a field look closely at things in it and tells them what they know: the names of a body's
/// wounds for a doctor, and a short note about anything else.
/// </summary>
public sealed partial class WGStudySystem : EntitySystem
{
    [Dependency] private WGSkrellDepthSystem _depth = default!;
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private ExamineSystemShared _examine = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private WolfmedVisualInspectionSystem _look = default!;

    /// <summary>How many kinds of wound a doctor has something to say about at once.</summary>
    private const int WoundNotes = 2;

    private static readonly SpriteSpecifier Icon =
        new SpriteSpecifier.Texture(new ResPath("/Textures/_WG/FontAwesome/Solid/magnifying-glass.svg.192dpi.png"));

    private readonly Dictionary<(WGStudyField Field, string Entity), WGStudyNotePrototype> _listed = new();
    private readonly Dictionary<string, WGStudyNotePrototype> _wounds = new();

    /// <summary>The note for each prototype asked about so far, its parents' included.</summary>
    private readonly Dictionary<(WGStudyField Field, string Entity), WGStudyNotePrototype?> _found = new();

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGStudiedComponent, GetVerbsEvent<InnateVerb>>(OnGetVerbs);
        SubscribeLocalEvent<WGStudiedComponent, WGStudyDoAfterEvent>(OnLooked);
        SubscribeLocalEvent<PrototypesReloadedEventArgs>(OnPrototypesReloaded);
        LoadNotes();
    }

    private void OnPrototypesReloaded(PrototypesReloadedEventArgs args)
    {
        if (args.WasModified<WGStudyNotePrototype>() || args.WasModified<EntityPrototype>())
            LoadNotes();
    }

    private void LoadNotes()
    {
        _listed.Clear();
        _wounds.Clear();
        _found.Clear();
        foreach (var note in _prototypes.EnumeratePrototypes<WGStudyNotePrototype>())
        {
            foreach (var entity in note.Entities)
            {
                _listed[(note.Field, entity.Id)] = note;
            }

            foreach (var wound in note.Wounds)
            {
                _wounds[wound.Id] = note;
            }
        }
    }

    private void OnGetVerbs(Entity<WGStudiedComponent> ent, ref GetVerbsEvent<InnateVerb> args)
    {
        var target = args.Target;
        if (!args.CanInteract || !IsSubject(ent.Comp.Field, target) || !InReach(ent, target))
            return;

        args.Verbs.Add(new InnateVerb
        {
            Text = Loc.GetString("wg-study-verb"),
            Message = Loc.GetString("wg-study-verb-desc"),
            Icon = Icon,
            Act = () => TryLook(ent, target),
        });
    }

    /// <summary>Whether someone from this field has anything to say about this thing.</summary>
    public bool IsSubject(WGStudyField field, EntityUid target)
    {
        return field == WGStudyField.Medicine && HasComp<WoundHostComponent>(target) || GetNote(field, target) != null;
    }

    /// <summary>Begins a close look, or says why not.</summary>
    public bool TryLook(Entity<WGStudiedComponent> ent, EntityUid target)
    {
        if (TryComp<CuffableComponent>(ent, out var cuffs) && cuffs.CuffedHandCount > 0
            || !_blocker.CanConsciouslyPerformAction(ent) || !_blocker.CanInteract(ent, target))
        {
            _popup.PopupEntity(Loc.GetString("wg-study-cant"), ent, ent);
            return false;
        }

        if (!IsSubject(ent.Comp.Field, target))
            return false;

        if (!InReach(ent, target))
        {
            _popup.PopupEntity(Loc.GetString("wg-study-far"), ent, ent);
            return false;
        }

        return _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, ent, ent.Comp.LookTime, new WGStudyDoAfterEvent(), ent, target)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            DistanceThreshold = ent.Comp.Range,
            MultiplyDelay = false,
        });
    }

    private void OnLooked(Entity<WGStudiedComponent> ent, ref WGStudyDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || args.Target is not { } target || !InReach(ent, target))
            return;

        args.Handled = true;
        var (text, lore) = Describe(ent, target);
        if (text.Length == 0)
            return;

        var message = new FormattedMessage();
        message.AddText(text);
        _examine.SendExamineTooltip(ent, target, message, false, false);
        _depth.Gain(ent, WGSkrellInsight.Study);
        if (lore is { } entry && TryComp<ActorComponent>(ent, out var actor))
            RaiseNetworkEvent(new WGOpenLoreEvent(entry), actor.PlayerSession.Channel);
    }

    /// <summary>What someone who studied the field sees in this thing, and the lore page about it if there is one.</summary>
    public (string Text, string? Lore) Describe(Entity<WGStudiedComponent> ent, EntityUid target)
    {
        if (ent.Comp.Field == WGStudyField.Medicine && HasComp<WoundHostComponent>(target))
            return (DescribeBody(ent, target), null);

        return GetNote(ent.Comp.Field, target) is { } note ? (Loc.GetString(note.Text), note.Lore?.Id) : (string.Empty, null);
    }

    /// <summary>The names of the wounds that show, part by part, with a word on the first kinds of them.</summary>
    private string DescribeBody(EntityUid doctor, EntityUid patient)
    {
        var wounds = _look.GetVisibleWounds(patient, doctor, out var hidden);
        var lines = new List<string>();
        foreach (var part in wounds.GroupBy(wound => wound.Part))
        {
            var names = part.Select(wound => wound.Wound).Distinct().Select(wound => Loc.GetString(_prototypes.Index(wound).Name));
            lines.Add(Loc.GetString("wg-study-wounds", ("part", part.Key), ("names", string.Join(", ", names))));
        }

        if (wounds.Count == 0 && !hidden)
            lines.Add(Loc.GetString("wg-study-no-wounds"));
        if (hidden)
            lines.Add(Loc.GetString("wg-study-covered"));

        lines.AddRange(wounds.Select(wound => _wounds.GetValueOrDefault(wound.Wound.Id))
            .OfType<WGStudyNotePrototype>()
            .Distinct()
            .Take(WoundNotes)
            .Select(note => Loc.GetString(note.Text)));
        return string.Join("\n", lines);
    }

    /// <summary>The note on this kind of thing, or on the nearest kind it is made from.</summary>
    public WGStudyNotePrototype? GetNote(WGStudyField field, EntityUid target)
    {
        return Prototype(target) is { } proto ? Resolve(field, proto.ID) : null;
    }

    private WGStudyNotePrototype? Resolve(WGStudyField field, string entity)
    {
        var key = (field, entity);
        if (_found.TryGetValue(key, out var known))
            return known;

        // Parents by their ids, nearest first, since an abstract one can't be indexed. Loading refuses any that go in a circle.
        if (!_listed.TryGetValue(key, out var note))
        {
            foreach (var (parent, _) in _prototypes.EnumerateAllParents<EntityPrototype>(entity))
            {
                if (_listed.TryGetValue((field, parent), out note))
                    break;
            }
        }

        _found[key] = note;
        return note;
    }

    private bool InReach(Entity<WGStudiedComponent> ent, EntityUid target)
    {
        return !TerminatingOrDeleted(target) && _examine.CanExamine(ent, target)
               && _interaction.InRangeUnobstructed(ent.Owner, target, ent.Comp.Range);
    }
}
