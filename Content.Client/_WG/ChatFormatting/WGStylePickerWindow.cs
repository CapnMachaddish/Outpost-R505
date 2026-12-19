using System.Numerics;
using Content.Client._WG.ChatFont;
using Content.Client.Stylesheets;
using Content.Shared._WG.ChatFormatting;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Configuration;
using Robust.Shared.Utility;

namespace Content.Client._WG.ChatFormatting;

/// <summary>
/// Picks a colour or a gradient for chat, with a sample and the player's saved palettes. Palettes are copied and pasted
/// as text, so players can trade them.
/// </summary>
public sealed partial class WGStylePickerWindow : DefaultWindow
{
    [Dependency] private IClipboardManager _clipboard = default!;
    [Dependency] private IConfigurationManager _cfg = default!;

    private readonly WGColorStops _stops;
    private readonly RichTextLabel _sample;
    private readonly BoxContainer _palettes;
    private readonly LineEdit _name;
    private readonly Label _status;
    private readonly bool _single;

    /// <summary>Raised with the colours when the player applies them.</summary>
    public event Action<int[]>? OnApplied;

    /// <summary>Raised when the player asks for the colour to come off.</summary>
    public event Action? OnRemoved;

    /// <summary>The colours shown, for tests.</summary>
    public WGColorStops Stops => _stops;

    public WGStylePickerWindow(string title, int min, int max)
    {
        IoCManager.InjectDependencies(this);

        _single = max == 1;
        Title = title;
        MinSize = new Vector2(440, 380);
        SetSize = new Vector2(460, 440);

        _stops = new WGColorStops(min, max);
        _stops.OnChanged += ShowSample;
        _sample = new RichTextLabel { HorizontalExpand = true, Margin = new Thickness(8, 6) };
        _palettes = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, SeparationOverride = 2 };
        _status = new Label { ClipText = true, StyleClasses = { StyleNano.StyleClassLabelSubText } };
        _name = new LineEdit
        {
            HorizontalExpand = true,
            PlaceHolder = Loc.GetString("wg-chat-style-palette-name"),
            IsValid = text => text.Length <= WGChatPalette.MaxNameLength,
        };
        _name.OnTextEntered += _ => Save();

        Contents.AddChild(new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 6,
            Children =
            {
                _stops,
                new PanelContainer { StyleClasses = { StyleNano.StyleClassChatPanel }, Children = { _sample } },
                new BoxContainer
                {
                    Orientation = BoxContainer.LayoutOrientation.Horizontal,
                    SeparationOverride = 4,
                    Children =
                    {
                        MakeButton("wg-chat-style-apply", () => OnApplied?.Invoke(_stops.Colors)),
                        MakeButton("wg-chat-style-remove", () => OnRemoved?.Invoke()),
                    },
                },
                new Label { Text = Loc.GetString("wg-chat-style-palettes") },
                new ScrollContainer
                {
                    HScrollEnabled = false,
                    VerticalExpand = true,
                    MinHeight = 80,
                    Children = { _palettes },
                },
                new BoxContainer
                {
                    Orientation = BoxContainer.LayoutOrientation.Horizontal,
                    SeparationOverride = 4,
                    Children =
                    {
                        _name,
                        MakeButton("wg-chat-style-palette-save", Save),
                        MakeButton("wg-chat-style-palette-paste", Paste),
                    },
                },
                _status,
            },
        });

        ShowSample();
        ShowPalettes();
    }

    /// <summary>Whether this picker is listening for palettes saved elsewhere.</summary>
    private bool _listening;

    protected override void Opened()
    {
        base.Opened();
        ShowPalettes();
        if (_listening)
            return;

        _listening = true;
        _cfg.OnValueChanged(WGChatStyleCVars.Palettes, OnPalettesChanged);
    }

    public override void Close()
    {
        base.Close();
        if (!_listening)
            return;

        _listening = false;
        _cfg.UnsubValueChanged(WGChatStyleCVars.Palettes, OnPalettesChanged);
    }

    /// <summary>Another picker saved or deleted a palette.</summary>
    private void OnPalettesChanged(string _)
    {
        ShowPalettes();
    }

    /// <summary>Starts the picker on these colours.</summary>
    public void SetColors(IReadOnlyList<int> colors)
    {
        _stops.SetColors(colors);
        ShowSample();
    }

    private static Button MakeButton(string key, Action pressed)
    {
        var button = new Button { Text = Loc.GetString(key) };
        var tooltip = $"{key}-tooltip";
        if (Loc.TryGetString(tooltip, out var text))
            button.ToolTip = text;

        button.OnPressed += _ => pressed();
        return button;
    }

    private void ShowSample()
    {
        var words = WGChatStyle.Underlay(new WGStyledText(Loc.GetString("wg-chat-style-sample")), _stops.Colors);
        _sample.SetMessage(FormattedMessage.FromMarkupOrThrow(WGChatEmphasis.Safe(words)), WGChatFontTags.Default);
    }

    private List<WGChatPalette> Saved()
    {
        return WGChatPalette.ReadAll(_cfg.GetCVar(WGChatStyleCVars.Palettes));
    }

    private void Keep(List<WGChatPalette> palettes, string status)
    {
        _cfg.SetCVar(WGChatStyleCVars.Palettes, WGChatPalette.WriteAll(palettes));
        _cfg.SaveToFile();
        _status.Text = status;
        ShowPalettes();
    }

    private void Save()
    {
        var name = WGChatPalette.CleanName(_name.Text);
        if (name.Length == 0)
        {
            _status.Text = Loc.GetString("wg-chat-style-palette-unnamed");
            return;
        }

        var palettes = Saved();
        if (!WGChatPalette.Put(palettes, new WGChatPalette(name, _stops.Colors)))
        {
            _status.Text = Loc.GetString("wg-chat-style-palette-full", ("max", WGChatPalette.MaxPalettes));
            return;
        }

        _name.Clear();
        Keep(palettes, Loc.GetString("wg-chat-style-palette-saved", ("name", name)));
    }

    private async void Paste()
    {
        // Read whole, so a palette already saved can be replaced even when the paste holds more than fit.
        var pasted = WGChatPalette.ReadAll(await _clipboard.GetText() ?? string.Empty, int.MaxValue);
        if (Disposed)
            return;

        if (pasted.Count == 0)
        {
            _status.Text = Loc.GetString("wg-chat-style-palette-none-pasted");
            return;
        }

        var palettes = Saved();
        var added = 0;
        foreach (var palette in pasted)
        {
            if (WGChatPalette.Put(palettes, palette))
                added++;
        }

        Keep(palettes, added < pasted.Count
            ? Loc.GetString("wg-chat-style-palette-full", ("max", WGChatPalette.MaxPalettes))
            : Loc.GetString("wg-chat-style-palette-pasted", ("count", added)));
    }

    private void ShowPalettes()
    {
        _palettes.RemoveAllChildren();
        var saved = Saved();
        if (saved.Count == 0)
        {
            _palettes.AddChild(new Label
            {
                Text = Loc.GetString("wg-chat-style-palettes-empty"),
                StyleClasses = { StyleNano.StyleClassLabelSubText },
            });
        }

        foreach (var palette in saved)
        {
            var row = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, SeparationOverride = 2 };
            row.AddChild(new Label { Text = palette.Name, ClipText = true, MinWidth = 110, SetWidth = 110 });
            foreach (var color in palette.Colors)
            {
                row.AddChild(WGColorStops.Chip(color, false, () => _stops.Choose(color)));
            }

            row.AddChild(new Control { HorizontalExpand = true });
            // A picker for one colour takes it from a palette's chips.
            if (!_single)
                row.AddChild(MakeButton("wg-chat-style-palette-use", () => SetColors(palette.Colors)));

            row.AddChild(MakeButton("wg-chat-style-palette-copy", () =>
            {
                _clipboard.SetText(palette.ToString());
                _status.Text = Loc.GetString("wg-chat-style-palette-copied", ("name", palette.Name));
            }));
            row.AddChild(MakeButton("wg-chat-style-palette-delete", () =>
            {
                var left = Saved();
                left.RemoveAll(p => p.Name == palette.Name);
                Keep(left, Loc.GetString("wg-chat-style-palette-deleted", ("name", palette.Name)));
            }));
            _palettes.AddChild(row);
        }
    }
}
