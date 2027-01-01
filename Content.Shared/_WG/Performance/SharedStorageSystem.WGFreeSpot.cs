using System.Diagnostics.CodeAnalysis;
using Content.Shared.Item;

namespace Content.Shared.Storage.EntitySystems;

/// <summary>
/// The search for a free spot in a storage grid. The stored items are marked on a map of the grid once per search, where
/// asking each of them about every square, in every turn, took a full ore box most of a tick per item.
/// </summary>
public abstract partial class SharedStorageSystem
{
    /// <summary>The storage's squares, row by row; true where one is part of the grid and free.</summary>
    private bool[] _wgFree = new bool[64];

    /// <summary>The turns to try and the item's shape in each, at the origin.</summary>
    private readonly List<(ItemStorageLocation Turn, IReadOnlyList<Box2i> Shape)> _wgTurns = new();

    /// <summary>The first free spot for an item, row by row from the bottom, trying each turn from the start angle on every square.</summary>
    private bool WGFindFreeSpot(
        Entity<StorageComponent> storage,
        Entity<ItemComponent> item,
        Box2i bounds,
        Angle startAngle,
        [NotNullWhen(true)] out ItemStorageLocation? found)
    {
        found = null;
        var width = bounds.Right - bounds.Left + 1;
        var height = bounds.Top - bounds.Bottom + 1;
        WGMarkFree(storage, item.Owner, bounds, width, height);

        _wgTurns.Clear();
        for (var angle = startAngle; angle <= Angle.FromDegrees(360 - startAngle); angle += Math.PI / 2f)
        {
            var turn = new ItemStorageLocation(angle, Vector2i.Zero);
            _wgTurns.Add((turn, ItemSystem.GetAdjustedItemShape((item.Owner, item.Comp), turn)));
        }

        for (var y = bounds.Bottom; y <= bounds.Top; y++)
        {
            for (var x = bounds.Left; x <= bounds.Right; x++)
            {
                foreach (var (turn, shape) in _wgTurns)
                {
                    if (!WGFits(shape, x - bounds.Left, y - bounds.Bottom, width, height))
                        continue;

                    found = new ItemStorageLocation(turn.Rotation, new Vector2i(x, y));
                    return true;
                }
            }
        }

        return false;
    }

    private void WGMarkFree(Entity<StorageComponent> storage, EntityUid item, Box2i bounds, int width, int height)
    {
        var size = width * height;
        if (_wgFree.Length < size)
            _wgFree = new bool[size];

        for (var i = 0; i < size; i++)
        {
            _wgFree[i] = false;
        }

        foreach (var box in storage.Comp.Grid)
        {
            WGMark(box, bounds, width, true);
        }

        foreach (var (stored, location) in storage.Comp.StoredItems)
        {
            if (stored == item || !_itemQuery.TryGetComponent(stored, out var storedItem))
                continue;

            foreach (var box in ItemSystem.GetAdjustedItemShape((stored, storedItem), location))
            {
                WGMark(box, bounds, width, false);
            }
        }
    }

    /// <summary>Marks the squares of a box that lie in the grid's bounds.</summary>
    private void WGMark(Box2i box, Box2i bounds, int width, bool free)
    {
        var top = Math.Min(box.Top, bounds.Top);
        var right = Math.Min(box.Right, bounds.Right);
        for (var y = Math.Max(box.Bottom, bounds.Bottom); y <= top; y++)
        {
            for (var x = Math.Max(box.Left, bounds.Left); x <= right; x++)
            {
                _wgFree[(y - bounds.Bottom) * width + x - bounds.Left] = free;
            }
        }
    }

    /// <summary>Whether a shape moved by an offset, counted from the bounds' corner, covers only free squares.</summary>
    private bool WGFits(IReadOnlyList<Box2i> shape, int offsetX, int offsetY, int width, int height)
    {
        for (var i = 0; i < shape.Count; i++)
        {
            var box = shape[i];
            var left = box.Left + offsetX;
            var right = box.Right + offsetX;
            var bottom = box.Bottom + offsetY;
            var top = box.Top + offsetY;
            if (left > right || bottom > top)
                continue;

            if (left < 0 || bottom < 0 || right >= width || top >= height)
                return false;

            for (var y = bottom; y <= top; y++)
            {
                for (var x = left; x <= right; x++)
                {
                    if (!_wgFree[y * width + x])
                        return false;
                }
            }
        }

        return true;
    }
}
