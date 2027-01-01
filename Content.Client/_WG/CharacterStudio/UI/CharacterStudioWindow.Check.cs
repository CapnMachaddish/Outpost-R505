using System.Linq;
using Content.Client._WG.BodyRig.UI;
using Content.Shared._WG.BodyRig;
using Content.Shared._WG.CharacterSize;
using Content.Shared._WG.CustomMarkings;
using Content.Shared._WG.GearMounts;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Configuration;

namespace Content.Client._WG.CharacterStudio.UI;

// The Check room: what keeps the character from being saved, what may have been forgotten, how much of what a body may have it
// uses, and what it comes to in play.
public sealed partial class CharacterStudioWindow
{
    /// <summary>The number on the rail while something keeps the character from being saved.</summary>
    private static readonly Color MustFixColour = Color.FromHex("#FF6B5E");

    private readonly BodyRigStatsPanel _stats = new(false);
    private BoxContainer _mustFix = default!;
    private BoxContainer _worthLook = default!;

    /// <summary>The guesses answered with On Purpose, to be taken back.</summary>
    private BoxContainer _onPurpose = default!;

    private StudioFold _purposeFold = default!;
    private RichTextLabel _summary = default!;
    private Control _summaryPanel = default!;

    /// <summary>What there is to do on what is open: what must be fixed and every guess, those answered too.</summary>
    private List<StudioTask> _taskList = new();

    /// <summary>What the lists show, to make them again only when that changed.</summary>
    private readonly List<string> _taskTexts = new();

    private Control BuildCheckRoom()
    {
        _mustFix = Column();
        _worthLook = Column();
        _onPurpose = Column();
        _purposeFold = MakeFold("on-purpose");
        _purposeFold.Put(Mark("on-purpose", _onPurpose));
        _purposeFold.When = () => _onPurpose.ChildCount > 0;
        _summary = new RichTextLabel { HorizontalExpand = true };
        _summaryPanel = Mark("used", Column(Heading("wg-studio-tool-used"), _summary));
        return Column(
            Mark("must-fix", Column(Heading("wg-studio-tool-must-fix"), _mustFix)),
            Mark("worth-look", Column(Heading("wg-studio-tool-worth-look"), _worthLook)),
            _purposeFold,
            _summaryPanel,
            Mark("stats", Column(Heading("wg-studio-tool-stats"), Note("wg-body-rig-stats-note"))),
            _stats);
    }

    private void FillStats()
    {
        if (_room != StudioRoom.Check)
            return;

        var body = _doc.Body;
        _stats.Show(body, Measures(body), _character?.Species, OrganStats());
    }

    private CharacterSizeMetrics Measures(BodyRigData? body)
    {
        var appearance = _character?.Appearance;
        var scale = CharacterScale.Clamp(appearance?.Width ?? 1f, appearance?.Height ?? 1f, CharacterFrame.For(body, appearance));
        return BodyRigSize.Preview(body, scale, _character?.Density ?? 1f);
    }

    #region Tasks

    /// <summary>Lists the faults of the body, which only hold up saving while it has to be sent, and guesses at what was forgotten.</summary>
    private void CheckBody(BodyRigData body)
    {
        _taskList.AddRange(StudioChecklist.Of(body, _bodies.Limits));
        CheckGarments(body);
        var unknown = _entMan.System<WGGearMountSystem>().UnknownMount(body);
        if (unknown >= 0)
            _taskList.Add(new StudioTask("wg-body-rig-error-mount", true, unknown));

        if (SendsBody)
            return;

        for (var i = 0; i < _taskList.Count; i++)
        {
            _taskList[i] = _taskList[i] with { Blocks = false };
        }
    }

    /// <summary>Lists what of the markings would keep them from being saved or worn, and what the game would leave out.</summary>
    private void CheckMarkings()
    {
        // One that nothing was drawn in yet is left out by itself.
        var kept = _doc.Markings.Where(m => !IsEmpty(m)).ToList();
        if (!CustomMarkingRules.Fits(kept.Select(m => m.Placement), MaxWorn))
        {
            var last = kept.Last();
            _taskList.Add(new StudioTask("wg-character-studio-error-worn", true, Text: Loc.GetString("wg-character-studio-error-worn", ("max", MaxWorn)), Marking: last.Key));
        }

        foreach (var marking in kept)
        {
            if (!marking.Unsaved || !SendsArt(marking))
                continue;

            // Not here yet, or not to be had, while saving has to send it; or erased again.
            if (marking.Art is not { } art)
                _taskList.Add(new StudioTask("wg-character-studio-error-art", true, Text: Loc.GetString("wg-character-studio-error-art", ("name", MarkingName(marking))), Marking: marking.Key));
            else if (art.IsBlank() && !art.HasErase())
                _taskList.Add(new StudioTask("wg-character-studio-error-blank", true, Text: Loc.GetString("wg-character-studio-error-blank", ("name", MarkingName(marking))), Marking: marking.Key));
        }

        if (_erasedTooMuch && PickedMarking is { } erasing)
            _taskList.Add(new StudioTask("wg-custom-marking-editor-erase-too-much", false, Text: ErasedText, Marking: erasing.Key));
    }

    private static string ErasedText => Loc.GetString("wg-custom-marking-editor-erase-too-much", ("percent", CustomMarkingErase.MinKeptPercent));

    /// <summary>Whether the body has to be saved again before it can be worn, so that the server looks at it.</summary>
    private bool SendsBody => _doc.BodyChanged || _doc.BodyUnsaved && _doc.BodyEntry == 0;

    /// <summary>Lists what is left to do, each a button that goes there. A guess can be said to be on purpose.</summary>
    private void FillTasks()
    {
        var texts = _taskList.ConvertAll(task => $"{(task.Blocks ? "!" : _doc.IsOnPurpose(task) ? "-" : "?")}{TaskText(task)}");
        ShowBadge();
        if (_mustFix.ChildCount > 0 && texts.SequenceEqual(_taskTexts))
            return;

        _taskTexts.Clear();
        _taskTexts.AddRange(texts);
        _mustFix.RemoveAllChildren();
        _worthLook.RemoveAllChildren();
        _onPurpose.RemoveAllChildren();
        for (var i = 0; i < _taskList.Count; i++)
        {
            // Read when pressed: an edit may have changed the task but not what it says.
            var index = i;
            var task = _taskList[i];
            var meant = !task.Blocks && _doc.IsOnPurpose(task);
            var answer = task.Blocks ? null : TextButton(meant ? "wg-studio-task-take-back" : "wg-studio-task-on-purpose", () => Answer(index, !meant));
            if (answer != null)
                answer.ToolTip = Loc.GetString(meant ? "wg-studio-task-take-back-tooltip" : "wg-studio-task-on-purpose-tooltip");

            var row = new StudioTaskRow(TaskText(task), answer);
            if (task.Blocks)
                row.Go.AddStyleClass("Caution");

            row.Go.OnPressed += _ =>
            {
                if (index < _taskList.Count)
                    GoTo(_taskList[index]);
            };
            (task.Blocks ? _mustFix : meant ? _onPurpose : _worthLook).AddChild(row);
        }

        if (_mustFix.ChildCount == 0)
            _mustFix.AddChild(Note("wg-studio-must-fix-none"));

        if (_worthLook.ChildCount == 0)
            _worthLook.AddChild(Note("wg-studio-worth-look-none"));

        RefreshFolds();
    }

    /// <summary>Says that a guess is meant to be so, or no longer, and keeps that for this body on this computer.</summary>
    private void Answer(int index, bool onPurpose)
    {
        if (index >= _taskList.Count)
            return;

        var task = _taskList[index];
        _doc.SetOnPurpose(task, onPurpose);
        KeepNotes(task.OfCharacter);
        ScheduleDraft();
        FillTasks();
    }

    /// <summary>The number of what is left to do on the rail, in red while something has to be fixed.</summary>
    private void ShowBadge()
    {
        var must = _taskList.Count(task => task.Blocks);
        var worth = _taskList.Count(task => !task.Blocks && !_doc.IsOnPurpose(task));
        _taskBadge.Text = must + worth == 0 ? string.Empty : (must + worth).ToString();
        _taskBadge.FontColorOverride = must > 0 ? MustFixColour : null;
        var tooltip = Loc.GetString("wg-studio-room-check-tooltip", ("key", (int) StudioRoom.Check + 1));
        _roomButtons[StudioRoom.Check].ToolTip = must + worth == 0
            ? tooltip
            : $"{tooltip}\n{Loc.GetString("wg-studio-check-count", ("must", must), ("worth", worth))}";
    }

    /// <summary>
    /// Keeps what is on purpose for the body as it is saved, or for the character. A body that was changed since has it in the
    /// draft, and is kept once it is saved.
    /// </summary>
    private void KeepNotes(bool character)
    {
        if (character)
            WriteNotes(DraftName(), true);
        else if (_doc.BodyHash is { } hash)
            WriteNotes(StudioNotes.KeyOf(hash), false);
    }

    private void WriteNotes(string key, bool character)
    {
        WriteNotes(_cfg, key, _doc.WriteNotes(character));
    }

    /// <summary>Keeps notes under a key on this computer, or clears it for none.</summary>
    public static void WriteNotes(IConfigurationManager cfg, string key, List<string> notes)
    {
        var kept = cfg.GetCVar(CharacterStudioCVars.OnPurpose);
        var changed = StudioNotes.Write(kept, key, notes);
        if (changed == kept)
            return;

        cfg.SetCVar(CharacterStudioCVars.OnPurpose, changed);
        cfg.SaveToFile();
    }

    /// <summary>Reads what is on purpose for what was opened.</summary>
    private void ReadNotes(string key, bool character)
    {
        _doc.ReadNotes(StudioNotes.Read(_cfg.GetCVar(CharacterStudioCVars.OnPurpose), key), character);
    }

    #endregion
}
