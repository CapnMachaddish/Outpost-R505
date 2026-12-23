using System.Numerics;
using Content.Shared._WG.Companies;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.Companies;

/// <summary>
/// A company's ranks drawn as a tree under the owner, with a button for each. A rank stands in the column of the first rank
/// under it, so a line of ranks runs straight down and every further branch opens to the right.
/// </summary>
public sealed class WGCompanyRankTree : Control
{
    private const float NodeWidth = 150;
    private const float NodeHeight = 30;
    private const float GapX = 14;
    private const float GapY = 20;

    private static readonly Color LineColour = Color.Gray;

    private readonly List<Node> _nodes = new();

    /// <summary>A rank was clicked, by id; the owner's is the company id negated.</summary>
    public event Action<int>? Selected;

    /// <summary>A rank's button and place, with the index of the node it answers to, or -1 for the owner.</summary>
    private readonly record struct Node(Button Button, int Column, int Row, int Above);

    /// <summary>Rebuilds the tree for a company, with one rank selected.</summary>
    public void Show(WGCompanyDetail company, int? selected)
    {
        RemoveAllChildren();
        _nodes.Clear();
        var group = new ButtonGroup();
        Add(-company.Id, company.OwnerRank?.Title ?? Loc.GetString("wg-company-owner"), 0, 0, -1);
        AddUnder(null, 0, 0, 1);
        InvalidateMeasure();

        // Adds the ranks under one, starting in its own column; returns the first free column.
        int AddUnder(int? parent, int above, int column, int row)
        {
            foreach (var rank in company.Ranks)
            {
                if (rank.ParentId != parent)
                    continue;
                var index = Add(rank.Id, rank.Title, column, row, above);
                column = Math.Max(column + 1, AddUnder(rank.Id, index, column, row + 1));
            }
            return column;
        }

        int Add(int id, string title, int column, int row, int above)
        {
            var button = new Button
            {
                Text = title, ToolTip = title, ClipText = true, SetSize = new Vector2(NodeWidth, NodeHeight), Group = group,
            };
            button.Pressed = id == selected;
            button.OnPressed += _ => Selected?.Invoke(id);
            AddChild(button);
            _nodes.Add(new Node(button, column, row, above));
            return _nodes.Count - 1;
        }
    }

    protected override Vector2 MeasureOverride(Vector2 availableSize)
    {
        var size = Vector2.Zero;
        foreach (var node in _nodes)
        {
            node.Button.Measure(new Vector2(NodeWidth, NodeHeight));
            size = Vector2.Max(size, TopLeft(node) + new Vector2(NodeWidth, NodeHeight));
        }
        return size;
    }

    protected override Vector2 ArrangeOverride(Vector2 finalSize)
    {
        foreach (var node in _nodes)
            node.Button.Arrange(UIBox2.FromDimensions(TopLeft(node), new Vector2(NodeWidth, NodeHeight)));
        return finalSize;
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);
        foreach (var node in _nodes)
        {
            if (node.Above < 0)
                continue;
            var from = TopLeft(_nodes[node.Above]) + new Vector2(NodeWidth / 2, NodeHeight);
            var to = TopLeft(node) + new Vector2(NodeWidth / 2, 0);
            var bend = to.Y - GapY / 2;
            DrawBar(handle, from, new Vector2(from.X, bend));
            DrawBar(handle, new Vector2(from.X, bend), new Vector2(to.X, bend));
            DrawBar(handle, new Vector2(to.X, bend), to);
        }
    }

    /// <summary>Draws a straight line two units thick, from its top or left end.</summary>
    private void DrawBar(DrawingHandleScreen handle, Vector2 from, Vector2 to)
    {
        handle.DrawRect(new UIBox2((from - Vector2.One) * UIScale, (to + Vector2.One) * UIScale), LineColour);
    }

    private static Vector2 TopLeft(Node node) => new(node.Column * (NodeWidth + GapX), node.Row * (NodeHeight + GapY));
}
