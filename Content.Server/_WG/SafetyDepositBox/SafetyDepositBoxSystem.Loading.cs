using System.IO;
using Content.Server.Database;
using Content.Shared._WG.SafetyDepositBox.Components;
using Robust.Shared.EntitySerialization;

namespace Content.Server._WG.SafetyDepositBox;

// Loads a stored box's items for a withdrawal, so that one that doesn't load is kept and not lost.
public sealed partial class SafetyDepositBoxSystem
{
    /// <summary>
    /// A stored item can name an entity it was saved without, such as a repair credit's ship. It loads with nothing
    /// there, which is no error.
    /// </summary>
    public static readonly DeserializationOptions StoredItemOptions = DeserializationOptions.Default with { LogInvalidEntities = false };

    /// <summary>
    /// Loads a stored box's items into null space, and lists the rows they came from in <paramref name="taken"/>. A
    /// row that doesn't load is logged with its data and left out, so it stays in the database. Returns how many
    /// failed, blank rows aside: nothing can ever come out of those, and the player would hear of them every time.
    /// </summary>
    private int LoadStoredItems(WayfarerSafetyDepositBox box, List<EntityUid> loaded, List<int> taken)
    {
        var failed = 0;
        foreach (var row in box.Items)
        {
            if (string.IsNullOrWhiteSpace(row.EntityData))
            {
                Log.Warning($"Item row {row.Id} of safety deposit box {box.BoxId} is blank. The row is kept.");
                continue;
            }

            Entity<TransformComponent>? entity = null;
            try
            {
                using var reader = new StringReader(row.EntityData);
                if (_loader.TryLoadEntity(reader, "safety deposit box", out entity, StoredItemOptions))
                {
                    var item = entity.Value.Owner;
                    // Mark item as having been stored in a deposit box
                    EnsureComp<SafetyDepositStoredComponent>(item);
                    ClearSavedCooldowns(item);
                    ReconnectDevices(item);
                    loaded.Add(item);
                    taken.Add(row.Id);
                    continue;
                }

                Log.Error($"Failed to load item row {row.Id} of safety deposit box {box.BoxId}. The row is kept: {row.EntityData}");
            }
            catch (Exception ex)
            {
                Log.Error($"Failed to load item row {row.Id} of safety deposit box {box.BoxId}. The row is kept: {row.EntityData}\n{ex}");
                if (entity is { } broken)
                    Del(broken.Owner);
            }

            failed++;
        }

        return failed;
    }

    /// <summary>Deletes a box and everything loaded for it when the database didn't give them up.</summary>
    private void DiscardWithdrawal(EntityUid boxEntity, IEnumerable<EntityUid> loaded)
    {
        if (!TerminatingOrDeleted(boxEntity))
            Del(boxEntity);

        foreach (var item in loaded)
        {
            if (!TerminatingOrDeleted(item))
                Del(item);
        }
    }
}
