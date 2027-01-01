using System.Linq;
using Content.Shared._WG.RaceGoblin.Kitbash;
using Content.Shared.Database;
using Content.Shared.Examine;
using Content.Shared.Verbs;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.RaceGoblin.Kitbash;

/// <summary>Tools rigged out of rubbish: slow, and good for a few uses.</summary>
public sealed partial class WGKitbashSystem
{
    private static readonly VerbCategory RigCategory = new("wg-rigged-verb-category", null);

    private void InitializeRigging()
    {
        SubscribeLocalEvent<WGKitbasherComponent, WGRigToolDoAfterEvent>(OnRigged);
        SubscribeLocalEvent<WGRiggedToolComponent, GetVerbsEvent<Verb>>(OnRiggedVerbs);
        SubscribeLocalEvent<WGRiggedToolComponent, WGTakeApartDoAfterEvent>(OnRiggedApart);
        SubscribeLocalEvent<WGRiggedToolComponent, ExaminedEvent>(OnRiggedExamined);
    }

    private void AddRigVerbs(Entity<WGKitbasherComponent> ent, GetVerbsEvent<InnateVerb> args)
    {
        var scrap = args.Target;
        foreach (var tool in ent.Comp.Rigged)
        {
            if (!_prototypes.TryIndex(tool, out var prototype))
                continue;

            args.Verbs.Add(new InnateVerb
            {
                Category = RigCategory,
                Text = prototype.Name,
                Message = Loc.GetString("wg-rigged-verb-message", ("count", ent.Comp.Scraps)),
                Act = () => TryStartRigging(ent, scrap, tool),
            });
        }
    }

    /// <summary>Has a goblin start on a tool, beginning with one piece of rubbish and adding whatever else is in reach.</summary>
    public bool TryStartRigging(Entity<WGKitbasherComponent> ent, EntityUid scrap, EntProtoId tool)
    {
        if (!ent.Comp.Rigged.Contains(tool)
            || Refuse(ent, _body.Refusal(ent))
            || Refuse(ent, _scraps.Refusal(scrap), scrap)
            || Refuse(ent, _scraps.InReach(ent, scrap).Count < ent.Comp.Scraps ? "wg-rigged-too-little" : null)
            || !StartWork(ent, ent.Comp.RigTime, new WGRigToolDoAfterEvent(tool), scrap))
            return false;

        _popup.PopupEntity(Loc.GetString("wg-rigged-start"), ent, ent);
        _audio.PlayPvs(ent.Comp.Sound, ent);
        return true;
    }

    private void OnRigged(Entity<WGKitbasherComponent> ent, ref WGRigToolDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled || !ent.Comp.Rigged.Contains(args.Tool))
            return;

        args.Handled = true;
        var pieces = _scraps.InReach(ent, args.Target).Take(ent.Comp.Scraps).ToList();
        if (Refuse(ent, _body.Refusal(ent)) || Refuse(ent, pieces.Count < ent.Comp.Scraps ? "wg-rigged-too-little" : null))
            return;

        var made = SpawnAtPosition(args.Tool, Transform(ent).Coordinates);
        var container = _containers.EnsureContainer<Container>(made, WGRiggedToolComponent.Scraps);
        if (!pieces.All(piece => _scraps.TakeInto(ent, piece, container)))
        {
            // Something is stuck to their hands. Everything goes back.
            foreach (var piece in container.ContainedEntities.ToArray())
            {
                TurnOut(made, piece, container, ent);
            }

            QueueDel(made);
            Refuse(ent, "wg-kitbash-stuck");
            return;
        }

        if (TryComp<WGRiggedToolComponent>(made, out var rigged))
            rigged.FallsApartAt = _timing.CurTime + rigged.Life;

        _quirks.Give(made);
        _hands.PickupOrDrop(ent, made);
        _popup.PopupEntity(Loc.GetString("wg-rigged-done", ("tool", made)), ent, ent);
        _adminLog.Add(LogType.Action, LogImpact.Low, $"{ToPrettyString(ent.Owner):actor} rigged {ToPrettyString(made):tool} out of rubbish");
    }

    private void OnRiggedVerbs(Entity<WGRiggedToolComponent> ent, ref GetVerbsEvent<Verb> args)
    {
        AddApartVerb(ent, args);
    }

    private void OnRiggedApart(Entity<WGRiggedToolComponent> ent, ref WGTakeApartDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled || EntityManager.IsQueuedForDeletion(ent))
            return;

        args.Handled = true;
        _adminLog.Add(LogType.Action, LogImpact.Low, $"{ToPrettyString(args.User):actor} took {ToPrettyString(ent.Owner):tool} apart");
        LetGo(ent, args.User);
        GiveBackScraps(ent, args.User);
        QueueDel(ent);
    }

    private void OnRiggedExamined(Entity<WGRiggedToolComponent> ent, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange)
            return;

        args.PushMarkup(Loc.GetString("wg-rigged-examine", ("uses", ent.Comp.Uses)));
        if (ent.Comp.FallsApartAt > _timing.CurTime)
            args.PushMarkup(Loc.GetString("wg-rigged-examine-age", ("minutes", (int) Math.Ceiling((ent.Comp.FallsApartAt - _timing.CurTime).TotalMinutes))));

        if (_containers.TryGetContainer(ent, WGRiggedToolComponent.Scraps, out var container) && container.ContainedEntities.Count > 0)
            args.PushMarkup(Loc.GetString("wg-rigged-examine-pieces", ("pieces", string.Join(", ", container.ContainedEntities.Select(piece => Name(piece))))));
    }
}
