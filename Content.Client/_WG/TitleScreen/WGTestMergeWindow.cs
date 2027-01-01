using System.Numerics;
using Content.Shared._WG.TitleScreen;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Utility;

namespace Content.Client._WG.TitleScreen;

/// <summary>A test merged pull request's description, laid out from its Markdown, with a link out to GitHub.</summary>
public sealed class WGTestMergeWindow : DefaultWindow
{
    /// <summary>Only links here are opened.</summary>
    public const string LinkPrefix = "https://github.com/";

    public WGTestMergeWindow(WGTestMergeEntry pr)
    {
        Title = Loc.GetString("wg-title-screen-test-merge-title", ("number", pr.Number), ("title", pr.Title));
        SetSize = new Vector2(620, 540);
        MinSize = new Vector2(360, 240);

        var column = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, SeparationOverride = 8 };

        if (!string.IsNullOrWhiteSpace(pr.Author))
        {
            column.AddChild(new Label
            {
                Text = Loc.GetString("wg-title-screen-test-merge-author", ("author", pr.Author)),
                StyleClasses = { "LabelSubText" },
            });
        }

        var body = new RichTextLabel { HorizontalExpand = true, Margin = new Thickness(0, 0, 8, 0) };
        var markup = string.IsNullOrWhiteSpace(pr.Body)
            ? FormattedMessage.EscapeText(Loc.GetString("wg-title-screen-test-merge-no-description"))
            : WGMarkdown.ToMarkup(pr.Body);
        body.SetMessage(FormattedMessage.FromMarkupPermissive(markup), tagsAllowed: null);

        column.AddChild(new ScrollContainer
        {
            VerticalExpand = true,
            HScrollEnabled = false,
            ReserveScrollbarSpace = true,
            Children = { body },
        });

        if (pr.Url.StartsWith(LinkPrefix, StringComparison.Ordinal))
        {
            var open = new Button
            {
                Text = Loc.GetString("wg-title-screen-test-merge-open"),
                HorizontalAlignment = HAlignment.Right,
            };
            var url = pr.Url;
            open.OnPressed += _ => IoCManager.Resolve<IUriOpener>().OpenUri(url);
            column.AddChild(open);
        }

        Contents.AddChild(column);
    }
}
