using System.Linq;
using System.Reflection;
using Robust.Shared.EntitySerialization;
using Robust.Shared.Serialization.Manager;
using Robust.Shared.Serialization.Markdown.Mapping;

namespace Content.Server._WG.Shards;

/// <summary>
/// The engine leaves out a whole thing with all that is in it when one of its components can't be written, such as a body
/// over a list of alerts. A zone leaves out that component and keeps the rest.
/// </summary>
public sealed partial class WGShardSystem
{
    [Dependency] private ISerializationManager _serialization = default!;

    /// <summary>The engine decides once for each type of component whether it is saved, and offers no other way to say so.</summary>
    private static readonly FieldInfo? UnsavedField =
        typeof(ComponentRegistration).GetField($"<{nameof(ComponentRegistration.Unsaved)}>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic);

    /// <summary>Serializes one thing, without the components that can't be.</summary>
    private void SerializeWhatCanBe(EntitySerializer serializer, EntityUid uid)
    {
        var broken = serializer.ErroringEntities.ToHashSet();
        serializer.SerializeEntity(uid);
        if (!serializer.ErroringEntities.Contains(uid) || UnsavedField == null)
            return;

        var culprits = new List<ComponentRegistration>();
        foreach (var component in AllComps(uid))
        {
            var registration = _components.GetRegistration(component.GetType());
            if (registration.Unsaved)
                continue;

            try
            {
                _serialization.WriteValueAs<MappingDataNode>(component.GetType(), component, alwaysWrite: true, context: serializer);
            }
            catch (Exception)
            {
                culprits.Add(registration);
            }
        }

        if (culprits.Count == 0)
            return;

        // It and what is in it were struck off. Nothing in it has been written yet, as that comes after.
        serializer.ErroringEntities.IntersectWith(broken);
        try
        {
            foreach (var culprit in culprits)
            {
                UnsavedField.SetValue(culprit, true);
            }

            serializer.SerializeEntity(uid);
        }
        finally
        {
            foreach (var culprit in culprits)
            {
                UnsavedField.SetValue(culprit, false);
            }
        }

        Log.Error($"{ToPrettyString(uid)} goes to disk without what can't be written: {string.Join(", ", culprits.Select(culprit => culprit.Name))}.");
    }
}