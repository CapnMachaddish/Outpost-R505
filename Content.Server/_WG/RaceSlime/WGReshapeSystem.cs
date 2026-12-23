using System.Linq;
using System.Numerics;
using Content.Server._WG.BodyRig;
using Content.Server._WG.CharacterSize;
using Content.Server.Humanoid;
using Content.Server.MagicMirror;
using Content.Shared._Shitmed.Humanoid.Events;
using Content.Shared._WG.BodyRig;
using Content.Shared._WG.CharacterSize;
using Content.Shared._WG.RaceSlime;
using Content.Shared.Actions;
using Content.Shared.Administration.Logs;
using Content.Shared.Database;
using Content.Shared.DoAfter;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.IdentityManagement;
using Content.Shared.Nutrition.Components;
using Content.Shared.Nutrition.EntitySystems;
using Content.Shared.Popups;
using Content.Shared.Sprite;
using Robust.Server.GameObjects;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.RaceSlime;

/// <summary>
/// Reshaping: a slime pulls its hair into another style, or stretches or settles a little within the creator's limits.
/// It is slow, in plain sight and logged. Only the body in the round changes, never the saved character.
/// </summary>
public sealed partial class WGReshapeSystem : EntitySystem
{
    [Dependency] private BodyRigSystem _rigs = default!;
    [Dependency] private CharacterSizeSystem _sizes = default!;
    [Dependency] private HumanoidAppearanceSystem _humanoid = default!;
    [Dependency] private HungerSystem _hunger = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private ISharedAdminLogManager _adminLog = default!;
    [Dependency] private MagicMirrorSystem _mirrors = default!;
    [Dependency] private MarkingManager _markings = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private UserInterfaceSystem _ui = default!;
    [Dependency] private WGSlimeReadySystem _ready = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGReshapeComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<WGReshapeComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<WGReshapeComponent, ProfileLoadFinishedEvent>(OnProfileLoaded);
        SubscribeLocalEvent<WGReshapeComponent, SizeCopiedEvent>(OnSizeCopied);
        SubscribeLocalEvent<WGReshapeComponent, WGReshapeActionEvent>(OnAction);
        SubscribeLocalEvent<WGReshapeComponent, BoundUserInterfaceMessageAttempt>(OnWindowMessage);
        SubscribeLocalEvent<WGReshapeComponent, WGReshapeDoAfterEvent>(OnReshaped);
        Subs.BuiEvents<WGReshapeComponent>(WGReshapeUiKey.Key, subs =>
        {
            subs.Event<WGReshapeHairMessage>(OnHairMessage);
            subs.Event<WGReshapeHeightMessage>(OnHeightMessage);
        });
    }

    private void OnMapInit(Entity<WGReshapeComponent> ent, ref MapInitEvent args)
    {
        _actions.AddAction(ent, ref ent.Comp.ActionEntity, ent.Comp.Action);
        _ui.SetUi(ent.Owner, WGReshapeUiKey.Key, new InterfaceData("WGReshapeBoundUserInterface"));
    }

    private void OnShutdown(Entity<WGReshapeComponent> ent, ref ComponentShutdown args)
    {
        _actions.RemoveAction(ent, ent.Comp.ActionEntity);
        _ui.CloseUi(ent.Owner, WGReshapeUiKey.Key);
    }

    private void OnProfileLoaded(Entity<WGReshapeComponent> ent, ref ProfileLoadFinishedEvent args)
    {
        ent.Comp.OwnHeight = null;
    }

    /// <summary>A copy of a reshaped body keeps the height the limit counts from.</summary>
    private void OnSizeCopied(Entity<WGReshapeComponent> ent, ref SizeCopiedEvent args)
    {
        ent.Comp.OwnHeight = CompOrNull<WGReshapeComponent>(args.Source)?.OwnHeight;
    }

    private void OnAction(Entity<WGReshapeComponent> ent, ref WGReshapeActionEvent args)
    {
        if (args.Handled || _ready.Refuses(ent))
            return;

        args.Handled = true;
        UpdateWindow(ent);
        _ui.TryOpenUi(ent.Owner, WGReshapeUiKey.Key, ent);
    }

    /// <summary>Nobody else shapes this body.</summary>
    private void OnWindowMessage(Entity<WGReshapeComponent> ent, ref BoundUserInterfaceMessageAttempt args)
    {
        if (args.UiKey is WGReshapeUiKey.Key && args.Actor != ent.Owner)
            args.Cancel();
    }

    private void OnHairMessage(Entity<WGReshapeComponent> ent, ref WGReshapeHairMessage args) => TryStartHair(ent, args.Hair);

    private void OnHeightMessage(Entity<WGReshapeComponent> ent, ref WGReshapeHeightMessage args) => TryStartHeight(ent, args.Shift);

    /// <summary>Starts to work the hair into another style, or says why not.</summary>
    public bool TryStartHair(Entity<WGReshapeComponent> ent, string hair)
    {
        return CanChangeHair(ent, hair) && TryStart(ent, new WGReshapeDoAfterEvent { Hair = hair }, "wg-slime-reshape-hair-start");
    }

    /// <summary>Starts to stretch or settle to a height in percent from the character's own, or says why not.</summary>
    public bool TryStartHeight(Entity<WGReshapeComponent> ent, int shift)
    {
        return CanChangeHeight(ent, shift) &&
               TryStart(ent, new WGReshapeDoAfterEvent { Shift = shift }, "wg-slime-reshape-height-start");
    }

    private bool TryStart(Entity<WGReshapeComponent> ent, WGReshapeDoAfterEvent ev, LocId notice)
    {
        if (!CanPay(ent))
            return false;

        var args = new DoAfterArgs(EntityManager, ent, ent.Comp.Delay, ev, ent)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = false,
            MultiplyDelay = false,
        };
        if (!_doAfter.TryStartDoAfter(args))
            return false;

        TellAll(ent, notice);
        _audio.PlayPvs(ent.Comp.Sound, ent);
        return true;
    }

    /// <summary>What every change needs, at its start and at its end: a body in plain sight with something to give.</summary>
    private bool CanPay(Entity<WGReshapeComponent> ent)
    {
        if (_ready.RefusesInSight(ent))
            return false;

        if (_containers.IsEntityInContainer(ent))
        {
            _ready.Tell(ent, "wg-slime-reshape-room");
            return false;
        }

        if (TryComp<HungerComponent>(ent, out var hunger) && _hunger.IsHungerBelowState(ent, HungerThreshold.Peckish, comp: hunger))
        {
            _ready.Tell(ent, "wg-slime-reshape-hungry");
            return false;
        }

        return true;
    }

    private bool CanChangeHair(Entity<WGReshapeComponent> ent, string hair)
    {
        if (!TryComp<HumanoidAppearanceComponent>(ent, out var humanoid) ||
            !_markings.MarkingsByCategory(MarkingCategories.Hair).TryGetValue(hair, out var style) ||
            !_markings.CanBeApplied(humanoid.Species, humanoid.Sex, style, _prototypes) ||
            CurrentHair(humanoid)?.MarkingId == hair)
            return false;

        if (!_mirrors.IsHairCovered(ent))
            return true;

        _ready.Tell(ent, "wg-slime-reshape-covered");
        return false;
    }

    private bool CanChangeHeight(Entity<WGReshapeComponent> ent, int shift)
    {
        if (!TryComp<HumanoidAppearanceComponent>(ent, out var humanoid))
            return false;

        var (lowest, highest) = Range(ent, humanoid);
        return shift >= lowest && shift <= highest && shift != CurrentShift(ent, humanoid);
    }

    private static Marking? CurrentHair(HumanoidAppearanceComponent humanoid)
    {
        return humanoid.MarkingSet.TryGetCategory(MarkingCategories.Hair, out var worn) ? worn.FirstOrDefault() : null;
    }

    private static int CurrentShift(Entity<WGReshapeComponent> ent, HumanoidAppearanceComponent humanoid)
    {
        return ent.Comp.OwnHeight is { } own ? (int) MathF.Round((humanoid.Height / own - 1f) * 100f) : 0;
    }

    /// <summary>
    /// How far the height can move, in percent: up to the component's limit, and never past what the creator allows with
    /// this body's art and width.
    /// </summary>
    public (int Lowest, int Highest) Range(Entity<WGReshapeComponent> ent, HumanoidAppearanceComponent humanoid)
    {
        var own = ent.Comp.OwnHeight ?? humanoid.Height;
        var frame = _rigs.BodyOf(ent) is { } rig
            ? BodyRigSize.Snapshot(rig).Frame
            : CharacterFrame.Standard(humanoid.MarkingSet.GetForwardEnumerator());

        var lowest = 0;
        var highest = 0;
        while (lowest > -ent.Comp.MaxShift && Fits(lowest - 1))
        {
            lowest--;
        }

        while (highest < ent.Comp.MaxShift && Fits(highest + 1))
        {
            highest++;
        }

        return (lowest, highest);

        // The creator would leave this height as it is, and the width with it.
        bool Fits(int shift)
        {
            var height = Height(own, shift);
            var clamped = CharacterScale.Clamp(humanoid.Width, height, frame);
            return MathHelper.CloseTo(clamped.Height, height, 0.0001f) && MathHelper.CloseTo(clamped.Width, humanoid.Width, 0.0001f);
        }
    }

    private static float Height(float own, int shift) => own * (1f + shift / 100f);

    private void OnReshaped(Entity<WGReshapeComponent> ent, ref WGReshapeDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled)
            return;

        args.Handled = true;
        if (!CanPay(ent) || !TryComp<HumanoidAppearanceComponent>(ent, out var humanoid))
            return;

        if (args.Hair is { } hair)
        {
            if (!CanChangeHair(ent, hair))
                return;

            var before = CurrentHair(humanoid)?.MarkingId ?? "none";
            SetHair((ent, humanoid), hair);
            TellAll(ent, "wg-slime-reshape-hair-done");
            _adminLog.Add(LogType.Identity, LogImpact.Medium, $"{ToPrettyString(ent):actor} reshaped their hair from {before} to {hair}");
        }
        else
        {
            if (!CanChangeHeight(ent, args.Shift))
                return;

            var before = CurrentShift(ent, humanoid);
            SetHeight(ent, humanoid, args.Shift);
            TellAll(ent, args.Shift > before ? "wg-slime-reshape-taller" : "wg-slime-reshape-shorter");
            _adminLog.Add(LogType.Identity, LogImpact.Medium,
                $"{ToPrettyString(ent):actor} changed their height from {before}% to {args.Shift}% off their own");
        }

        if (TryComp<HungerComponent>(ent, out var hunger))
            _hunger.ModifyHunger(ent, -ent.Comp.Hunger, hunger);

        UpdateWindow(ent);
    }

    /// <summary>Puts another style on, in the colour the hair had. A bald head grows some in the colour of its skin.</summary>
    private void SetHair(Entity<HumanoidAppearanceComponent> ent, string hair)
    {
        var old = CurrentHair(ent.Comp);
        var colour = old is { MarkingColors.Count: > 0 } ? old.MarkingColors[0] : ent.Comp.SkinColor;
        if (old == null)
        {
            _humanoid.AddMarking(ent, hair, colour, humanoid: ent.Comp);
            return;
        }

        var style = _markings.Markings[hair];
        var colours = Enumerable.Range(0, style.Sprites.Count)
            .Select(i => i < old.MarkingColors.Count ? old.MarkingColors[i] : colour)
            .ToList();
        ent.Comp.MarkingSet.Replace(MarkingCategories.Hair, 0, new Marking(hair, colours) { Forced = old.Forced, Visible = old.Visible });
        Dirty(ent);
    }

    private void SetHeight(Entity<WGReshapeComponent> ent, HumanoidAppearanceComponent humanoid, int shift)
    {
        ent.Comp.OwnHeight ??= humanoid.Height;
        var before = humanoid.Height;
        humanoid.Height = Height(ent.Comp.OwnHeight.Value, shift);
        Dirty(ent, humanoid);

        // Keep what traits and the like did to the sprite's scale.
        EnsureComp<ScaleVisualsComponent>(ent);
        var appearance = EnsureComp<AppearanceComponent>(ent);
        if (!_appearance.TryGetData<Vector2>(ent, ScaleVisuals.Scale, out var scale, appearance))
            scale = new Vector2(humanoid.Width, before);

        _appearance.SetData(ent, ScaleVisuals.Scale, scale with { Y = scale.Y * humanoid.Height / before }, appearance);
        _sizes.Fit(ent, _rigs.BodyOf(ent));
    }

    private void UpdateWindow(Entity<WGReshapeComponent> ent)
    {
        if (!TryComp<HumanoidAppearanceComponent>(ent, out var humanoid))
            return;

        var (lowest, highest) = Range(ent, humanoid);
        _ui.SetUiState(ent.Owner, WGReshapeUiKey.Key, new WGReshapeState(CurrentShift(ent, humanoid), lowest, highest));
    }

    /// <summary>Says to the slime and to everyone who can see it what it is doing to itself.</summary>
    private void TellAll(EntityUid uid, string text)
    {
        _popup.PopupEntity(Loc.GetString(text), uid, uid);
        _popup.PopupEntity(Loc.GetString($"{text}-others", ("user", Identity.Entity(uid, EntityManager))), uid, Filter.PvsExcept(uid), true,
            PopupType.Medium);
    }
}
