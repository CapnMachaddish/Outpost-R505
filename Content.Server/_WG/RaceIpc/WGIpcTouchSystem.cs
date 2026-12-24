using System.Linq;
using Content.Shared._EinsteinEngines.Silicon.Components;
using Content.Shared._Onyx.Wounds;
using Content.Shared._WG.RaceIpc;
using Content.Shared._WG.Wolfmed.Consciousness;
using Content.Shared._WG.Wolfmed.Examine;
using Content.Shared._WG.Wolfmed.Life;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.IdentityManagement;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Verbs;
using Robust.Shared.Utility;

namespace Content.Server._WG.RaceIpc;

/// <summary>
/// Hands that feel a pulse and the wounds under someone's clothes. It names what is there in words, and leaves the numbers
/// to a health analyzer.
/// </summary>
public sealed partial class WGIpcTouchSystem : EntitySystem
{
    [Dependency] private ExamineSystemShared _examine = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private WGIpcReadySystem _ready = default!;
    [Dependency] private WolfmedVisualInspectionSystem _inspection = default!;

    private static readonly SpriteSpecifier Icon =
        new SpriteSpecifier.Texture(new ResPath("/Textures/_WG/FontAwesome/Solid/stethoscope.svg.192dpi.png"));

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGIpcHabitComponent, GetVerbsEvent<InnateVerb>>(OnGetVerbs);
        SubscribeLocalEvent<WGIpcHabitComponent, WGIpcTouchDoAfterEvent>(OnTouched);
    }

    private void OnGetVerbs(Entity<WGIpcHabitComponent> ent, ref GetVerbsEvent<InnateVerb> args)
    {
        if (ent.Comp.Active != WGIpcHabit.Touch || !args.CanInteract || !args.CanAccess
            || args.Target == args.User || !HasComp<WoundHostComponent>(args.Target))
            return;

        var target = args.Target;
        args.Verbs.Add(new InnateVerb
        {
            Text = Loc.GetString("wg-ipc-touch-verb"),
            Message = Loc.GetString("wg-ipc-touch-verb-desc"),
            Icon = Icon,
            Act = () => TryTouch(ent, target),
        });
    }

    /// <summary>Starts feeling someone over, or says why not.</summary>
    public bool TryTouch(Entity<WGIpcHabitComponent> ent, EntityUid target)
    {
        if (ent.Comp.Active != WGIpcHabit.Touch || _ready.Refuses(ent))
            return false;

        if (!_doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, ent, ent.Comp.TouchTime, new WGIpcTouchDoAfterEvent(), ent, target)
            {
                BreakOnMove = true,
                BreakOnDamage = true,
                NeedHand = true,
            }))
            return false;

        _popup.PopupEntity(Loc.GetString("wg-ipc-touch-start", ("user", Identity.Entity(ent, EntityManager))), target, target);
        return true;
    }

    private void OnTouched(Entity<WGIpcHabitComponent> ent, ref WGIpcTouchDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || args.Target is not { } target || ent.Comp.Active != WGIpcHabit.Touch)
            return;

        args.Handled = true;
        _examine.SendExamineTooltip(ent, target, Feel(ent, target), false, true);
    }

    /// <summary>What someone else's hands on this body find: no pain, and nothing only its owner can feel.</summary>
    public FormattedMessage Feel(EntityUid hands, EntityUid target)
    {
        var message = new FormattedMessage();
        message.AddMarkupPermissive(Loc.GetString("wg-ipc-touch-title", ("target", Identity.Entity(target, EntityManager))));
        message.PushNewline();
        message.AddMarkupPermissive(Loc.GetString(Pulse(target)));

        var parts = _inspection.GetLook(target, hands, true, throughClothes: true)?.Parts;
        if (parts == null || parts.Count == 0)
        {
            message.PushNewline();
            message.AddMarkupPermissive(Loc.GetString("wg-ipc-touch-no-wounds"));
            return message;
        }

        foreach (var part in parts)
        {
            message.PushNewline();
            message.AddMarkupPermissive(Loc.GetString("wg-ipc-touch-part",
                ("part", FormattedMessage.EscapeText(part.Name)),
                ("findings", FormattedMessage.EscapeText(string.Join(", ", part.Findings.Select(finding => finding.Label))))));
        }

        return message;
    }

    private LocId Pulse(EntityUid target)
    {
        if (HasComp<SiliconComponent>(target))
            return HasComp<WolfmedShutdownComponent>(target) ? "wg-ipc-touch-pump-none" : "wg-ipc-touch-pump";

        if (_mobState.IsDead(target) || HasComp<WolfmedCardiacArrestComponent>(target)
            || !TryComp<WolfmedConsciousnessComponent>(target, out var vitals))
            return "wg-ipc-touch-pulse-none";

        return vitals.BloodBand switch
        {
            WolfmedBloodBand.Normal or WolfmedBloodBand.Low when vitals.PulseIrregular => "wg-ipc-touch-pulse-irregular",
            WolfmedBloodBand.Normal or WolfmedBloodBand.Low => "wg-ipc-touch-pulse-strong",
            WolfmedBloodBand.Weak => "wg-ipc-touch-pulse-weak",
            WolfmedBloodBand.Critical => "wg-ipc-touch-pulse-faint",
            _ => "wg-ipc-touch-pulse-none",
        };
    }
}
