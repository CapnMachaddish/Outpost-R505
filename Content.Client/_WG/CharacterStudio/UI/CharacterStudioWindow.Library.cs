using System.Linq;
using Content.Client._WG.CustomMarkings.UI;
using Content.Client._WG.FontAwesome;
using Content.Client._WG.Stylesheets;
using Content.Client._WG.UserInterface.Controls;
using Content.Shared._WG.BodyRig;
using Content.Shared._WG.CustomMarkings;
using Content.Shared._WG.InnateOrgans;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Timer = Robust.Shared.Timing.Timer;

namespace Content.Client._WG.CharacterStudio.UI;

// The top bar: the player's saved bodies and markings in a menu, Find a Tool, and saving. The server takes one body every two
// seconds and one marking every second, so what is saved together goes to it one by one.
public sealed partial class CharacterStudioWindow
{
    /// <summary>The server's pause between saves of one kind, and a little for the way there.</summary>
    private static readonly TimeSpan BodyPause = TimeSpan.FromSeconds(2.1);

    private static readonly TimeSpan MarkingPause = TimeSpan.FromSeconds(1.1);

    /// <summary>How often a save the server found too soon is sent again.</summary>
    private const int MaxRetries = 3;

    /// <summary>A saved body or a saved marking, as the list has them.</summary>
    private readonly record struct LibraryItem(BodyRigEntry? Body, CustomMarkingEntry? Marking)
    {
        public int? Slot => Body != null ? Body.Slot : Marking?.Slot;

        public int Id => Body?.Id ?? Marking?.Id ?? 0;
    }

    private readonly List<LibraryItem> _items = new();

    private StudioMenu _libraryMenu = default!;
    private StudioMenu _saveMenu = default!;
    private OptionButton _library = default!;
    private Button _browseButton = default!;
    private Button _importButton = default!;
    private Button _loadButton = default!;
    private Button _sharedButton = default!;
    private WGWarnButton _deleteButton = default!;
    private Button _saveButton = default!;
    private Button _saveNewButton = default!;
    private Button _wearButton = default!;
    private CustomMarkingIconButton _undoButton = default!;
    private CustomMarkingIconButton _redoButton = default!;

    /// <summary>What is left to save: markings by key, or the body as null. Each stays until it is answered.</summary>
    private readonly Queue<int?> _queue = new();

    private bool _saving;
    private bool _wearAfter;

    /// <summary>Whether the character then has the organs picked here. They are in no library, so every Save but a copy does.</summary>
    private bool _organsAfter;

    private bool _closeAfter;
    private int _retries;

    /// <summary>What the saving going on says of the first thing refused.</summary>
    private string? _refused;

    private bool _bodyRefused;
    private int _bodyRequest = -1;
    private int _markingRequest = -1;
    private TimeSpan _nextBodySave;
    private TimeSpan _nextMarkingSave;

    /// <summary>The body as it was when Save was pressed, which is what is sent and what the answer is about.</summary>
    private (int Key, BodyRigData Body, int Entry, string? Hash, string Name, string SentName, bool Changed, List<string> Notes)? _sentBody;

    private StudioMarking? _sentMarking;

    /// <summary>The marking that is saved as a new one, beside the one it was opened from.</summary>
    private int? _freshMarking;

    /// <summary>What the character wears that has been saved as something else, from what it was.</summary>
    private readonly Dictionary<CustomMarking, CustomMarking> _swapped = new();

    /// <summary>The body the character wore that has been saved as something else.</summary>
    private (string Old, string New)? _swappedBody;

    private Control BuildTopBar()
    {
        _status = new StudioText(true) { HorizontalExpand = true, VerticalAlignment = VAlignment.Center };
        _openFolder = TextButton("wg-character-studio-open-folder", () => _res.UserData.OpenOsWindow(ExportFolder));
        _openFolder.Visible = false;
        _errorText = new StudioText { HorizontalExpand = true, Align = Label.AlignMode.Center };
        _errorButton = new Button { Visible = false, HorizontalExpand = true, StyleClasses = { "Caution" }, Children = { _errorText } };
        _errorButton.OnPressed += _ =>
        {
            if (_fault is { } task)
                GoTo(task);
        };
        _undoButton = Command("undo", "wg-custom-marking-editor-undo", Undo);
        _redoButton = Command("redo", "wg-custom-marking-editor-redo", Redo);
        return Row(
            BuildLibraryMenu(),
            _status,
            _openFolder,
            _errorButton,
            WGFontAwesome.Label("magnifying-glass"),
            BuildFind(),
            Mark("undo", Row(_undoButton, _redoButton)),
            BuildSave());
    }

    /// <summary>What the player saved, and what is done to it.</summary>
    private Control BuildLibraryMenu()
    {
        _libraryMenu = new StudioMenu(Loc.GetString("wg-studio-room-library")) { ToolTip = Loc.GetString("wg-studio-library-tooltip") };
        _library = new OptionButton { MinWidth = 300 };
        _library.OnItemSelected += args =>
        {
            _library.SelectId(args.Id);
            FollowDelete();
            FillTopBar();
        };
        _loadButton = Wide(ToolButton("library-open", LoadSelected, _libraryMenu));
        _sharedButton = Wide(new Button
        {
            Text = Loc.GetString("wg-studio-tool-library-all"),
            ToggleMode = true,
            StyleClasses = { StyleWolfgate.StyleClassCreatorToggle },
        });
        _sharedButton.OnToggled += args => SetScope(args.Pressed);
        _deleteButton = Wide(new WGWarnButton { Text = Loc.GetString("wg-studio-tool-library-delete"), Warning = Loc.GetString("wg-studio-library-delete-warning") });
        _deleteButton.OnConfirmed += _ => DeleteSelected();
        _browseButton = ToolButton("library-browse", OpenBrowser, _libraryMenu);
        foreach (var control in new Control[]
                 {
                     ToolRow("library-saved", _library, _libraryMenu),
                     Row(_loadButton, ToolRow("library-all", _sharedButton, _libraryMenu), ToolRow("library-delete", _deleteButton, _libraryMenu)),
                     _browseButton,
                     _importButton = ToolButton("import-body", ImportBody, _libraryMenu),
                 })
        {
            _libraryMenu.Items.AddChild(control);
        }

        return _libraryMenu;
    }

    /// <summary>The one button most people need, and a menu for copies in the library.</summary>
    private Control BuildSave()
    {
        _wearButton = ToolButton("wear", () => Save(true, false));
        _wearButton.AddStyleClass(StyleWolfgate.StyleClassCreatorPrimary);
        _saveMenu = new StudioMenu(string.Empty) { ToolTip = Loc.GetString("wg-studio-save-tooltip") };
        _saveButton = ToolButton("save", () => Save(false, false), _saveMenu);
        _saveNewButton = ToolButton("save-copy", SaveAsNew, _saveMenu);
        var rules = Text(Loc.GetString("wg-character-studio-rules"), true);
        rules.MaxWidth = 260;
        foreach (var control in new Control[] { _saveButton, _saveNewButton, rules })
        {
            _saveMenu.Items.AddChild(control);
        }

        var save = Row(_wearButton, _saveMenu);
        save.SeparationOverride = 2;
        return save;
    }

    /// <summary>The entry that Delete is about.</summary>
    private (int Id, bool Body)? _deletes;

    /// <summary>Takes back the first press of Delete once another entry is picked, as it was about the one before.</summary>
    private void FollowDelete()
    {
        (int, bool)? now = SelectedItem is { } item ? (item.Id, item.Body != null) : null;
        if (now == _deletes)
            return;

        _deletes = now;
        _deleteButton.Disarm();
    }

    private LibraryItem? SelectedItem =>
        _library.SelectedId < _items.Count ? _items[_library.SelectedId] : null;

    /// <summary>Lists the saved bodies and markings offered to the character.</summary>
    private void FillLibrary()
    {
        var selected = SelectedItem;
        _items.Clear();
        _library.Clear();
        if (BodiesEnabled)
        {
            foreach (var body in _bodies.Library ?? Array.Empty<BodyRigEntry>())
            {
                if (!body.Part && body.ListedFor(_slot))
                    _items.Add(new LibraryItem(body, null));
            }
        }

        foreach (var marking in _markings.Library ?? Array.Empty<CustomMarkingEntry>())
        {
            if (marking.OfferedTo(_slot))
                _items.Add(new LibraryItem(null, marking));
        }

        for (var i = 0; i < _items.Count; i++)
        {
            var name = _items[i].Body is { } body
                ? Loc.GetString("wg-character-studio-library-body", ("name", body.Name))
                : Loc.GetString("wg-character-studio-library-marking", ("name", _items[i].Marking!.Value.Name));
            _library.AddItem(name, i);
        }

        if (_items.Count == 0)
        {
            // An emptied list goes on showing the name of what was selected.
            _library.AddItem(string.Empty);
            _library.RemoveItem(0);
        }

        var at = selected is { } before
            ? _items.FindIndex(item => item.Id == before.Id && item.Body == null == (before.Body == null))
            : -1;
        if (at >= 0)
            _library.SelectId(at);

        FollowDelete();
    }

    private void FillTopBar()
    {
        var item = SelectedItem;
        var none = item == null ? Loc.GetString("wg-character-studio-reason-library") : null;
        _library.Disabled = item == null;
        Allow(_loadButton, Loc.GetString("wg-character-studio-load-tooltip"), none);
        _sharedButton.Pressed = item is { Slot: null };
        Allow(_sharedButton, Loc.GetString("wg-character-studio-shared-tooltip"),
            none ?? (item!.Value.Slot == null && _slot == null ? Loc.GetString("wg-custom-marking-reason-unsaved-character") : null));
        var busy = _saving ? Loc.GetString("wg-character-studio-saving") : null;
        Allow(_deleteButton, Loc.GetString("wg-character-studio-delete-tooltip"), none ?? busy);

        Allow(_browseButton, Loc.GetString("wg-character-studio-browse-tooltip"),
            BodiesEnabled ? null : Loc.GetString("wg-body-rig-error-disabled"));
        Allow(_importButton, Loc.GetString("wg-studio-tool-import-body-about"),
            BodiesEnabled ? null : Loc.GetString("wg-body-rig-error-disabled"));
        _undoButton.Disabled = !_doc.CanUndo;
        _redoButton.Disabled = !_doc.CanRedo;
        Allow(_saveButton, Loc.GetString("wg-character-studio-save-tooltip"), busy);
        Allow(_saveNewButton, Loc.GetString("wg-character-studio-save-new-tooltip"),
            busy ?? (PickedMarking == null && _doc.Body == null ? Loc.GetString("wg-character-studio-reason-save-new") : null));
        Allow(_wearButton, $"{Loc.GetString("wg-character-studio-wear-tooltip")}\n{Loc.GetString("wg-character-studio-rules")}",
            busy ?? (_released ? Loc.GetString("wg-character-studio-reason-released") : null));
    }

    private void OnLibraryUpdated()
    {
        MatchEntries();
        Changed(false);
    }

    /// <summary>Finds the library entries of what is open, and lets go of those that were deleted.</summary>
    private void MatchEntries()
    {
        if (_markings.Library is { } markings)
        {
            foreach (var marking in _doc.Markings)
            {
                if (marking.Entry is { } old && markings.All(e => e.Id != old.Id))
                    _doc.UpdateMarking(marking.Key, m => m with { Entry = null });

                if (marking.Entry != null || marking.Hash == null)
                    continue;

                foreach (var entry in markings)
                {
                    if (entry.Hash != marking.Hash || entry.Placement != marking.Placement || entry.Sides != marking.Sides || !entry.OfferedTo(_slot))
                        continue;

                    // One that was named here keeps that name.
                    _doc.UpdateMarking(marking.Key, m => m with { Entry = entry, Name = m.Name.Length > 0 ? m.Name : entry.Name });
                    break;
                }
            }
        }

        if (_bodies.Library is { } bodies && _doc.Body is { } body)
        {
            if (_doc.BodyEntry != 0 && bodies.All(e => e.Id != _doc.BodyEntry))
                _doc.BodyEntryGone();

            // The body the character wears may be one of these; it gets its saved name, unless it was renamed here. One
            // saved for another character is still the player's, and saving goes over it rather than making a copy.
            if (_doc.BodyEntry == 0 && _doc.BodyHash is { } hash
                && (bodies.FirstOrDefault(e => !e.Part && e.Hash == hash && e.OfferedTo(_slot))
                    ?? bodies.FirstOrDefault(e => !e.Part && e.Hash == hash)) is { } worn)
            {
                var renamed = _doc.BodyName != _doc.SourceName;
                _doc.BodySaved(_doc.BodyKey, body, worn.Id, worn.Hash, worn.Name);
                if (!renamed)
                    _doc.BodyName = worn.Name;
            }
        }

        FillLibrary();
    }

    private void LoadSelected()
    {
        if (SelectedItem is not { } item)
            return;

        if (item.Body is { } body)
        {
            LoadBody(body.Hash, body.Id, body.Name, true);
        }
        else if (item.Marking is { } marking)
        {
            if (ReadArt(marking.Hash) is { } art)
                OpenMarking(marking, art, marking.Name, step: true);
            else
                SetStatus(Loc.GetString("wg-custom-marking-reason-loading"), false);
        }
    }

    /// <summary>Opens a saved body, asking the server for it first if this client hasn't seen it.</summary>
    /// <param name="step">Whether it can be undone.</param>
    private void LoadBody(string hash, int entry, string name, bool step)
    {
        EndStroke();
        StopLoading();
        if (!_bodies.TryGetBody(hash, out var body))
        {
            _loading = (hash, entry, name, step);
            if (_bodies.IsMissing(hash))
            {
                OnBodyMissing(hash);
                return;
            }

            SetStatus(Loc.GetString("wg-character-studio-loading"), false);
            return;
        }

        if (name.Length == 0)
            name = Loc.GetString("wg-character-studio-body-default");

        SetStatus(string.Empty, false);
        if (!step)
        {
            _unread = null;
            _hidden.Clear();
            _doc.OpenBody(body.Clone(), entry, hash, name, false);
            ReadNotes(StudioNotes.KeyOf(hash), false);
            MatchEntries();
            return;
        }

        Replace(() =>
        {
            StopLoading();
            _hidden.Clear();
            _doc.OpenBody(body.Clone(), entry, hash, name);
            ReadNotes(StudioNotes.KeyOf(hash), false);
            MatchEntries();
            _pick = StudioPick.Body;
            AfterEdit();
        });
    }

    /// <summary>
    /// No longer waits for a body: something else was opened in its place. The one the character wears stays on it
    /// until another is put on.
    /// </summary>
    private void StopLoading()
    {
        if (_loading is { Step: false } worn)
            _unread = worn.Hash;

        _loading = null;
    }

    /// <summary>The server has no such body to show, or an admin blocked it.</summary>
    private void OnBodyMissing(string hash)
    {
        if (_loading is not { } loading || loading.Hash != hash)
            return;

        StopLoading();
        SetStatus(Loc.GetString("wg-body-rig-error-missing"), true);
        FillTopBar();
    }

    private void OnBodyLoaded(string hash)
    {
        if (_loading is not { } loading || loading.Hash != hash)
            return;

        LoadBody(loading.Hash, loading.Entry, loading.Name, loading.Step);
        if (!loading.Step)
            AfterEdit();
    }

    private void OnArtLoaded(string hash)
    {
        foreach (var marking in _doc.Markings)
        {
            if (marking.Hash != hash)
                continue;

            if (marking.Art == null && ReadArt(hash) is { } art)
            {
                _doc.UpdateMarking(marking.Key, m => m with { Art = art });
                if (_pick == StudioPick.Marking(marking.Key))
                    LoadSketch();
                else
                    CollectOthers();
            }

            Changed();
        }
    }

    private void SetScope(bool shared)
    {
        if (SelectedItem is not { } item)
            return;

        if (item.Body is { } body)
            _bodies.SetScope(body.Id, shared ? null : _slot);
        else if (item.Marking is { } marking)
            _markings.SetScope(marking.Id, shared ? null : _slot);
    }

    /// <summary>Deletes the saved body or marking picked. What is open of it stays open.</summary>
    private void DeleteSelected()
    {
        if (SelectedItem is not { } item)
            return;

        if (item.Body is { } body)
            _bodies.Delete(body.Id);
        else if (item.Marking is { } marking)
            _markings.Delete(marking.Id);
    }

    #region Saving

    /// <summary>Saves everything that changed, and puts it on the character. The organs always go on.</summary>
    /// <param name="wear">Whether the character then wears all that is open here, instead of only what it wore already.</param>
    /// <param name="close">Whether the window closes when all of it is saved.</param>
    public void Save(bool wear, bool close)
    {
        if (IsBusy())
            return;

        EndStroke();
        // A body that isn't sent again was accepted when it was saved, whatever the limits are now.
        var sendsBody = SendsBody;
        if (sendsBody && BodyRigRules.Validate(StudioDocument.Copy(_doc.Body!), _bodies.Limits) is { } error)
        {
            ShowFault(error);
            return;
        }

        wear &= !_released;
        // Without putting everything on, only what the character wears already has to fit: a drawing may have been moved
        // off an underwear slot, which is free.
        var willWear = _doc.Markings.Where(m => wear ? !IsEmpty(m) : !_released && m.Worn != null);
        if (!CustomMarkingRules.Fits(willWear.Select(m => m.Placement), MaxWorn))
        {
            SetStatus(Loc.GetString("wg-character-studio-error-worn", ("max", MaxWorn)), true);
            return;
        }

        // Unchanged art is kept by the server, but what it doesn't have can't be sent before it is here.
        var unsaved = _doc.Markings.Where(m => m.Unsaved && !IsEmpty(m)).ToList();
        if (unsaved.Find(m => m.Art == null && SendsArt(m)) is { } missing)
        {
            SetStatus(Loc.GetString("wg-character-studio-error-art", ("name", MarkingName(missing))), true);
            return;
        }

        // The server takes no empty drawing, which one erased again is.
        if (unsaved.Find(m => SendsArt(m) && m.Art is { } art && art.IsBlank() && !art.HasErase()) is { } blank)
        {
            Pick(StudioPick.Marking(blank.Key));
            SetStatus(Loc.GetString("wg-character-studio-error-blank", ("name", MarkingName(blank))), true);
            return;
        }

        _freshMarking = null;
        if (_doc.BodyUnsaved)
        {
            _sentBody = (_doc.BodyKey, _doc.Body!, _doc.BodyEntry, _doc.SourceHash, _doc.BodyName, _doc.BodyName, sendsBody, _doc.WriteNotes(false));
            _queue.Enqueue(null);
        }

        foreach (var marking in unsaved)
        {
            _queue.Enqueue(marking.Key);
        }

        StartSaving(wear, close, true);
    }

    /// <summary>
    /// Saves the layer worked on as a new item and goes on with that one; what it was opened from stays in the library
    /// as it is.
    /// </summary>
    public void SaveAsNew()
    {
        if (IsBusy())
            return;

        EndStroke();
        if (PickedMarking is { } marking)
        {
            if (marking.Art == null)
            {
                SetStatus(Loc.GetString("wg-character-studio-error-art", ("name", MarkingName(marking))), true);
                return;
            }

            _freshMarking = marking.Key;
            _queue.Enqueue(marking.Key);
        }
        else if (_doc.Body is { } body)
        {
            if (BodyRigRules.Validate(StudioDocument.Copy(body), _bodies.Limits) is { } error)
            {
                ShowFault(error);
                return;
            }

            var name = _doc.BodyName;
            if (_doc.BodyEntry != 0 && name == _doc.SourceName)
                name = Loc.GetString("wg-character-studio-part-copied", ("name", name));

            _sentBody = (_doc.BodyKey, body, 0, _doc.SourceHash, _doc.BodyName, name, true, _doc.WriteNotes(false));
            _queue.Enqueue(null);
        }
        else
        {
            return;
        }

        StartSaving(false, false, false);
    }

    /// <summary>Whether a save is under way, and says so when one is.</summary>
    private bool IsBusy()
    {
        if (!_saving && !_keeping)
            return false;

        SetStatus(Loc.GetString("wg-character-studio-saving"), false);
        return true;
    }

    /// <summary>Says why a body can't be saved, and goes to the part that has to change.</summary>
    private void ShowFault(string error)
    {
        UpdateErrors();
        if (_fault is { } task)
        {
            var text = TaskText(task);
            GoTo(task);
            SetStatus(text, true);
            return;
        }

        SetStatus(_bodies.ErrorText(error), true);
    }

    private void StartSaving(bool wear, bool close, bool organs)
    {
        _wearAfter = wear;
        _organsAfter = organs;
        _closeAfter = close;
        _retries = 0;
        _refused = null;
        _bodyRefused = false;
        _swapped.Clear();
        _swappedBody = null;
        _saving = true;
        SetStatus(Loc.GetString("wg-character-studio-saving"), false);
        FillTopBar();
        SaveNext();
    }

    private void SaveNext()
    {
        if (_queue.Count == 0)
        {
            FinishSaving();
            return;
        }

        var next = _queue.Peek();
        var wait = (next == null ? _nextBodySave : _nextMarkingSave) - _timing.RealTime;
        if (wait > TimeSpan.Zero)
        {
            Timer.Spawn(wait, SaveNext, _closed.Token);
            return;
        }

        if (next is { } key)
            SendMarking(key);
        else
            SendBody();
    }

    private void SendBody()
    {
        var sent = _sentBody!.Value;
        var name = BodyRigRules.CleanName(sent.SentName);
        if (name.Length == 0)
            name = Loc.GetString("wg-character-studio-body-default");

        _bodyRequest = _bodies.Save(sent.Entry, name, sent.Changed ? sent.Body : null, SaveSlot);
        _nextBodySave = _timing.RealTime + BodyPause;
    }

    /// <summary>Whether saving a marking takes its art: its entry has other art, or it has none.</summary>
    private static bool SendsArt(StudioMarking marking)
    {
        return marking.Entry == null || marking.Hash != marking.Entry.Value.Hash;
    }

    private void SendMarking(int key)
    {
        if (_doc.Marking(key) is not { } marking || marking.Art == null && SendsArt(marking))
        {
            _queue.Dequeue();
            SaveNext();
            return;
        }

        // Unchanged art isn't sent again: the server keeps what the entry has.
        _sentMarking = marking;
        var fresh = _freshMarking == key;
        var name = marking.Name;
        if (fresh && marking.Entry?.Name == name)
            name = Loc.GetString("wg-character-studio-part-copied", ("name", MarkingName(marking)));

        _markingRequest = _markings.Save(fresh ? 0 : marking.Entry?.Id ?? 0, CustomMarkingRules.CleanName(name), marking.Placement,
            fresh || SendsArt(marking) ? marking.Art : null, _released ? null : marking.Slot, marking.Sides);
        _nextMarkingSave = _timing.RealTime + MarkingPause;
    }

    private void OnBodySaved(BodyRigSaveResultEvent ev)
    {
        if (OnCopySaved(ev) || ev.Request != _bodyRequest || _sentBody is not { } sent)
            return;

        _bodyRequest = -1;
        if (ev.Entry is not { } saved)
        {
            OnRefused(_bodies.ErrorText(ev), ev.Error == "wg-body-rig-error-cooldown");
            return;
        }

        if (sent.Hash is { } before && before != saved.Hash)
            _swappedBody = (before, saved.Hash);

        // Another body may have been opened, or this one drawn on or renamed, since it was sent.
        if (_doc.BodySaved(sent.Key, sent.Body, saved.Id, saved.Hash, saved.Name))
        {
            if (_doc.BodyName == sent.Name)
                _doc.BodyName = saved.Name;
        }

        // What was sent has the answers it was sent with, unless it is still what is open.
        if (_doc.BodyHash == saved.Hash)
            KeepNotes(false);
        else
            WriteNotes(_cfg, StudioNotes.KeyOf(saved.Hash), sent.Notes);

        _queue.Dequeue();
        SaveNext();
    }

    private void OnMarkingSaved(CustomMarkingSaveResultEvent ev)
    {
        if (ev.Request != _markingRequest || _sentMarking is not { } sent)
            return;

        _markingRequest = -1;
        if (ev.Entry is not { } saved)
        {
            OnRefused(_bodies.ErrorText(ev.Error ?? "wg-custom-marking-error-failed"), ev.Error == "wg-custom-marking-error-cooldown");
            return;
        }

        if (sent.Art != null)
            _markings.Remember(saved.Hash, sent.Art);

        // The character may wear the entry's own art, put on in the creator since it was opened here.
        var worn = saved.ToWorn();
        CustomMarking? before = sent.Worn;
        if (before == null && _freshMarking != sent.Key && sent.Entry is { } entry)
            before = entry.ToWorn();

        if (before is { } old && old != worn)
            _swapped[old] = worn;

        // What was drawn on it since it was sent is still unsaved.
        _doc.UpdateMarking(sent.Key, marking => marking with
        {
            Entry = saved,
            Name = marking.Name == sent.Name ? saved.Name : marking.Name,
            Hash = ReferenceEquals(marking.Art, sent.Art) ? saved.Hash : marking.Hash,
            Worn = marking.Worn == null ? null : worn,
        });
        KeepNotes(true);
        _queue.Dequeue();
        SaveNext();
    }

    /// <summary>
    /// Sends what the server found too soon again, a few times over. Anything else refused is left out, and the rest is
    /// saved all the same.
    /// </summary>
    private void OnRefused(string text, bool tooSoon)
    {
        if (tooSoon && ++_retries <= MaxRetries)
        {
            SaveNext();
            return;
        }

        // Of several the first is named.
        if (_queue.Dequeue() is not { } key)
        {
            _bodyRefused = true;
            _refused ??= text;
        }
        else
        {
            _refused ??= _doc.Marking(key) is { } marking
                ? Loc.GetString("wg-character-studio-error-refused", ("name", MarkingName(marking)), ("error", text))
                : text;
        }

        _retries = 0;
        SaveNext();
    }

    private void FinishSaving()
    {
        _saving = false;
        if (_refused is { } refused)
        {
            // What was saved is worn, but not in place of a body that wasn't.
            PutOn(_wearAfter && !_bodyRefused);
            SetStatus(refused, true);
            Changed(false);
            KeepDraft();
            return;
        }

        var status = !PutOn(_wearAfter) || !_wearAfter ? "wg-character-studio-saved"
            : _loading != null ? "wg-character-studio-worn-loading"
            : "wg-character-studio-worn";
        SetStatus(Loc.GetString(status), false);
        Changed();
        KeepDraft();
        if (_closeAfter)
            Close();
    }

    /// <summary>
    /// Has the character wear everything open here, or only swaps what it wears for what that was saved as.
    /// Markings put on elsewhere while the studio was open stay on. False when the creator is on another character.
    /// </summary>
    private bool PutOn(bool everything)
    {
        if (_released || _profile() is not { } character)
            return false;

        var worn = new List<CustomMarking>();
        if (everything)
        {
            foreach (var marking in _doc.Markings)
            {
                // One drawn on again while it was being saved, or refused, is worn as it was saved.
                if (IsEmpty(marking) || (marking.Hash ?? marking.Entry?.Hash ?? marking.Worn?.Hash) is not { } hash)
                    continue;

                var put = new CustomMarking(hash, marking.Placement, marking.Sides);
                if (!worn.Contains(put))
                    worn.Add(put);

                _opened.Add(put);
                _doc.UpdateMarking(marking.Key, m => m with { Worn = put });
            }
        }

        foreach (var marking in character.CustomMarkings)
        {
            var now = _swapped.TryGetValue(marking, out var swapped) ? swapped : marking;
            if (worn.Contains(now) || !CustomMarkingRules.HasRoom(worn, now.Placement, MaxWorn) || everything && _opened.Contains(marking))
                continue;

            worn.Add(now);
            if (_opened.Contains(marking))
                _opened.Add(now);
        }

        _swapped.Clear();
        if (!worn.SequenceEqual(character.CustomMarkings))
            OnWornChanged?.Invoke(worn);

        // Not for a body that was refused, which may have the parts they go in.
        if (_organsAfter && !_bodyRefused && !WGOrganPick.Same(_doc.Organs, character.InnateOrgans))
            OnOrgansChanged?.Invoke(_doc.Organs.ToList());

        // While a body is loading, what is open isn't what will be worn.
        if (BodiesEnabled && (_loading == null || !everything))
        {
            var body = character.BodyRig;
            if (!everything)
                body = _swappedBody is { } change && change.Old == body ? change.New : body;
            // A new body opened while the one before was being saved isn't there to be worn.
            else if (_doc.Body != null)
                body = _doc.SourceHash ?? body;
            else if (body != _unread)
                body = null;

            if (body != character.BodyRig)
                OnBodyChanged?.Invoke(body);
        }

        _swappedBody = null;
        ReadCharacter();
        return true;
    }

    #endregion
}
