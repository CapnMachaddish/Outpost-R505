using Content.Server.Construction.Components;
using Content.Shared._WG.Inspector;
using Content.Shared.Administration;
using Content.Shared.Body.Organ;
using Content.Shared.Body.Part;
using Content.Shared.Chemistry.Components.SolutionManager;
using Content.Shared.Interaction.Components;
using Content.Shared.Inventory.VirtualItem;
using Robust.Shared.Containers;
using Robust.Shared.Physics.Components;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Inspector.Cards;

/// <summary>Everything inside an entity as a tree, through the container system.</summary>
public sealed partial class WGInspectorContainerCard : WGInspectorCard
{
    [Dependency] private IPrototypeManager _prototypes = default!;

    private const int MaxDepth = 4;
    private const int MaxLines = 200;

    public override string Component => "ContainerContainer";
    public override string Title => "wg-inspector-card-container";

    public override void Fill(EntityUid uid, List<WGInspectorCardLine> lines)
    {
        AddContents(uid, lines, 0);
        if (lines.Count >= MaxLines)
            lines.Add(new WGInspectorCardLine { Text = Loc.GetString("wg-inspector-card-container-more", ("max", MaxLines)) });
    }

    private void AddContents(EntityUid uid, List<WGInspectorCardLine> lines, int depth)
    {
        if (!Entities.TryGetComponent<ContainerManagerComponent>(uid, out var manager))
            return;

        foreach (var (id, container) in manager.Containers)
        {
            if (lines.Count >= MaxLines)
                return;

            // Further down only what holds something is worth a line.
            if (depth > 0 && container.ContainedEntities.Count == 0)
                continue;

            var line = new WGInspectorCardLine
            {
                Text = Loc.GetString("wg-inspector-card-container-name", ("id", id), ("count", container.ContainedEntities.Count)),
                Depth = depth * 2,
            };
            if (depth == 0)
            {
                var put = Button("put", id, "wg-inspector-card-container-put", "plus");
                put.Input = WGInspectorInput.Prototype;
                put.ProtoKind = "entity";
                put.Needs = AdminFlags.Spawn;
                line.Buttons.Add(put);
            }

            lines.Add(line);
            foreach (var inside in container.ContainedEntities)
            {
                if (lines.Count >= MaxLines)
                    return;

                var net = Entities.GetNetEntity(inside);
                var item = new WGInspectorCardLine { Text = NameOf(inside), Depth = depth * 2 + 1, Link = net };
                if (!IsPartOf(inside, uid, id))
                    item.Buttons.Add(Button("take", net.ToString(), "wg-inspector-card-container-take", "arrow-up-from-bracket"));

                lines.Add(item);

                if (depth < MaxDepth)
                    AddContents(inside, lines, depth + 1);
            }
        }
    }

    /// <summary>
    /// Whether something belongs to its holder and was not put in: anything without a physical body, such as a solution's
    /// own entity, an action or a status effect; the organs and limbs of a body; the board and parts a machine is made of;
    /// and what is marked as not removable, or only stands for something held elsewhere.
    /// </summary>
    private bool IsPartOf(EntityUid inside, EntityUid holder, string container)
    {
        return !Entities.HasComponent<PhysicsComponent>(inside)
            || Entities.HasComponent<ContainedSolutionComponent>(inside)
            || Entities.HasComponent<UnremoveableComponent>(inside)
            || Entities.HasComponent<VirtualItemComponent>(inside)
            || Entities.TryGetComponent<OrganComponent>(inside, out var organ) && organ.Body != null
            || Entities.TryGetComponent<BodyPartComponent>(inside, out var part) && part.Body != null
            || Entities.HasComponent<MachineComponent>(holder)
                && container is MachineFrameComponent.BoardContainerName or MachineFrameComponent.PartContainerName
            || Entities.HasComponent<ComputerComponent>(holder) && container == "board";
    }

    public override WGInspectorCardOutcome Act(EntityUid uid, WGInspectorCardRequest request)
    {
        return request.Action == "put" ? Put(uid, request.Target, request.Prototype) : Take(request.Target);
    }

    private WGInspectorCardOutcome Put(EntityUid uid, string id, string prototype)
    {
        if (!_prototypes.HasIndex<EntityPrototype>(prototype))
            return Refuse("wg-inspector-refuse-prototype", ("kind", "entity"), ("id", prototype));

        if (!Entities.TrySpawnInContainer(prototype, uid, id, out var spawned))
            return Refuse("wg-inspector-card-container-full");

        var made = spawned.Value;
        var name = NameOf(made);
        return new WGInspectorCardOutcome(
            true,
            Loc.GetString("wg-inspector-card-container-put-done", ("item", name)),
            string.Empty,
            $"{name} ({prototype})",
            () =>
            {
                if (!Entities.EntityExists(made))
                    return false;

                Entities.DeleteEntity(made);
                return true;
            });
    }

    private WGInspectorCardOutcome Take(string target)
    {
        var containers = Sys<SharedContainerSystem>();
        if (!NetEntity.TryParse(target, out var net)
            || !Entities.TryGetEntity(net, out var found)
            || !containers.TryGetContainingContainer((found.Value, null, null), out var container))
            return Refuse("wg-inspector-refuse-changed");

        var item = found.Value;
        var name = NameOf(item);
        if (!containers.Remove(item, container))
            return Refuse("wg-inspector-card-container-held", ("item", name));

        var owner = container.Owner;
        var id = container.ID;
        return new WGInspectorCardOutcome(
            true,
            Loc.GetString("wg-inspector-card-container-take-done", ("item", name)),
            $"{name} ({net}) in {id}",
            string.Empty,
            () => Entities.EntityExists(item)
                  && Entities.EntityExists(owner)
                  && containers.TryGetContainer(owner, id, out var back)
                  && containers.Insert(item, back));
    }

    private string NameOf(EntityUid uid)
    {
        return Entities.GetComponent<MetaDataComponent>(uid).EntityName;
    }
}
