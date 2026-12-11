using Content.Shared.MedicalScanner;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Utility;

namespace Content.Client._WG.MeridianTraits.Hemophage;

/// <summary>The health analyzer's hemophage line: the tumor in place of a heart, and the blood held in reserve.</summary>
public sealed class WGHemophageScanRow : BoxContainer
{
    /// <summary>The width the analyzer window caps its wrapped lines at.</summary>
    private const float WrapWidth = 300;

    private readonly RichTextLabel _line;
    private int? _shown;

    public WGHemophageScanRow()
    {
        Orientation = LayoutOrientation.Vertical;
        Visible = false;

        _line = new RichTextLabel { MaxWidth = WrapWidth };
        AddChild(_line);
    }

    /// <summary>Shows the scan's reserve for a hemophage and hides the row for anyone else.</summary>
    public void Populate(HealthAnalyzerScannedUserMessage msg)
    {
        if (msg.HemophageReserve is not { } reserve)
        {
            _shown = null;
            Visible = false;
            return;
        }

        Visible = true;
        var units = (int) MathF.Round(reserve);
        if (_shown == units)
            return;

        _shown = units;
        _line.SetMessage(FormattedMessage.FromUnformatted(Loc.GetString("wg-hemophage-scan", ("reserve", units))));
    }
}
