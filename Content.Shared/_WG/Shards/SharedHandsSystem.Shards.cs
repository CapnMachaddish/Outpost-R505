using System.Linq;
using Content.Shared.Hands.Components;

namespace Content.Shared.Hands.EntitySystems;

public abstract partial class SharedHandsSystem
{
    /// <summary>Puts the hands of a body in an order. Hands it doesn't have are skipped, and any not named come last.</summary>
    public void WGSetOrder(Entity<HandsComponent> ent, IReadOnlyCollection<string> order)
    {
        ent.Comp.SortedHands = order.Where(ent.Comp.Hands.ContainsKey).Union(ent.Comp.SortedHands).ToList();
        Dirty(ent);
    }
}