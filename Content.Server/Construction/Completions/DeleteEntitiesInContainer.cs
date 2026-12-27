using System.Linq;
using Content.Shared.Construction;
using Robust.Server.Containers;
using Robust.Shared.Containers;

namespace Content.Server.Construction.Completions
{
    [DataDefinition]
    public sealed partial class DeleteEntitiesInContainer : IGraphAction
    {
        [DataField("container")] public string Container { get; private set; } = string.Empty;

        public void PerformAction(EntityUid uid, EntityUid? userUid, IEntityManager entityManager)
        {
            if (string.IsNullOrEmpty(Container))
                return;
            entityManager.System<Content.Server._WG.LazyParts.WGLazyPartsSystem>().Make(uid); // WOLFGATE(LazyParts): or parts still left as data turn up later

            var containerSys = entityManager.EntitySysManager.GetEntitySystem<ContainerSystem>();

            if (!containerSys.TryGetContainer(uid, Container, out var container))
                return;

            foreach (var contained in container.ContainedEntities.ToArray())
            {
                if(containerSys.Remove(contained, container))
                    entityManager.QueueDeleteEntity(contained);
            }
        }
    }
}
