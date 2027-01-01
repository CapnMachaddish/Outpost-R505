using System.Linq;
using Content.Shared._WG.BodyRig;
using Content.Shared._WG.CustomMarkings;
using Content.Shared._WG.InnateOrgans;
using Content.Shared._WG.Underwear;

namespace Content.Client._WG.CharacterStudio;

/// <summary>A marking open in the studio. Never changed once made: an edit replaces it.</summary>
public sealed record StudioMarking
{
    /// <summary>Tells markings apart while the studio is open.</summary>
    public int Key { get; init; }

    /// <summary>The library entry it was opened from, or null for a new one and one the library doesn't hold.</summary>
    public CustomMarkingEntry? Entry { get; init; }

    /// <summary>What the character wears of it, or null when it isn't worn yet.</summary>
    public CustomMarking? Worn { get; init; }

    public string Name { get; init; } = string.Empty;

    public CustomMarkingPlacement Placement { get; init; }

    /// <summary>The facings placed elsewhere, as <see cref="CustomMarkingSides"/> has them.</summary>
    public int Sides { get; init; }

    /// <summary>Where it is drawn in a facing.</summary>
    public CustomMarkingPlacement PlacementAt(int facing) => CustomMarkingSides.At(Placement, Sides, facing);

    /// <summary>The drawing, or null while it isn't here yet. Shared between states, so never drawn on.</summary>
    public CustomMarkingArt? Art { get; init; }

    /// <summary>What the drawing is saved under, or null once it differs from that.</summary>
    public string? Hash { get; init; }

    /// <summary>The character slot a new one is offered to, or null for every character.</summary>
    public int? Slot { get; init; }

    /// <summary>Whether neither the library nor the character has it as it is here.</summary>
    public bool Unsaved => Hash == null
                           || (Entry is { } entry
                               ? entry.Name != Name || entry.Placement != Placement || entry.Sides != Sides || entry.Hash != Hash
                               : Worn is not { } worn || worn.Placement != Placement || worn.Sides != Sides);
}

/// <summary>
/// What is open in the character studio: the body, or none for the species' own, the markings, and the steps that
/// can be undone. A state's body and markings are shared with the steps, so every edit works on a copy; pixels are
/// only copied by the edits that change them.
/// </summary>
public sealed class StudioDocument
{
    private const int MaxSteps = 64;

    /// <summary>What a body was opened from: its library entry, or 0 for none, and what it is saved as.</summary>
    /// <param name="Key">Tells what was opened apart, whatever it is saved as since.</param>
    /// <param name="Made">The new body it started as, which nobody has worked on yet.</param>
    private sealed record Source(int Key, int Entry, string? Hash, BodyRigData? Body, string Name, BodyRigData? Made = null);

    /// <param name="Parts">A number for each part of the body, which it keeps whatever it is called and wherever it is in the list.</param>
    private readonly record struct State(
        BodyRigData? Body,
        string Name,
        Source Source,
        IReadOnlyList<StudioMarking> Markings,
        IReadOnlyList<WGOrganPick> Organs,
        IReadOnlyList<int> Parts);

    /// <summary>The owner of notes on the character, which stay whatever body is open.</summary>
    private const int Character = int.MinValue;

    private readonly List<State> _undo = new();
    private readonly List<State> _redo = new();
    private State _state = new(null, string.Empty, new Source(0, 0, null, null, string.Empty), Array.Empty<StudioMarking>(), Array.Empty<WGOrganPick>(), Array.Empty<int>());
    private int _lastKey;
    private int _lastSource;
    private int _lastPart;

    /// <summary>The guesses answered with On Purpose. No step: undoing an edit doesn't ask again.</summary>
    private readonly HashSet<StudioNote> _notes = new();

    /// <summary>Kept notes on markings that aren't open, as they were read.</summary>
    private readonly HashSet<string> _strayNotes = new();

    /// <summary>The run of edits that the last step is made of, or null when it is a single one.</summary>
    private int? _run;

    private int _lastRun;

    /// <summary>The custom body, or null for the species' own. Read only: change it through <see cref="EditBody"/>.</summary>
    public BodyRigData? Body => _state.Body;

    public IReadOnlyList<StudioMarking> Markings => _state.Markings;

    /// <summary>The organs picked for the character.</summary>
    public IReadOnlyList<WGOrganPick> Organs => _state.Organs;

    /// <param name="step">Whether it can be undone; what the character has already isn't.</param>
    public void SetOrgans(IReadOnlyList<WGOrganPick> organs, bool step = true)
    {
        if (step)
            Push();
        else
            EachStep(state => state with { Organs = organs });

        _state = _state with { Organs = organs };
    }

    /// <summary>Tells the body apart from others opened before and after it, through all edits of it.</summary>
    public int BodyKey => _state.Source.Key;

    /// <summary>The library entry of the body, or 0 for one not saved yet.</summary>
    public int BodyEntry => _state.Source.Entry;

    /// <summary>What the body is saved under, or null when it isn't saved as it is.</summary>
    public string? BodyHash => BodyChanged ? null : _state.Source.Hash;

    /// <summary>What the body was last saved under, whatever changed since; null for a new one.</summary>
    public string? SourceHash => _state.Source.Hash;

    /// <summary>What the body was called when it was opened or last saved.</summary>
    public string SourceName => _state.Source.Name;

    /// <summary>What the body is called. Renaming it is no step.</summary>
    public string BodyName
    {
        get => _state.Name;
        set
        {
            var key = BodyKey;
            _state = _state with { Name = value };
            EachStep(state => state.Source.Key == key ? state with { Name = value } : state);
        }
    }

    /// <summary>Whether the body isn't saved as it is, its name aside.</summary>
    public bool BodyChanged => Body != null && !ReferenceEquals(Body, _state.Source.Body);

    public bool BodyUnsaved => BodyChanged || Body != null && BodyName != _state.Source.Name;

    /// <summary>Whether the body holds work that isn't saved, rather than being as it was when it was opened or started.</summary>
    public bool BodyWorkedOn => BodyChanged && !ReferenceEquals(Body, _state.Source.Made);

    public bool CanUndo => _undo.Count > 0;

    public bool CanRedo => _redo.Count > 0;

    /// <summary>Opens a saved body in place of this one.</summary>
    /// <param name="entry">Its library entry, or 0 for one the library doesn't hold.</param>
    /// <param name="step">Whether it can be undone; what the character wears already isn't.</param>
    public void OpenBody(BodyRigData body, int entry, string hash, string name, bool step = true)
    {
        var source = new Source(++_lastSource, entry, hash, body, name);
        var parts = NumberParts(body);
        if (step)
            Push();
        else
            EachStep(Open);

        _state = Open(_state);

        State Open(State state)
        {
            return state with { Body = body, Name = name, Source = source, Parts = parts };
        }
    }

    /// <summary>Starts a new body in place of this one, as a step of its own. Null is the species' own.</summary>
    public void NewBody(BodyRigData? body, string name)
    {
        Push();
        _state = _state with { Body = body, Name = name, Source = new Source(++_lastSource, 0, null, null, string.Empty, body), Parts = NumberParts(body) };
    }

    /// <summary>
    /// A body was saved, or turned out to be one of the library's, in this and every step that has it. False when
    /// another is open by now.
    /// </summary>
    /// <param name="key">Its <see cref="BodyKey"/>.</param>
    public bool BodySaved(int key, BodyRigData body, int entry, string hash, string name)
    {
        var saved = new Source(key, entry, hash, body, name);
        EachStep(state => state.Source.Key == key ? state with { Source = saved } : state);
        _run = null;
        if (BodyKey != key)
            return false;

        _state = _state with { Source = saved };
        return true;
    }

    /// <summary>Opens what was kept of an earlier studio in place of all that is open, as a step of its own.</summary>
    /// <param name="savedName">What its library entry is called.</param>
    /// <param name="changed">Whether the body differs from what it was saved as.</param>
    public void Restore(BodyRigData? body, string name, string savedName, int entry, string? hash, bool changed, List<StudioMarking> markings)
    {
        Push();
        var keyed = markings.ConvertAll(marking => marking with { Key = ++_lastKey });
        var source = new Source(++_lastSource, entry, hash, changed || hash == null ? null : body, savedName);
        _state = new State(body, name, source, keyed, _state.Organs, NumberParts(body));
    }

    private void EachStep(Func<State, State> change)
    {
        foreach (var steps in new[] { _undo, _redo })
        {
            for (var i = 0; i < steps.Count; i++)
            {
                steps[i] = change(steps[i]);
            }
        }
    }

    /// <summary>The body's library entry was deleted, so saving it makes a new one.</summary>
    public void BodyEntryGone()
    {
        var gone = _state.Source with { Entry = 0 };
        _state = _state with { Source = gone };
        EachStep(state => state.Source.Key == gone.Key ? state with { Source = gone } : state);
    }

    /// <summary>Changes a copy of the body, as a step of its own.</summary>
    /// <param name="run">From <see cref="NewRun"/>: edits made one after another under it are one step, such as a slider dragged about.</param>
    public void EditBody(Action<BodyRigData> edit, int? run = null)
    {
        if (Body == null)
            return;

        var copy = Copy(Body);
        // An edit moves and drops these, but never swaps one for another.
        var before = copy.Parts.ToArray();
        edit(copy);
        StudioBody.PruneLoops(copy);
        var parts = FollowParts(before, copy);
        Push(run);
        _state = _state with { Body = copy, Parts = parts };
    }

    #region On purpose

    /// <summary>Whether the player said that what a task guesses at is meant to be so.</summary>
    public bool IsOnPurpose(StudioTask task)
    {
        return _notes.Contains(NoteOn(task));
    }

    public void SetOnPurpose(StudioTask task, bool on)
    {
        if (on)
            _notes.Add(NoteOn(task));
        else
            _notes.Remove(NoteOn(task));
    }

    private StudioNote NoteOn(StudioTask task)
    {
        var owner = task.OfCharacter ? Character : task.Part >= 0 && task.Part < _state.Parts.Count ? _state.Parts[task.Part] : OfBody;
        return new StudioNote(task.Loc, owner, task.Facing, task.Anchor, task.Marking ?? 0);
    }

    /// <summary>The owner of notes on the body as a whole.</summary>
    private int OfBody => -1 - BodyKey;

    /// <summary>
    /// The notes on the body open, with its parts by their place in the list, or those on the character, with its markings by
    /// what they are saved under. One on a marking that isn't saved as it is waits until it is.
    /// </summary>
    public List<string> WriteNotes(bool character)
    {
        var written = new List<string>();
        foreach (var note in _notes)
        {
            var part = -1;
            for (var i = 0; i < _state.Parts.Count; i++)
            {
                if (_state.Parts[i] == note.Owner)
                    part = i;
            }

            var about = part.ToString();
            if (note.Marking != 0)
            {
                if (Marking(note.Marking)?.Hash is not { } hash)
                    continue;

                about = $"{OfMarking}{StudioNotes.KeyOf(hash)}";
            }

            if (character ? note.Owner == Character : part >= 0 || note.Owner == OfBody)
                written.Add($"{note.About}|{about}|{note.Facing}|{(note.Anchor is { } anchor ? (int) anchor : -1)}");
        }

        if (character)
            written.AddRange(_strayNotes);

        written.Sort(StringComparer.Ordinal);
        return written;
    }

    /// <summary>Takes notes from <see cref="WriteNotes"/> for the body open now, or for the character. What makes no sense is left out.</summary>
    public void ReadNotes(List<string> notes, bool character)
    {
        foreach (var note in notes)
        {
            var fields = note.Split('|');
            if (character && fields.Length == 4 && fields[1].StartsWith(OfMarking, StringComparison.Ordinal))
            {
                _strayNotes.Add(note);
                continue;
            }

            if (fields.Length != 4 || !int.TryParse(fields[1], out var part) || !int.TryParse(fields[2], out var facing) || !int.TryParse(fields[3], out var anchor)
                || part >= _state.Parts.Count)
                continue;

            var owner = character ? Character : part < 0 ? OfBody : _state.Parts[part];
            _notes.Add(new StudioNote(fields[0], owner, facing, anchor < 0 ? null : (BodyRigAnchorSlot) anchor));
        }

        foreach (var marking in _state.Markings)
        {
            TakeNotes(marking);
        }
    }

    /// <summary>What the marking of a note starts with where a part has its place.</summary>
    private const string OfMarking = "m";

    /// <summary>Takes the kept notes on a marking, now that it is open.</summary>
    private void TakeNotes(StudioMarking marking)
    {
        if (marking.Hash is not { } hash)
            return;

        var key = $"{OfMarking}{StudioNotes.KeyOf(hash)}";
        foreach (var note in _strayNotes.ToArray())
        {
            var fields = note.Split('|');
            if (fields[1] != key || !int.TryParse(fields[2], out var facing) || !int.TryParse(fields[3], out var anchor))
                continue;

            _notes.Add(new StudioNote(fields[0], Character, facing, anchor < 0 ? null : (BodyRigAnchorSlot) anchor, marking.Key));
            _strayNotes.Remove(note);
        }
    }

    private IReadOnlyList<int> NumberParts(BodyRigData? body)
    {
        var parts = new int[body?.Parts.Count ?? 0];
        for (var i = 0; i < parts.Length; i++)
        {
            parts[i] = ++_lastPart;
        }

        return parts;
    }

    /// <summary>The numbers of a body's parts after an edit: those it had go with them wherever they are now, and new ones get new numbers.</summary>
    /// <param name="before">The parts of the copy that was edited, as they were in the list before.</param>
    private IReadOnlyList<int> FollowParts(BodyRigPart[] before, BodyRigData after)
    {
        var parts = new int[after.Parts.Count];
        for (var i = 0; i < parts.Length; i++)
        {
            var was = Array.FindIndex(before, part => ReferenceEquals(part, after.Parts[i]));
            parts[i] = was >= 0 && was < _state.Parts.Count ? _state.Parts[was] : ++_lastPart;
        }

        return parts;
    }

    #endregion

    public StudioMarking? Marking(int key)
    {
        return _state.Markings.FirstOrDefault(marking => marking.Key == key);
    }

    /// <summary>Adds a marking at the end and returns its key.</summary>
    /// <param name="step">Whether it can be undone; what the character wears already isn't.</param>
    public int AddMarking(StudioMarking marking, bool step = true)
    {
        var added = marking with { Key = ++_lastKey };
        if (step)
            Push();
        else
            EachStep(Add);

        _state = Add(_state);
        TakeNotes(added);
        return added.Key;

        State Add(State state)
        {
            return state with { Markings = new List<StudioMarking>(state.Markings) { added } };
        }
    }

    /// <summary>Only a separate, untinted decoration with no dependents can become a garment without losing work.</summary>
    public bool CanDetachGarment(int index)
    {
        return Body is { } body && index >= 0 && index < body.Parts.Count
               && body.Parts[index] is { Kind: BodyRigKind.None, Tint: BodyRigTint.None, Mount.Length: 0, Abilities: BodyRigAbility.None, Visor: false } // WOLFGATE(RaceProtogen): nor a visor
               && !body.Parts.Exists(part => part.Parent == index)
               && !body.Anchors.Exists(Names)
               && !body.Animations.Exists(animation => animation.Part == index || animation.Frames.Exists(frame => frame.Get(index) != null || frame.Anchors.Exists(Names)));

        bool Names(BodyRigAnchor anchor) => anchor.Part == index || Array.IndexOf(anchor.Beside, index) >= 0;
    }

    /// <summary>Moves an old garment out of the body's artwork in one undoable step.</summary>
    public int? DetachGarment(int index, CustomMarkingPlacement placement, int? slot)
    {
        if (!CanDetachGarment(index) || Body is not { } body || UnderwearSlots.Of(placement) == UnderwearSlot.None)
            return null;

        var part = body.Parts[index];
        var art = CustomMarkingArt.FromPixels(part.Pixels, size: body.Canvas);
        if (art == null || art.IsBlank())
            return null;

        EditBody(copy => StudioBody.Remove(copy, index));
        var drawing = new StudioMarking { Key = ++_lastKey, Art = art, Placement = placement, Slot = slot, Name = part.Name };
        _state = _state with { Markings = new List<StudioMarking>(_state.Markings) { drawing } };
        return drawing.Key;
    }

    public void RemoveMarking(int key)
    {
        Push();
        _state = _state with { Markings = _state.Markings.Where(m => m.Key != key).ToList() };
    }

    /// <summary>Takes a marking away and gives another the drawing of both, as one step.</summary>
    public void MergeMarking(int key, int onto, CustomMarkingArt art)
    {
        Push();
        var merged = Changed(_state.Markings, onto, marking => marking with { Art = art, Hash = null });
        _state = _state with { Markings = merged.Where(marking => marking.Key != key).ToList() };
    }

    /// <summary>Changes a marking, as a step of its own.</summary>
    /// <param name="run">As for <see cref="EditBody"/>.</param>
    public void EditMarking(int key, Func<StudioMarking, StudioMarking> edit, int? run = null)
    {
        Push(run);
        _state = _state with { Markings = Changed(_state.Markings, key, edit) };
    }

    /// <summary>A number for a run of edits that are to be one step, which no other run has.</summary>
    public int NewRun()
    {
        return ++_lastRun;
    }

    /// <summary>The body and markings as they were before a run of edits, or null unless the last step is that run.</summary>
    public (BodyRigData? Body, IReadOnlyList<StudioMarking> Markings)? BeforeRun(int run)
    {
        return _run == run && _undo.Count > 0 ? (_undo[^1].Body, _undo[^1].Markings) : null;
    }

    /// <summary>
    /// Changes a marking here and in every step, for what isn't the player's edit: its art arriving, or what it was
    /// saved as.
    /// </summary>
    public void UpdateMarking(int key, Func<StudioMarking, StudioMarking> edit)
    {
        _state = _state with { Markings = Changed(_state.Markings, key, edit) };
        EachStep(state => state with { Markings = Changed(state.Markings, key, edit) });
    }

    private static IReadOnlyList<StudioMarking> Changed(IReadOnlyList<StudioMarking> markings, int key, Func<StudioMarking, StudioMarking> edit)
    {
        return markings.Select(marking => marking.Key == key ? edit(marking) : marking).ToList();
    }

    public bool Undo()
    {
        return Step(_undo, _redo);
    }

    public bool Redo()
    {
        return Step(_redo, _undo);
    }

    private bool Step(List<State> from, List<State> to)
    {
        if (from.Count == 0)
            return false;

        _run = null;
        to.Add(_state);
        _state = from[^1];
        from.RemoveAt(from.Count - 1);
        return true;
    }

    /// <summary>Starts a step, unless the edit goes on with the run the last step is.</summary>
    private void Push(int? run)
    {
        if (run == null || run != _run)
            Push();

        _run = run;
    }

    private void Push()
    {
        _undo.Add(_state);
        if (_undo.Count > MaxSteps)
            _undo.RemoveAt(0);

        _redo.Clear();
        _run = null;
    }

    /// <summary>A copy of a body whose parts share their pixels with it, so an edit that changes pixels replaces them.</summary>
    public static BodyRigData Copy(BodyRigData body)
    {
        var copy = new BodyRigData { Canvas = body.Canvas, FrameX = body.FrameX, FrameY = body.FrameY };
        foreach (var part in body.Parts)
        {
            var copied = part.With(part.Pixels);
            copied.Wears = (BodyRigWear[]) part.Wears.Clone();
            copied.Cloth = part.Cloth.Clone();
            copied.Depth = (BodyRigDepth[]) part.Depth.Clone();
            copied.Order = (int[]) part.Order.Clone();
            copy.Parts.Add(copied);
        }

        foreach (var anchor in body.Anchors)
        {
            copy.Anchors.Add(anchor.Clone());
        }

        copy.Animations = body.Animations.ConvertAll(animation => animation.Clone());
        return copy;
    }
}
