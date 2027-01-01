using System.Linq;
using Content.Shared._WG.RaceGoblin.Kitbash;
using Content.Shared.Database;
using Content.Shared.Item;
using Content.Shared.Materials;
using Content.Shared.Popups;
using Content.Shared.Prying.Components;
using Content.Shared.Storage;
using Content.Shared.Tools;
using Content.Shared.Verbs;
using Robust.Shared.Containers;
using Robust.Shared.Maths;
using Robust.Shared.Utility;

namespace Content.Server._WG.RaceGoblin.Kitbash;

/// <summary>Two tools tied into one with a piece of rubbish.</summary>
public sealed partial class WGKitbashSystem
{
    private static readonly SpriteSpecifier LashIcon =
        new SpriteSpecifier.Texture(new ResPath("/Textures/_WG/FontAwesome/Solid/screwdriver-wrench.svg.192dpi.png"));

    private void InitializeLashing()
    {
        SubscribeLocalEvent<WGKitbasherComponent, WGLashToolsDoAfterEvent>(OnLashed);
        SubscribeLocalEvent<WGLashedToolComponent, GetVerbsEvent<Verb>>(OnLashedVerbs);
        SubscribeLocalEvent<WGLashedToolComponent, WGTakeApartDoAfterEvent>(OnLashedApart);
        SubscribeLocalEvent<WGLashedToolComponent, GotReclaimedEvent>(OnLashedReclaimed);
    }

    private void AddLashVerb(Entity<WGKitbasherComponent> ent, EntityUid held, GetVerbsEvent<InnateVerb> args)
    {
        var other = args.Target;
        args.Verbs.Add(new InnateVerb
        {
            Text = Loc.GetString("wg-lashed-verb", ("held", held)),
            Message = Loc.GetString("wg-lashed-verb-message"),
            Icon = LashIcon,
            Act = () => TryStartLashing(ent, held, other),
        });
    }

    /// <summary>Has a goblin start tying the tool they hold to another in reach.</summary>
    public bool TryStartLashing(Entity<WGKitbasherComponent> ent, EntityUid held, EntityUid other)
    {
        if (LashRefused(ent, held, other) || !StartWork(ent, ent.Comp.LashTime, new WGLashToolsDoAfterEvent(), other, held))
            return false;

        _popup.PopupEntity(Loc.GetString("wg-lashed-start"), ent, ent);
        _audio.PlayPvs(ent.Comp.Sound, ent);
        return true;
    }

    private bool LashRefused(Entity<WGKitbasherComponent> ent, EntityUid held, EntityUid other)
    {
        return Refuse(ent, _body.Refusal(ent))
               || Refuse(ent, LashRefusal(ent, held), held)
               || Refuse(ent, LashRefusal(ent, other), other)
               || Refuse(ent, held == other || Job(ent, held) == Job(ent, other) ? "wg-lashed-same-job" : null)
               || Refuse(ent, !_hands.IsHolding(ent.Owner, held) || !_scraps.CanReach(ent, other) ? "wg-lashed-out-of-reach" : null)
               || Refuse(ent, _scraps.InReach(ent).Count == 0 ? "wg-lashed-no-binding" : null);
    }

    /// <summary>
    /// Why a tool can't be lashed, as a loc id, or null. Only plain hand tools with one job can: nothing with fuel, charge,
    /// contents or a second use of its own, and nothing that opens powered or bolted doors.
    /// </summary>
    private string? LashRefusal(Entity<WGKitbasherComponent> ent, EntityUid tool)
    {
        if (HasComp<WGLashedToolComponent>(tool))
            return "wg-lashed-already";

        if (Job(ent, tool) == null
            || _whitelist.IsBlacklistPass(ent.Comp.Blacklist, tool)
            || TryComp<PryingComponent>(tool, out var prying) && (prying.PryPowered || prying.Force)
            || !TryComp<ItemComponent>(tool, out var item)
            || _items.GetSizePrototype(item.Size) > _prototypes.Index(ent.Comp.MaxSize)
            || HasContents(tool))
            return "wg-lashed-refuse";

        return null;
    }

    /// <summary>The one job of a tool, or null if it has none, several, or one that can't be lashed.</summary>
    private string? Job(Entity<WGKitbasherComponent> ent, EntityUid tool)
    {
        var jobs = _prototypes.EnumeratePrototypes<ToolQualityPrototype>().Where(quality => _tools.HasQuality(tool, quality.ID)).ToList();
        return jobs.Count == 1 && ent.Comp.Jobs.Any(job => job.Id == jobs[0].ID) ? jobs[0].ID : null;
    }

    /// <summary>Whether something is inside a tool, other than the rubbish a rigged one is made of.</summary>
    private bool HasContents(EntityUid tool)
    {
        return TryComp<ContainerManagerComponent>(tool, out var manager)
               && manager.Containers.Values.Any(container => container.ID != WGRiggedToolComponent.Scraps && container.ContainedEntities.Count > 0);
    }

    private void OnLashed(Entity<WGKitbasherComponent> ent, ref WGLashToolsDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled || args.Used is not { } held || args.Target is not { } other)
            return;

        args.Handled = true;
        if (LashRefused(ent, held, other) || Job(ent, held) is not { } front || Job(ent, other) is not { } back)
            return;

        // Together they take as much room as they did apart.
        var cells = _items.GetItemShape(held).GetArea() + _items.GetItemShape(other).GetArea();
        var binding = _scraps.InReach(ent)[0];

        var made = SpawnAtPosition(ent.Comp.Lashed, Transform(ent).Coordinates);
        if (!_scraps.TakeInto(ent, held, _containers.EnsureContainer<ContainerSlot>(made, WGLashedToolComponent.FirstSlot))
            || !_scraps.TakeInto(ent, other, _containers.EnsureContainer<ContainerSlot>(made, WGLashedToolComponent.SecondSlot))
            || !_scraps.TakeInto(ent, binding, _containers.EnsureContainer<Container>(made, WGLashedToolComponent.BindingContainer)))
        {
            GiveBackAll(made, ent);
            QueueDel(made);
            Refuse(ent, "wg-kitbash-stuck");
            return;
        }

        _items.SetShape(made, new List<Box2i> { new(0, 0, 1, Math.Max(1, (cells + 1) / 2) - 1) });
        _meta.SetEntityName(made, Loc.GetString("wg-lashed-name",
            ("front", Loc.GetString($"wg-lashed-front-{front.ToLowerInvariant()}")),
            ("back", Loc.GetString($"wg-lashed-back-{back.ToLowerInvariant()}"))));
        _quirks.Give(made);
        _hands.PickupOrDrop(ent, made);
        _popup.PopupEntity(Loc.GetString("wg-lashed-done", ("tool", made)), ent, ent);
        _adminLog.Add(LogType.Action, LogImpact.Low,
            $"{ToPrettyString(ent.Owner):actor} lashed {ToPrettyString(held):tool} to {ToPrettyString(other):tool}");
    }

    #region Taking apart

    private void OnLashedVerbs(Entity<WGLashedToolComponent> ent, ref GetVerbsEvent<Verb> args)
    {
        AddApartVerb(ent, args);
    }

    private void OnLashedApart(Entity<WGLashedToolComponent> ent, ref WGTakeApartDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled || EntityManager.IsQueuedForDeletion(ent))
            return;

        args.Handled = true;
        _adminLog.Add(LogType.Action, LogImpact.Low, $"{ToPrettyString(args.User):actor} took {ToPrettyString(ent.Owner):tool} apart");
        ComeApart(ent, args.User, args.User);
    }

    /// <summary>A recycler gets the lashing. The tools come out beside it, and pay once each if they go in after it.</summary>
    private void OnLashedReclaimed(Entity<WGLashedToolComponent> ent, ref GotReclaimedEvent args)
    {
        GiveBackAll(ent, null);
    }

    /// <summary>Turns out both tools and what tied them, as they went in.</summary>
    private void GiveBackAll(EntityUid tool, EntityUid? user)
    {
        foreach (var id in new[] { WGLashedToolComponent.FirstSlot, WGLashedToolComponent.SecondSlot, WGLashedToolComponent.BindingContainer })
        {
            if (!_containers.TryGetContainer(tool, id, out var container))
                continue;

            foreach (var item in container.ContainedEntities.ToArray())
            {
                TurnOut(tool, item, container, user);
            }
        }
    }

    #endregion
}
