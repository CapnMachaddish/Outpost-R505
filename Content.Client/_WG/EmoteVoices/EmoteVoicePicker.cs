using Content.Shared._WG.EmoteVoices;
using Content.Shared.Chat.Prototypes;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;

namespace Content.Client._WG.EmoteVoices;

/// <summary>
/// Creator card with a dropdown and a play button for the message sound, the scream, the laugh and the extra emotes,
/// and a slider for the emote pitch.
/// </summary>
public sealed partial class EmoteVoicePicker : PanelContainer
{
    [Dependency] private IPrototypeManager _proto = default!;

    /// <summary>A voice was picked for an emote; null is the species default.</summary>
    public event Action<ProtoId<EmotePrototype>, ProtoId<EmoteVoicePrototype>?>? OnVoiceSelected;

    /// <summary>The play button was pressed for an emote.</summary>
    public event Action<ProtoId<EmotePrototype>>? OnPlayPressed;

    /// <summary>A message sound was picked; null is the species default.</summary>
    public event Action<ProtoId<MessageSoundPrototype>?>? OnMessageSoundSelected;

    /// <summary>The message sound's play button was pressed.</summary>
    public event Action? OnMessageSoundPlayPressed;

    /// <summary>The extra emotes changed.</summary>
    public event Action<List<ProtoId<EmoteVoicePrototype>>>? OnExtrasChanged;

    /// <summary>An extra emote's play button was pressed.</summary>
    public event Action<ProtoId<EmoteVoicePrototype>>? OnExtraPlayPressed;

    /// <summary>The emote pitch changed.</summary>
    public event Action<float>? OnPitchChanged;

    private readonly Dictionary<ProtoId<EmotePrototype>, (OptionButton Button, List<ProtoId<EmoteVoicePrototype>?> Voices)> _rows = new();

    private OptionButton _messageButton = default!;
    private readonly List<ProtoId<MessageSoundPrototype>?> _messageSounds = new() { null };

    // Item ids index into _extras; id 0 is none.
    private readonly List<EmoteVoicePrototype?> _extras = new() { null };
    private readonly List<OptionButton> _extraButtons = new();

    private Slider _pitch = default!;
    private Label _pitchValue = default!;

    public EmoteVoicePicker()
    {
        IoCManager.InjectDependencies(this);
        StyleClasses.Add("CreatorCard");
        HorizontalExpand = true;

        var box = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 6,
        };
        AddChild(box);

        box.AddChild(new Label
        {
            Text = Loc.GetString("emote-voice-heading"),
            StyleClasses = { "CreatorHeading" },
        });

        AddMessageRow(box);
        AddRow(box, EmoteVoiceRules.Scream, "emote-voice-scream");
        AddRow(box, EmoteVoiceRules.Laugh, "emote-voice-laugh");
        AddPitchRow(box);

        _extras.AddRange(EmoteVoiceRules.AllExtras(_proto));
        for (var i = 0; i < EmoteVoiceRules.MaxExtras; i++)
        {
            AddExtraRow(box);
        }
    }

    private void AddPitchRow(BoxContainer box)
    {
        var row = NewRow(Loc.GetString("emote-voice-pitch"));
        _pitch = new Slider
        {
            MinValue = EmoteVoiceRules.MinPitch,
            MaxValue = EmoteVoiceRules.MaxPitch,
            Value = EmoteVoiceRules.DefaultPitch,
            MinWidth = 220,
            ToolTip = Loc.GetString("emote-voice-pitch-tooltip"),
        };
        _pitchValue = new Label { MinWidth = 40, Align = Label.AlignMode.Right };
        _pitch.OnValueChanged += _ =>
        {
            ShowPitch();
            // Whole percents, so the middle of the slider is exactly the usual pitch.
            OnPitchChanged?.Invoke(MathF.Round(_pitch.Value, 2));
        };
        ShowPitch();
        row.AddChild(_pitch);
        row.AddChild(_pitchValue);
        box.AddChild(row);
    }

    private void ShowPitch()
    {
        _pitchValue.Text = Loc.GetString("ui-options-value-percent", ("value", _pitch.Value));
    }

    private void AddExtraRow(BoxContainer box)
    {
        var row = NewRow(Loc.GetString("emote-voice-extra", ("number", _extraButtons.Count + 1)));
        var button = new OptionButton { MinWidth = 220, ToolTip = Loc.GetString("emote-voice-extra-tooltip") };
        for (var i = 0; i < _extras.Count; i++)
        {
            button.AddItem(Loc.GetString(_extras[i]?.Name ?? "emote-voice-extra-none"), i);
        }

        button.OnItemSelected += args =>
        {
            button.SelectId(args.Id);
            SelectExtra(button, _extras[args.Id]);
        };
        row.AddChild(button);
        row.AddChild(NewPlayButton(() =>
        {
            if (_extras[button.SelectedId] is { } extra)
                OnExtraPlayPressed?.Invoke(extra.ID);
        }));

        _extraButtons.Add(button);
        box.AddChild(row);
    }

    /// <summary>An emote has one sound, so picking a second for it clears the row that had the first.</summary>
    private void SelectExtra(OptionButton changed, EmoteVoicePrototype? picked)
    {
        var extras = new List<ProtoId<EmoteVoicePrototype>>();
        foreach (var button in _extraButtons)
        {
            if (button != changed && picked != null && _extras[button.SelectedId]?.Emote == picked.Emote)
                button.SelectId(0);

            if (_extras[button.SelectedId] is { } extra)
                extras.Add(extra.ID);
        }

        OnExtrasChanged?.Invoke(extras);
        if (picked != null)
            OnExtraPlayPressed?.Invoke(picked.ID);
    }

    private void AddMessageRow(BoxContainer box)
    {
        var row = NewRow(Loc.GetString("message-sound-label"));

        // Item ids index into _messageSounds; id 0 is the species default.
        _messageButton = new OptionButton { MinWidth = 220 };
        _messageButton.AddItem(Loc.GetString("emote-voice-species-default"), 0);
        foreach (var sound in MessageSoundRules.All(_proto))
        {
            _messageButton.AddItem(Loc.GetString(sound.Name), _messageSounds.Count);
            _messageSounds.Add(sound.ID);
        }

        _messageButton.OnItemSelected += args =>
        {
            _messageButton.SelectId(args.Id);
            OnMessageSoundSelected?.Invoke(_messageSounds[args.Id]);
        };
        row.AddChild(_messageButton);
        row.AddChild(NewPlayButton(() => OnMessageSoundPlayPressed?.Invoke()));
        box.AddChild(row);
    }

    private static BoxContainer NewRow(string label)
    {
        var row = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            HorizontalExpand = true,
            SeparationOverride = 6,
        };

        row.AddChild(new Label
        {
            Text = label,
            VAlign = Label.VAlignMode.Center,
            StyleClasses = { "CreatorFieldLabel" },
        });
        row.AddChild(new Control { HorizontalExpand = true });
        return row;
    }

    private static Button NewPlayButton(Action onPressed)
    {
        var play = new Button
        {
            Text = Loc.GetString("emote-voice-play"),
            ToolTip = Loc.GetString("emote-voice-play-tooltip"),
        };
        play.OnPressed += _ => onPressed();
        return play;
    }

    private void AddRow(BoxContainer box, ProtoId<EmotePrototype> emote, LocId label)
    {
        var row = NewRow(Loc.GetString(label));

        // Item ids index into voices; id 0 is the species default.
        var voices = new List<ProtoId<EmoteVoicePrototype>?> { null };
        var button = new OptionButton { MinWidth = 220 };
        button.AddItem(Loc.GetString("emote-voice-species-default"), 0);
        foreach (var voice in EmoteVoiceRules.VoicesFor(emote, _proto))
        {
            button.AddItem(Loc.GetString(voice.Name), voices.Count);
            voices.Add(voice.ID);
        }

        button.OnItemSelected += args =>
        {
            button.SelectId(args.Id);
            OnVoiceSelected?.Invoke(emote, voices[args.Id]);
        };
        row.AddChild(button);
        row.AddChild(NewPlayButton(() => OnPlayPressed?.Invoke(emote)));

        box.AddChild(row);
        _rows[emote] = (button, voices);
    }

    /// <summary>Selects a profile's voice for an emote; null or an unknown voice shows the species default.</summary>
    public void SetVoice(ProtoId<EmotePrototype> emote, ProtoId<EmoteVoicePrototype>? voice)
    {
        if (!_rows.TryGetValue(emote, out var row))
            return;

        row.Button.SelectId(Math.Max(0, row.Voices.IndexOf(voice)));
    }

    /// <summary>Shows a profile's extra emotes and emote pitch.</summary>
    public void SetExtras(IReadOnlyList<ProtoId<EmoteVoicePrototype>> extras, float pitch)
    {
        for (var i = 0; i < _extraButtons.Count; i++)
        {
            var index = i < extras.Count ? _extras.FindIndex(e => e?.ID == extras[i].Id) : 0;
            _extraButtons[i].SelectId(Math.Max(0, index));
        }

        _pitch.SetValueWithoutEvent(pitch);
        ShowPitch();
    }

    /// <summary>Selects a profile's message sound; null or an unknown one shows the species default.</summary>
    public void SetMessageSound(ProtoId<MessageSoundPrototype>? sound)
    {
        _messageButton.SelectId(Math.Max(0, _messageSounds.IndexOf(sound)));
    }
}
