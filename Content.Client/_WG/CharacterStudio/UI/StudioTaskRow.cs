using System.Numerics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.CharacterStudio.UI;

/// <summary>A task as a button that goes there, on as many lines as it takes, with what can be done about it beside it.</summary>
public sealed class StudioTaskRow : Control
{
    private const float Gap = 4;

    /// <summary>Goes to where the task is done.</summary>
    public readonly Button Go;

    public readonly Button? Answer;

    public readonly string Text;

    public StudioTaskRow(string text, Button? answer)
    {
        Text = text;
        var label = new RichTextLabel { HorizontalExpand = true };
        label.SetMessage(text);
        Go = new Button { Children = { label } };
        AddChild(Go);
        Answer = answer;
        if (answer == null)
            return;

        answer.VerticalAlignment = VAlignment.Center;
        AddChild(answer);
    }

    // Wrapping text takes all the width there is, so the answer is measured first.
    protected override Vector2 MeasureOverride(Vector2 availableSize)
    {
        var beside = Vector2.Zero;
        if (Answer != null)
        {
            Answer.Measure(availableSize);
            beside = Answer.DesiredSize + new Vector2(Gap, 0);
        }

        Go.Measure(new Vector2(MathF.Max(0, availableSize.X - beside.X), availableSize.Y));
        return new Vector2(Go.DesiredSize.X + beside.X, MathF.Max(Go.DesiredSize.Y, beside.Y));
    }

    protected override Vector2 ArrangeOverride(Vector2 finalSize)
    {
        var beside = Answer?.DesiredSize.X ?? 0;
        var room = MathF.Max(0, finalSize.X - beside - (Answer == null ? 0 : Gap));
        Go.Arrange(UIBox2.FromDimensions(Vector2.Zero, new Vector2(room, finalSize.Y)));
        Answer?.Arrange(UIBox2.FromDimensions(new Vector2(finalSize.X - beside, 0), new Vector2(beside, finalSize.Y)));
        return finalSize;
    }
}
