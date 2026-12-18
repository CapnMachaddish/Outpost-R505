using System.Numerics;
using Content.Client._WG.CharacterPreview;
using Content.Shared._WG.CharacterPreview;
using Robust.Client.Utility;
using Robust.Shared.Configuration;

namespace Content.Client.Lobby.UI;

public sealed partial class HumanoidProfileEditor
{
    /// <summary>Reserve the preview before wrapping tab content such as the custom body markings note.</summary>
    protected override Vector2 MeasureOverride(Vector2 availableSize)
    {
        var editor = GetChild(0);
        var preview = GetChild(1);
        preview.Measure(availableSize);
        var reserved = preview.DesiredSize.X + (SeparationOverride ?? 0);
        editor.Measure(new Vector2(Math.Max(0, availableSize.X - reserved), availableSize.Y));

        return new Vector2(editor.DesiredSize.X + reserved, Math.Max(editor.DesiredSize.Y, preview.DesiredSize.Y));
    }

    /// <summary>Hooks the preview frame's drag-to-turn and the floor tile button.</summary>
    private void InitializePreviewFrame()
    {
        var cfg = IoCManager.Resolve<IConfigurationManager>();

        // Dragging right turns the same way as the ▶ button.
        PreviewFrame.Turned += step =>
        {
            _previewRotation = step > 0 ? _previewRotation.TurnCcw() : _previewRotation.TurnCw();
            SetPreviewRotation(_previewRotation);
        };

        var background = cfg.GetCVar(CharacterPreviewCVars.Background);
        ApplyPreviewBackground(background);
        PreviewBackgroundButton.OnPressed += _ =>
        {
            var next = (cfg.GetCVar(CharacterPreviewCVars.Background) + 1) % (WGPreviewFrame.Backgrounds.Length + 1);
            cfg.SetCVar(CharacterPreviewCVars.Background, next);
            cfg.SaveToFile();
            ApplyPreviewBackground(next);
        };
    }

    private void ApplyPreviewBackground(int index)
    {
        PreviewFrame.SetBackground(index);
        PreviewBackgroundButton.Text = Loc.GetString("wg-preview-background",
            ("tile", Loc.GetString($"wg-preview-background-{Math.Clamp(index, 0, WGPreviewFrame.Backgrounds.Length)}")));
    }
}
