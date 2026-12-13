using System.Linq;
using Content.Server.Body.Systems;
using Content.Server.DoAfter;
using Content.Shared._WG.Moyo;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.Nutrition.EntitySystems;
using Content.Shared.Popups;
using Content.Shared.Verbs;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Server._WG.Moyo;

/// <summary>
/// The Taste verb on anything a Moyo can reach that can be poured from: after a moment with the membrane in it, it
/// reads the contents out as chemistry goggles would, and the sip it took to do so goes into the Moyo's own chemical
/// stream.
/// </summary>
public sealed partial class WGMoyoTasteSystem : EntitySystem
{
    [Dependency] private BloodstreamSystem _bloodstream = default!;
    [Dependency] private DoAfterSystem _doAfter = default!;
    [Dependency] private ExamineSystemShared _examine = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private OpenableSystem _openable = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGMoyoTasteComponent, GetVerbsEvent<InnateVerb>>(OnGetVerbs);
        SubscribeLocalEvent<WGMoyoTasteComponent, WGMoyoTasteDoAfterEvent>(OnTasteDoAfter);
    }

    private void OnGetVerbs(Entity<WGMoyoTasteComponent> ent, ref GetVerbsEvent<InnateVerb> args)
    {
        // A lid is in the way of the membrane: a sealed can or bottle has to be opened first.
        if (!args.CanInteract || !args.CanAccess || args.Target == args.User || _openable.IsClosed(args.Target) ||
            !_solutions.TryGetDrainableSolution(args.Target, out _, out _))
            return;

        var target = args.Target;
        args.Verbs.Add(new InnateVerb
        {
            Act = () => StartTaste(ent, target),
            Text = Loc.GetString("wg-moyo-taste-verb"),
            Icon = new SpriteSpecifier.Texture(new ResPath("/Textures/Interface/VerbIcons/drink.svg.192dpi.png")),
            Priority = 1,
        });
    }

    /// <summary>The moment with the membrane in the container; the reading comes when it ends.</summary>
    public bool StartTaste(Entity<WGMoyoTasteComponent> ent, EntityUid target)
    {
        if (_openable.IsClosed(target, ent) || !_solutions.TryGetDrainableSolution(target, out _, out _))
            return false;

        return _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, ent, ent.Comp.Delay, new WGMoyoTasteDoAfterEvent(), ent, target)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = false,
            DuplicateCondition = DuplicateConditions.SameTarget,
        });
    }

    private void OnTasteDoAfter(Entity<WGMoyoTasteComponent> ent, ref WGMoyoTasteDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled || args.Target is not { } target)
            return;

        args.Handled = true;
        Taste(ent, target);
    }

    /// <summary>Reads the target's pourable contents to the Moyo and takes a sip of them into its body.</summary>
    public bool Taste(Entity<WGMoyoTasteComponent> ent, EntityUid target)
    {
        if (_openable.IsClosed(target, ent) || !_solutions.TryGetDrainableSolution(target, out var soln, out var solution))
            return false;

        if (solution.Volume <= 0)
        {
            _popup.PopupEntity(Loc.GetString("wg-moyo-taste-empty"), target, ent);
            return false;
        }

        // Read before the sip, so the numbers are the container's own.
        var message = new FormattedMessage();
        message.AddMarkupOrThrow(Loc.GetString("wg-moyo-taste-header"));
        foreach (var (proto, quantity) in solution.GetReagentPrototypes(_prototypes)
                     .OrderByDescending(pair => pair.Value.Value)
                     .ThenBy(pair => pair.Key.LocalizedName))
        {
            message.PushNewline();
            message.AddMarkupOrThrow(Loc.GetString("scannable-solution-chemical",
                ("type", proto.LocalizedName),
                ("color", proto.SubstanceColor.ToHexNoAlpha()),
                ("amount", quantity)));
        }

        var sip = _solutions.SplitSolution(soln.Value, ent.Comp.Absorbed);
        _bloodstream.TryAddToChemicals(ent, sip);
        _examine.SendExamineTooltip(ent, target, message, false, false);
        return true;
    }
}
