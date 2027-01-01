using System.Numerics;
using Content.Client._WG.Announcements;
using Content.Client._WG.Shuttles.UI;
using Robust.Client.Graphics;

namespace Content.Client._Rat.Overwatch;

public sealed partial class OverwatchAnnouncementOverlay
{
    /// <summary>How far below the view's top the message starts, in screen pixels.</summary>
    private const float MessageTop = 200f;

    private List<string> _lines = new();

    /// <summary>The message as it was sent, before it was wrapped.</summary>
    private string _message = string.Empty;

    /// <summary>What showed of the game view when the message was last laid out.</summary>
    private UIBox2 _view;

    /// <summary>
    /// Wraps the message to what shows of the view and puts it and its title in the middle of that, for a new message and
    /// whenever the view changes.
    /// </summary>
    private void LayOut(in OverlayDrawArgs args)
    {
        var handle = args.ScreenHandle;
        var view = ShuttleFlightHudOverlay.VisibleBounds(args);
        var isNew = Position == Vector2.Zero;
        if (!isNew && view.Equals(_view))
            return;

        if (isNew)
            _message = Text ?? string.Empty;

        _view = view;
        var before = Text ?? string.Empty;
        _lines = WGScreenText.Wrap(_message, view.Width * WGScreenText.MaxWidthShare,
            line => handle.GetDimensions(_messageFont, line, 1f).X);
        // What is typed out is the lines end to end.
        Text = string.Concat(_lines);
        Index = WGScreenText.Typed(Index, before, Text);
        Position = new Vector2(view.Left, view.Top + MessageTop);

        var title = handle.GetDimensions(_titleFont, Title, 1f);
        TitlePosition = new Vector2(WGScreenText.Left(view, title.X), Position.Y - title.Y - 10);
    }

    /// <summary>Draws as much of the message as is typed out, each line centred by the width it has in full.</summary>
    private void DrawMessage(in OverlayDrawArgs args)
    {
        var handle = args.ScreenHandle;
        var shown = Index;
        var y = Position.Y;
        foreach (var line in _lines)
        {
            if (shown <= 0)
                break;

            var left = WGScreenText.Left(_view, handle.GetDimensions(_messageFont, line, 1f).X);
            handle.DrawString(_messageFont, new Vector2(left, y), line[..Math.Min(shown, line.Length)], TextColor);
            shown -= line.Length;
            y += _messageFont.GetLineHeight(1f);
        }
    }
}
