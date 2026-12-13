using Content.Client._WG.CustomMarkings.UI;
using Content.Client._WG.Stylesheets;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.CharacterStudio.UI;

/// <summary>Offers the work that was open when the studio last went away without being closed.</summary>
public sealed class StudioRecoverWindow : CustomMarkingWindow
{
    /// <summary>Open the work again.</summary>
    public event Action? OnRecover;

    /// <summary>Throw it away.</summary>
    public event Action? OnDiscard;

    public StudioRecoverWindow(StudioDraft draft)
    {
        Title = Loc.GetString("wg-character-studio-recover-title");
        Resizable = false;

        var recover = new Button { Text = Loc.GetString("wg-character-studio-recover-open"), StyleClasses = { StyleWolfgate.StyleClassCreatorPrimary } };
        recover.OnPressed += _ =>
        {
            Close();
            OnRecover?.Invoke();
        };
        var discard = new Button { Text = Loc.GetString("wg-character-studio-recover-discard"), StyleClasses = { "Caution" } };
        discard.OnPressed += _ =>
        {
            Close();
            OnDiscard?.Invoke();
        };

        Contents.AddChild(new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 12,
            Margin = new Thickness(8),
            Children =
            {
                new Label
                {
                    Text = Loc.GetString("wg-character-studio-recover-text",
                        ("name", draft.Character), ("time", draft.Time.ToLocalTime().ToString("g"))),
                },
                new Label { Text = Loc.GetString("wg-character-studio-recover-note"), StyleClasses = { "LabelSubText" } },
                new BoxContainer
                {
                    Orientation = BoxContainer.LayoutOrientation.Horizontal,
                    SeparationOverride = 8,
                    HorizontalAlignment = HAlignment.Right,
                    Children = { discard, recover },
                },
            },
        });
    }
}
