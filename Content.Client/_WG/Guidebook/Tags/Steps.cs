using System.Diagnostics.CodeAnalysis;
using Content.Client.Guidebook.Richtext;
using JetBrains.Annotations;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.Guidebook.Tags;

/// <summary><c>&lt;Steps&gt;...&lt;/Steps&gt;</c>: numbers its direct children 1, 2, 3 down the left.</summary>
[UsedImplicitly]
public sealed class Steps : GridContainer, IDocumentTag
{
    private int _count;

    public bool TryParseTag(Dictionary<string, string> args, [NotNullWhen(true)] out Control? control)
    {
        Columns = 2;
        HorizontalExpand = true;
        HSeparationOverride = 6;
        Margin = new Thickness(0, 2, 0, 8);
        control = this;
        return true;
    }

    protected override void ChildAdded(Control newChild)
    {
        base.ChildAdded(newChild);
        if (newChild is StepNumber)
            return;

        _count++;
        var number = new StepNumber(Loc.GetString("wg-guidebook-step-number", ("number", _count)));
        AddChild(number);
        number.SetPositionInParent(newChild.GetPositionInParent());
    }

    /// <summary>The number beside one step.</summary>
    private sealed class StepNumber : Label
    {
        public StepNumber(string text)
        {
            Text = text;
            VerticalAlignment = VAlignment.Top;
            HorizontalAlignment = HAlignment.Right;
            StyleClasses.Add("LabelKeyText");
            MinWidth = 22;
        }
    }
}
