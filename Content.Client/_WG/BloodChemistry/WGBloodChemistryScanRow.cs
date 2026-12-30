using Content.Shared._WG.BloodChemistry;
using Content.Shared.MedicalScanner;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Client._WG.BloodChemistry;

/// <summary>
/// The health analyzer's blood chemistry readout: it fills the window's chemistry reading and, while blood is low,
/// shows what restores it and its natural route, in a short scrolling box so a long text leaves the damage list its room.
/// </summary>
public sealed class WGBloodChemistryScanRow : BoxContainer
{
    /// <summary>The blood level under which a scan counts as low; the bloodstream's own loss threshold.</summary>
    private const float LowBloodLevel = 0.9f;

    /// <summary>The width the analyzer window caps its wrapped alert lines at.</summary>
    private const float WrapWidth = 300;

    /// <summary>The height the treatment text takes before it scrolls, about four lines.</summary>
    private const float MaxTextHeight = 64;

    private readonly IPrototypeManager _proto = IoCManager.Resolve<IPrototypeManager>();
    private readonly RichTextLabel _restore;
    private readonly RichTextLabel _advice;

    private ProtoId<WGBloodChemistryPrototype>? _shown;
    private bool _shownLow;

    public WGBloodChemistryScanRow()
    {
        Orientation = LayoutOrientation.Vertical;
        Visible = false;

        _restore = new RichTextLabel { MaxWidth = WrapWidth, Visible = false };
        _advice = new RichTextLabel { MaxWidth = WrapWidth, Visible = false };
        AddChild(new ScrollContainer
        {
            HScrollEnabled = false,
            ReturnMeasure = true,
            MaxHeight = MaxTextHeight,
            Children =
            {
                new BoxContainer
                {
                    Orientation = LayoutOrientation.Vertical,
                    Children = { _restore, _advice },
                },
            },
        });
    }

    /// <summary>Whether a scan's blood is low enough to show its treatment, alive or dead.</summary>
    public static bool IsBloodLow(HealthAnalyzerScannedUserMessage msg)
    {
        return !float.IsNaN(msg.BloodLevel) && msg.BloodLevel < LowBloodLevel;
    }

    /// <summary>
    /// Names the scan's chemistry in the window's reading labels and, while blood is low, shows its treatment and
    /// natural route. A scan with no chemistry hides all of it.
    /// </summary>
    public void Populate(HealthAnalyzerScannedUserMessage msg, Label title, Label name)
    {
        var known = _proto.TryIndex(msg.BloodChemistry, out var chemistry);
        title.Visible = known;
        name.Visible = known;
        if (!known || chemistry == null)
        {
            _shown = null;
            Visible = false;
            return;
        }

        var bloodLow = IsBloodLow(msg);
        Visible = bloodLow;
        if (_shown == msg.BloodChemistry && _shownLow == bloodLow)
            return;

        _shown = msg.BloodChemistry;
        _shownLow = bloodLow;
        name.Text = Loc.GetString(chemistry.Name);

        var chemicals = bloodLow ? WGBloodChemistryText.Restoration(_proto, chemistry) : string.Empty;
        _restore.Visible = chemicals.Length > 0;
        if (_restore.Visible)
        {
            _restore.SetMessage(FormattedMessage.FromUnformatted(
                Loc.GetString("wg-blood-chemistry-scan-restore", ("chemicals", chemicals))));
        }

        _advice.Visible = bloodLow && chemistry.Advice != null;
        if (bloodLow && chemistry.Advice is { } advice)
        {
            _advice.SetMessage(FormattedMessage.FromUnformatted(
                Loc.GetString("wg-blood-chemistry-scan-advice", ("advice", Loc.GetString(advice)))));
        }
    }
}
