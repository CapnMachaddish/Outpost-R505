using Content.Server._WG.Cooking;
using Content.Server._WG.Farming;
using Content.Server._WG.RaceFelionoid.Pride;
using Content.Server.Construction;
using Content.Server.Construction.Components;
using Content.Server.DoAfter;
using Content.Server.Hands.Systems;
using Content.Server.Popups;
using Content.Shared._WG.Bonfires;
using Content.Shared._WG.Cooking;
using Content.Shared.Construction;
using Content.Shared.Construction.Steps;
using Content.Shared.DoAfter;
using Content.Shared.Interaction;
using Content.Shared.Tag;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Bonfires;

/// <summary>
/// Cooks raw meat held over a lit fire into what its own cooking graph makes of it, the same steak or cutlet a grill
/// gives. Hunted game, which has no graph, becomes what a pan makes of it.
/// </summary>
public sealed partial class WGCampfireCookingSystem : EntitySystem
{
    [Dependency] private ConstructionSystem _construction = default!;
    [Dependency] private DoAfterSystem _doAfter = default!;
    [Dependency] private HandsSystem _hands = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private TagSystem _tag = default!;
    [Dependency] private WGCookingSystem _cooking = default!;
    [Dependency] private WGPrideMealSystem _pride = default!;

    private static readonly ProtoId<TagPrototype> Meat = "Meat";
    private static readonly ProtoId<TagPrototype> GameMeat = "WGGameMeat";

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGCampfireCookingComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<WGCampfireCookingComponent, WGCampfireCookDoAfterEvent>(OnCooked);
    }

    private void OnInteractUsing(Entity<WGCampfireCookingComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || CookedForm(args.Used) == null)
            return;

        args.Handled = true;
        if (!IsLit(ent))
        {
            _popup.PopupEntity(Loc.GetString("wg-bonfire-cook-out", ("fire", ent.Owner)), ent, args.User);
            return;
        }

        var started = _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, args.User, ent.Comp.CookTime,
            new WGCampfireCookDoAfterEvent(), ent, ent, args.Used)
        {
            NeedHand = true,
            BreakOnMove = true,
            BreakOnDamage = true,
        });
        if (started)
            _popup.PopupEntity(Loc.GetString("wg-bonfire-cook-start", ("item", args.Used), ("fire", ent.Owner)), ent, args.User);
    }

    private void OnCooked(Entity<WGCampfireCookingComponent> ent, ref WGCampfireCookDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled || args.Used is not { } raw || TerminatingOrDeleted(raw)
            || !IsLit(ent) || CookedForm(raw) is not { } form)
            return;

        args.Handled = true;
        var cooked = SpawnAtPosition(form, Transform(args.User).Coordinates);
        _cooking.SetQuality(cooked, CompOrNull<WGProduceQualityComponent>(raw)?.Quality);
        _pride.Carry(raw, cooked);
        _audio.PlayPvs(ent.Comp.CookedSound, ent);
        Del(raw);
        _hands.PickupOrDrop(args.User, cooked);
    }

    private bool IsLit(EntityUid fire) => !TryComp<WGBonfireFuelComponent>(fire, out var fuel) || fuel.Lit;

    /// <summary>What heat makes of a piece of raw meat, or null for anything else.</summary>
    public EntProtoId? CookedForm(EntityUid item)
    {
        if (_tag.HasTag(item, GameMeat))
            return _cooking.CookRecipe(item, WGCookMethod.Fry)?.Result;

        if (!_tag.HasTag(item, Meat) || !TryComp<ConstructionComponent>(item, out var construction)
            || _construction.GetCurrentGraph(item, construction) is not { } graph
            || _construction.GetCurrentNode(item, construction) is not { } node)
            return null;

        foreach (var edge in node.Edges)
        {
            if (edge.Steps.Count == 1 && edge.Steps[0] is TemperatureConstructionGraphStep { MinTemperature: not null }
                && _construction.GetNodeFromGraph(graph, edge.Target)?.Entity.GetId(item, null, new(EntityManager)) is { } id)
                return id;
        }

        return null;
    }
}
