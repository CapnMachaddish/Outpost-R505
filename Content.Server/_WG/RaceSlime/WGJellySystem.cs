using Content.Server._WG.Wolfmed.Gore;
using Content.Server.Body.Components;
using Content.Server.Body.Systems;
using Content.Server.Nutrition.Components;
using Content.Shared._WG.RaceSlime;
using Content.Shared.Administration.Logs;
using Content.Shared.Atmos.Rotting;
using Content.Shared.Body.Organ;
using Content.Shared.Body.Part;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Database;
using Content.Shared.Examine;
using Content.Shared.FixedPoint;
using Content.Shared.Kitchen.Components;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.NameModifier.EntitySystems;
using Content.Shared.Nutrition.Components;
using Content.Shared.Nutrition.EntitySystems;
using Content.Shared.Stacks;
using Content.Shared.Storage;
using Content.Shared.Tag;
using Content.Shared.Verbs;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._WG.RaceSlime;

/// <summary>
/// Jellied snacks: a slime sets a piece of food it carries inside in its own jelly. The maker pays about what the food
/// gains, everything that was in the food stays in it, and a close look always says who made it.
/// </summary>
public sealed partial class WGJellySystem : EntitySystem
{
    [Dependency] private BloodstreamSystem _bloodstream = default!;
    [Dependency] private HungerSystem _hunger = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private ISharedAdminLogManager _adminLog = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private NameModifierSystem _names = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private TagSystem _tags = default!;
    [Dependency] private WGSlimeReadySystem _ready = default!;
    [Dependency] private WolfmedGoreSystem _gore = default!;

    private static readonly TimeSpan TickInterval = TimeSpan.FromSeconds(2);

    private TimeSpan _nextTick;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGJellyMakerComponent, GetVerbsEvent<InnateVerb>>(OnGetVerbs);
        SubscribeLocalEvent<WGJellyMakerComponent, EntInsertedIntoContainerMessage>(OnInserted);
        SubscribeLocalEvent<WGJellyMakerComponent, EntRemovedFromContainerMessage>(OnRemoved);
        SubscribeLocalEvent<WGJelliedComponent, RefreshNameModifiersEvent>(OnRefreshName);
        SubscribeLocalEvent<WGJelliedComponent, ExaminedEvent>(OnExamined);
    }

    private void OnGetVerbs(Entity<WGJellyMakerComponent> ent, ref GetVerbsEvent<InnateVerb> args)
    {
        if (!args.CanInteract || !args.CanAccess || !Carries(ent, args.Target) || !CanSet(ent, args.Target) ||
            HasComp<WGSettingInJellyComponent>(args.Target))
            return;

        var target = args.Target;
        args.Verbs.Add(new InnateVerb
        {
            Act = () => TryStart(ent, target),
            Text = Loc.GetString("wg-slime-jelly-verb"),
            Message = Loc.GetString("wg-slime-jelly-verb-message"),
            Icon = new SpriteSpecifier.Texture(new ResPath("/Textures/Interface/VerbIcons/cutlery.svg.192dpi.png")),
        });
    }

    /// <summary>Whether the item is in the slime's own body, not in something it wears.</summary>
    private bool Carries(EntityUid maker, EntityUid item)
    {
        return _containers.TryGetContainingContainer((item, null, null), out var container) &&
               container.Owner == maker && container.ID == StorageComponent.ContainerId;
    }

    /// <summary>Whether something is a piece of fruit, bread or cooked meat that can be set, told from its looks alone.</summary>
    public bool CanSet(Entity<WGJellyMakerComponent> ent, EntityUid item)
    {
        if (!TryComp<FoodComponent>(item, out var food) || food.RequiresSpecialDigestion ||
            HasComp<WGJelliedComponent>(item) || HasComp<SliceableFoodComponent>(item) || HasComp<StackComponent>(item) ||
            HasComp<MobStateComponent>(item) || HasComp<OrganComponent>(item) || HasComp<BodyPartComponent>(item) ||
            HasComp<RottingComponent>(item) ||
            // A sandwich or burger that has been started holds more than it is.
            TryComp<FoodSequenceStartPointComponent>(item, out var start) && start.FoodLayers.Count > 0)
            return false;

        return _tags.HasAnyTag(item, ent.Comp.Sets) || _tags.HasTag(item, ent.Comp.Meat) && _tags.HasTag(item, ent.Comp.Cooked);
    }

    /// <summary>Starts to set a piece of food the slime carries inside, or says why not.</summary>
    public bool TryStart(Entity<WGJellyMakerComponent> ent, EntityUid item)
    {
        if (_ready.Refuses(ent) || !Carries(ent, item) || !CanSet(ent, item) || HasComp<WGSettingInJellyComponent>(item) || !CanPay(ent))
            return false;

        var setting = AddComp<WGSettingInJellyComponent>(item);
        setting.Maker = ent;
        setting.DoneAt = _timing.CurTime + ent.Comp.SetTime;
        _ready.Tell(ent, "wg-slime-jelly-start");
        return true;
    }

    private bool CanPay(Entity<WGJellyMakerComponent> ent)
    {
        if (TryComp<HungerComponent>(ent, out var hunger) && !_hunger.IsHungerBelowState(ent, HungerThreshold.Peckish, comp: hunger) &&
            TryComp<BloodstreamComponent>(ent, out var blood) && _bloodstream.GetBloodLevelPercentage(ent, blood) >= ent.Comp.MinSlime)
            return true;

        _ready.Tell(ent, "wg-slime-jelly-spent");
        return false;
    }

    private void OnInserted(Entity<WGJellyMakerComponent> ent, ref EntInsertedIntoContainerMessage args)
    {
        if (ent.Comp.Hinted || args.Container.ID != StorageComponent.ContainerId || !CanSet(ent, args.Entity))
            return;

        ent.Comp.Hinted = true;
        _ready.Tell(ent, "wg-slime-jelly-hint");
    }

    private void OnRemoved(Entity<WGJellyMakerComponent> ent, ref EntRemovedFromContainerMessage args)
    {
        if (args.Container.ID == StorageComponent.ContainerId && !TerminatingOrDeleted(args.Entity))
            RemComp<WGSettingInJellyComponent>(args.Entity);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_timing.CurTime < _nextTick)
            return;

        _nextTick = _timing.CurTime + TickInterval;
        var query = EntityQueryEnumerator<WGSettingInJellyComponent>();
        while (query.MoveNext(out var uid, out var setting))
        {
            if (_timing.CurTime < setting.DoneAt)
                continue;

            RemCompDeferred(uid, setting);
            Finish(uid, setting.Maker);
        }
    }

    private void Finish(EntityUid item, EntityUid maker)
    {
        if (!TryComp<WGJellyMakerComponent>(maker, out var comp) || _mobState.IsDead(maker) || !Carries(maker, item) ||
            !CanSet((maker, comp), item) || !CanPay((maker, comp)) ||
            !TryComp<FoodComponent>(item, out var food) || !TryComp<BloodstreamComponent>(maker, out var bloodstream) ||
            !_solutions.TryGetSolution(maker, bloodstream.BloodSolutionName, out var blood, out _) ||
            !_solutions.TryGetSolution(item, food.Solution, out var inside, out var contents))
            return;

        var slime = _solutions.SplitSolution(blood.Value, comp.Slime);
        _solutions.SetCapacity(inside.Value, FixedPoint2.Max(contents.MaxVolume, contents.Volume + slime.Volume));
        _solutions.TryAddSolution(inside.Value, slime);
        _hunger.ModifyHunger(maker, -comp.Hunger);

        var jelly = EnsureComp<WGJelliedComponent>(item);
        jelly.Color = _gore.GetBloodColor(maker) ?? Color.White;
        jelly.Maker = Name(maker);
        Dirty(item, jelly);
        _names.RefreshNameModifiers(item);
        KeepWhole(item);

        _audio.PlayEntity(comp.Sound, maker, maker);
        _ready.Tell(maker, "wg-slime-jelly-done");
        _adminLog.Add(LogType.Action, LogImpact.Low, $"{ToPrettyString(maker):actor} set {ToPrettyString(item):item} in their jelly");
    }

    /// <summary>
    /// Keeps the slime and its maker's name together: jellied food is no part of a burger, taco or sandwich, and can't be
    /// ground or juiced. The prep board won't cut it either (WGCookingSystem.ChopOptions).
    /// </summary>
    private void KeepWhole(EntityUid item)
    {
        RemComp<FoodSequenceElementComponent>(item);
        RemComp<FoodSequenceStartPointComponent>(item);
        RemComp<ExtractableComponent>(item);
    }

    private void OnRefreshName(Entity<WGJelliedComponent> ent, ref RefreshNameModifiersEvent args)
    {
        args.AddModifier("wg-slime-jelly-name");
    }

    private void OnExamined(Entity<WGJelliedComponent> ent, ref ExaminedEvent args)
    {
        if (args.IsInDetailsRange)
            args.PushMarkup(Loc.GetString("wg-slime-jelly-examine", ("maker", FormattedMessage.EscapeText(ent.Comp.Maker))));
    }
}
