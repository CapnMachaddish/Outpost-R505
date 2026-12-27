using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Reflection;
using Content.Client.Harness.Protocol;
using Content.Client.UserInterface;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Localization;
using Robust.Shared.Maths;
using Robust.Shared.Utility;

namespace Content.Client.Harness;

/// <summary>Copies the visible UI into nodes an agent can read and pick from.</summary>
public sealed partial class HarnessUi
{
    // Enough of a chat log or a long document to recognise it.
    private const int PanelEntries = 30;

    private static readonly FieldInfo? TabBoxes =
        typeof(TabContainer).GetField("_tabBoxes", BindingFlags.Instance | BindingFlags.NonPublic);

    // Weak, so a number never keeps a closed window alive.
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<Control, string> _ids = new();
    private int _lastId;

    [Dependency] private IUserInterfaceManager _ui = default!;

    public HarnessUi()
    {
        IoCManager.InjectDependencies(this);
    }

    /// <summary>The visible controls of every window root.</summary>
    public List<UiNode> Snapshot()
    {
        var roots = new List<UiNode>();
        var index = 0;
        foreach (var root in _ui.AllRoots)
        {
            if (root.Visible)
                roots.Add(Copy(root, $"{index}", root.PixelSizeBox, false));

            index++;
        }

        return roots;
    }

    private UiNode Copy(Control control, string path, UIBox2i clip, bool inButton)
    {
        var rect = control.GlobalPixelRect;
        var seen = clip.Intersection(rect);
        var unseen = seen is not { Width: > 0, Height: > 0 };
        var disabled = control is BaseButton { Disabled: true } or LineEdit { Editable: false } or TextEdit { Editable: false };
        var text = TextOf(control);
        var node = new UiNode
        {
            Id = _ids.GetValue(control, _ => $"{++_lastId}"),
            Path = path,
            Type = TypeName(control.GetType()),
            Types = TypeNames(control.GetType()),
            Name = control.Name,
            Text = text,
            Rect = ToArray(rect),
            Disabled = disabled,
            Flags = FlagsOf(control, disabled, unseen),
            OutOfView = unseen,
            Listed = rect is { Width: > 0, Height: > 0 }
                     && !(inButton && control is not (BaseButton or LineEdit))
                     && (control is BaseButton or LineEdit or TextEdit or BaseWindow or Popup or Slider or ProgressBar
                         || !string.IsNullOrWhiteSpace(text)
                         || !string.IsNullOrEmpty(control.ToolTip)),
            Folded = inButton && control is not (BaseButton or LineEdit),
            Source = control,
        };

        AddParts(control, node, seen ?? default);

        var inner = control.RectClipContent ? seen ?? default : clip;
        for (var i = 0; i < control.ChildCount; i++)
        {
            var child = control.GetChild(i);
            if (child.Visible)
                node.Children.Add(Copy(child, $"{path}.{i}", inner, inButton || control is BaseButton));
        }

        return node;
    }

    // The tabs of a tab container and the rows of a list are drawn, not controls, so they get nodes of their own.
    private static void AddParts(Control control, UiNode node, UIBox2i clip)
    {
        var origin = control.GlobalPixelPosition;
        switch (control)
        {
            case TabContainer { TabsVisible: true } tabs when TabBoxes?.GetValue(tabs) is IEnumerable boxes:
                foreach (var box in boxes)
                {
                    var type = box.GetType();
                    var bounds = (UIBox2) type.GetProperty("Bounding")!.GetValue(box)!;
                    var index = (int) type.GetProperty("Index")!.GetValue(box)!;
                    AddPart(node, "Tab", $"t{index}", (string) type.GetProperty("Title")!.GetValue(box)!, bounds, false,
                        index == tabs.CurrentTab, control);
                }

                break;
            case ItemList list:
                for (var i = 0; i < list.Count; i++)
                {
                    var item = list[i];
                    AddPart(node, "Item", $"i{i}", item.Text ?? "", item.Region ?? default, item.Disabled || !item.Selectable,
                        item.Selected, control);
                }

                break;
        }

        void AddPart(UiNode parent, string type, string id, string text, UIBox2 bounds, bool disabled, bool selected, Control source)
        {
            var rect = UIBox2i.FromDimensions(origin + (Vector2i) bounds.TopLeft, (Vector2i) bounds.Size);
            var unseen = clip.Intersection(rect) is not { Width: > 0, Height: > 0 };
            var flags = new List<string>();
            if (selected)
                flags.Add("selected");
            if (disabled)
                flags.Add("disabled");
            if (unseen)
                flags.Add("out of view");

            parent.Children.Add(new UiNode
            {
                Id = $"{parent.Id}.{id}",
                Path = $"{parent.Path}.{id}",
                Type = type,
                Types = [type],
                Text = text,
                Rect = ToArray(rect),
                Disabled = disabled,
                Flags = flags.Count > 0 ? string.Join(", ", flags) : null,
                OutOfView = unseen,
                Listed = true,
                Source = source,
            });
        }
    }

    private static int[] ToArray(UIBox2i box) => [box.Left, box.Top, box.Width, box.Height];

    private static string? FlagsOf(Control control, bool disabled, bool unseen)
    {
        var flags = new List<string>();
        if (disabled)
            flags.Add("disabled");
        if (control is BaseButton { Pressed: true })
            flags.Add("pressed");
        if (control is Robust.Client.UserInterface.Controls.Range range)
            flags.Add(FormattableString.Invariant($"{range.Value} of {range.MinValue} to {range.MaxValue}"));
        if (control.HasKeyboardFocus())
            flags.Add("focused");
        if (unseen)
            flags.Add("out of view");

        return flags.Count > 0 ? string.Join(", ", flags) : null;
    }

    /// <summary>What a control says, as plain text.</summary>
    public static string? TextOf(Control control)
    {
        switch (control)
        {
            case Label label:
                return label.Text;
            case RichTextLabel rich:
                return rich.GetFormattedMessage()?.ToString();
            case LineEdit { Text.Length: 0, PlaceHolder.Length: > 0 } empty:
                return $"({empty.PlaceHolder})";
            case LineEdit line:
                return line.Text;
            case TextEdit { TextLength: 0, Placeholder: { } placeholder }:
                return $"({Rope.Collapse(placeholder)})";
            case TextEdit edit:
                return Rope.Collapse(edit.TextRope);
            case OutputPanel panel:
                var first = Math.Max(0, panel.EntryCount - PanelEntries);
                return string.Join("\n", Enumerable.Range(first, panel.EntryCount - first).Select(i => panel.GetMessage(i).ToString()));
            case BaseWindow window:
                return Title(window);
            case BaseButton button:
                var parts = new List<string>();
                Gather(button, parts);
                return parts.Count > 0 ? string.Join(" ", parts) : button.ToolTip;
            case IEntityControl { UiEntity: { } held } when IoCManager.Resolve<IEntityManager>().TryGetComponent(held, out MetaDataComponent? meta):
                return meta.EntityName;
            default:
                return string.IsNullOrEmpty(control.ToolTip) ? null : control.ToolTip;
        }
    }

    /// <summary>A window's title, when its class has one.</summary>
    public static string? Title(BaseWindow window)
    {
        return window.GetType().GetProperties().FirstOrDefault(p => p.Name == "Title" && p.PropertyType == typeof(string))
            ?.GetValue(window) as string;
    }

    private static void Gather(Control control, List<string> parts)
    {
        foreach (var child in control.Children)
        {
            if (!child.Visible)
                continue;

            if (child is Label or RichTextLabel && TextOf(child) is { } text && !string.IsNullOrWhiteSpace(text))
                parts.Add(text.Trim());

            Gather(child, parts);
        }
    }

    private static string TypeName(Type type)
    {
        var tick = type.Name.IndexOf('`');
        return tick < 0 ? type.Name : type.Name[..tick];
    }

    private static List<string> TypeNames(Type? type)
    {
        var names = new List<string>();
        for (; type != null && type != typeof(object); type = type.BaseType)
        {
            names.Add(TypeName(type));
        }

        return names;
    }

    /// <summary>Scrolls a control into view. Says whether anything moved.</summary>
    public static bool ScrollTo(UiNode node)
    {
        var moved = false;
        var control = (Control) node.Source!;
        var middle = new Vector2(node.Rect[0] + node.Rect[2] / 2f, node.Rect[1] + node.Rect[3] / 2f) / control.UIScale;
        for (var parent = control.Parent; parent != null; parent = parent.Parent)
        {
            if (parent is not ScrollContainer scroll)
                continue;

            var box = scroll.GlobalRect;
            var half = Vector2.Min(box.Size / 2, new Vector2(node.Rect[2], node.Rect[3]) / 2 / control.UIScale);
            if (middle.X - half.X >= box.Left - 1 && middle.X + half.X <= box.Right + 1
                && middle.Y - half.Y >= box.Top - 1 && middle.Y + half.Y <= box.Bottom + 1)
                continue;

            var before = scroll.GetScrollValue();
            scroll.SetScrollValue(before + middle - box.Center);
            var change = scroll.GetScrollValue() - before;
            middle -= change;
            moved |= change.LengthSquared() > 0.01f;
        }

        return moved;
    }

    /// <summary>A point of a control that a click would reach.</summary>
    public static Vector2 ClickPoint(UiNode node, HarnessInput input, Vector2i screen)
    {
        var control = (Control) node.Source!;
        if (control.Root is WindowRoot { Window: { } window } && window != IoCManager.Resolve<IClyde>().MainWindow)
            throw new HarnessException($"{node.Describe()} is in a window of its own, and the harness clicks in the main one");

        var part = node.Type is "Tab" or "Item";
        Control? blocker = null;
        var inside = false;

        // The middle first, then a grid over the rest: a badge or a covering window may hide the middle.
        foreach (var (x, y) in Spots())
        {
            var point = new Vector2(node.Rect[0] + node.Rect[2] * x, node.Rect[1] + node.Rect[3] * y);
            if (point.X < 0 || point.Y < 0 || point.X >= screen.X || point.Y >= screen.Y)
                continue;

            inside = true;
            var hit = input.ControlAt(point);
            if (hit == null)
                continue;

            if (hit == control || !part && IsWithin(hit, control))
                return point;

            // Text and pictures let a click through to whatever holds them.
            if (control.MouseFilter == Control.MouseFilterMode.Ignore && IsWithin(control, hit) && hit is not UIRoot)
                return point;

            blocker ??= hit;
        }

        if (!inside || node.Rect[2] <= 0 || node.Rect[3] <= 0)
            throw new HarnessException($"{node.Describe()} is outside the window or has no size");

        throw new HarnessException(blocker == null
            ? $"{node.Describe()} can't be clicked: nothing there takes the mouse"
            : $"{node.Describe()} is covered by {TypeName(blocker.GetType())}{(blocker.Name == null ? "" : $" #{blocker.Name}")}");
    }

    /// <summary>A point inside a control the agent chose, as x,y in pixels from its top left corner.</summary>
    public static Vector2 ClickPointAt(UiNode node, string at, HarnessInput input)
    {
        if (!CommandLine.TryParsePair(at, out var x, out var y))
            throw new HarnessException($"--at '{at}' is not x,y");

        if (x < 0 || y < 0 || x >= node.Rect[2] || y >= node.Rect[3])
            throw new HarnessException($"--at {at} is outside {node.Describe()}, which is {node.Rect[2]} by {node.Rect[3]} pixels");

        var point = new Vector2(node.Rect[0] + x, node.Rect[1] + y);
        var control = (Control) node.Source!;
        if (input.ControlAt(point) is { } hit && !IsWithin(hit, control) && !IsWithin(control, hit))
            throw new HarnessException($"{at} in {node.Describe()} is covered by {TypeName(hit.GetType())}");

        return point;
    }

    /// <summary>Whether something drawn over a control hides all of it, such as a window in front.</summary>
    public static bool IsCovered(UiNode node, HarnessInput input, Vector2i screen)
    {
        var control = (Control) node.Source!;
        foreach (var (x, y) in Spots())
        {
            var point = new Vector2(node.Rect[0] + node.Rect[2] * x, node.Rect[1] + node.Rect[3] * y);
            if (point.X < 0 || point.Y < 0 || point.X >= screen.X || point.Y >= screen.Y)
                continue;

            if (input.ControlAt(point) is not { } hit || IsWithin(hit, control) || IsWithin(control, hit) || !IsAbove(hit, control))
                return false;
        }

        return true;
    }

    // Of two controls in one window, the one later in the tree is drawn over the other.
    private static bool IsAbove(Control upper, Control lower)
    {
        var holders = new Dictionary<Control, Control>();
        for (var c = lower; c.Parent != null; c = c.Parent)
        {
            holders[c.Parent] = c;
        }

        for (var c = upper; c.Parent != null; c = c.Parent)
        {
            if (holders.TryGetValue(c.Parent, out var other))
                return c.GetPositionInParent() > other.GetPositionInParent();
        }

        return false;
    }

    private static IEnumerable<(float, float)> Spots()
    {
        yield return (0.5f, 0.5f);
        float[] steps = [0.5f, 0.25f, 0.75f, 0.1f, 0.9f];
        foreach (var y in steps)
        {
            foreach (var x in steps)
            {
                yield return (x, y);
            }
        }
    }

    private static bool IsWithin(Control? control, Control holder)
    {
        for (; control != null; control = control.Parent)
        {
            if (control == holder)
                return true;
        }

        return false;
    }
}
