using Robust.Client.UserInterface.Controls;

namespace Content.Client.Examine;

public sealed partial class ExamineSystem
{
    /// <summary>Discard the current card when its adult content is no longer allowed.</summary>
    public void DismissCard() => CloseTooltip();

    /// <summary>The open tooltip's rows, so the examine card can replace the client's own guess at once.</summary>
    public BoxContainer? TooltipBox => _examineTooltipOpen?.GetChild(0).GetChild(0) as BoxContainer;
}
