using Content.Client._WG.BodyRig;
using Content.Shared._WG.BodyRig;
using Robust.Client.UserInterface;
using Robust.Shared.ContentPack;
using Robust.Shared.Utility;
using Timer = Robust.Shared.Timing.Timer;

namespace Content.Client._WG.CharacterStudio.UI;

// Bodies and parts from elsewhere: the library window, parts kept to add to bodies, and bodies as files.
public sealed partial class CharacterStudioWindow
{
    /// <summary>What ends the name of an exported body or part. The engine lets a client save .dat, not .wgbody.</summary>
    private const string FileExtension = "wgbody.dat";

    private StudioLibraryWindow? _browser;

    /// <summary>Whether a copy or a part waits to be sent or answered to, and the answer it waits for.</summary>
    private bool _keeping;

    private int _keepRequest = -1;

    /// <summary>The library window open now, if any.</summary>
    public StudioLibraryWindow? Browser => _browser;

    public void OpenBrowser()
    {
        if (_browser is { IsOpen: true } open)
        {
            open.MoveToFront();
            return;
        }

        var browser = new StudioLibraryWindow(_slot, Skin, Eyes)
        {
            OnOpenOwn = entry => LoadBody(entry.Hash, entry.Id, entry.Name, true),
            OnOpenShared = OpenCopy,
            OnAdd = AddLoose,
            OnKeep = SaveCopy,
            OnExport = WriteBody,
            OnImport = ImportBody,
        };
        browser.OnClose += () => _browser = null;
        _browser = browser;
        browser.OpenCentered();
    }

    /// <summary>Opens a body as a new one, so that saving it writes over none of the player's.</summary>
    private void OpenCopy(BodyRigData body, string name)
    {
        Replace(() =>
        {
            StopLoading();
            _hidden.Clear();
            _doc.NewBody(StudioDocument.Copy(body), name);
            _pick = StudioPick.Body;
            AfterEdit();
        });
    }

    /// <summary>Adds a kept or shared part to the body, attached to the picked part or else to the torso.</summary>
    public void AddLoose(BodyRigData loose, string name)
    {
        if (_doc.Body is not { } body)
        {
            SetStatus(Loc.GetString("wg-character-studio-reason-custom-first"), true);
            return;
        }

        if (body.Parts.Count + loose.Parts.Count > MaxParts)
        {
            SetStatus(Loc.GetString("wg-character-studio-reason-parts", ("max", MaxParts)), true);
            return;
        }

        var parent = PickedPart != null ? _pick.Id : Math.Max(0, body.Parts.FindIndex(p => p.Kind == BodyRigKind.Torso));
        var outgrows = StudioBody.Outgrows(body, loose);
        var grow = outgrows && body.Canvas < BodyRigRules.MaxCanvas && _bodies.Limits.MaxCanvas >= BodyRigRules.MaxCanvas;
        _hidden.Clear();
        EditBody(edited =>
        {
            if (grow)
                StudioBody.Resize(edited, BodyRigRules.MaxCanvas);

            _pick = StudioPick.Part(StudioBody.Graft(edited, loose, parent, _bodies.Limits.Caps));
        });
        SetAdded(name, grow, StudioBody.Outgrows(_doc.Body!, loose));
    }

    /// <summary>Says that something was added, and what that did to the canvas or the canvas to it.</summary>
    private void SetAdded(string name, bool grow, bool cut)
    {
        SetStatus(Loc.GetString(cut ? "wg-character-studio-part-added-cut"
            : grow ? "wg-character-studio-part-added-grown"
            : "wg-character-studio-part-added", ("name", name)), false);
    }

    /// <summary>Saves the picked part and all that hangs from it, to add to bodies.</summary>
    public void KeepPart()
    {
        if (PickedPart == null)
            return;

        EndStroke();
        // Another body has a walk and poses of its own, which these frames wouldn't go with. Loops are the part's.
        var loose = StudioBody.Extract(_doc.Body!, _pick.Id);
        loose.Animations.RemoveAll(animation => animation.Trigger != BodyRigTrigger.Loop);
        SaveCopy(loose, PartName(_pick.Id), true);
    }

    /// <summary>Saves a body or a part to the player's library, once the server takes the next.</summary>
    private void SaveCopy(BodyRigData body, string name, bool part)
    {
        if (IsBusy())
            return;

        body = StudioDocument.Copy(body);
        if (BodyRigRules.Validate(body, _bodies.Limits with { Loose = part }) is { } error)
        {
            SetStatus(_bodies.ErrorText(error), true);
            return;
        }

        _keeping = true;
        SetStatus(Loc.GetString("wg-character-studio-saving"), false);
        var wait = _nextBodySave - _timing.RealTime;
        if (wait > TimeSpan.Zero)
            Timer.Spawn(wait, Send, _closed.Token);
        else
            Send();

        void Send()
        {
            _keepRequest = _bodies.Save(0, BodyRigRules.CleanName(name), body, part ? null : SaveSlot, part);
            _nextBodySave = _timing.RealTime + BodyPause;
        }
    }

    /// <summary>The server answered to a copy or a part. False when the answer is about something else.</summary>
    private bool OnCopySaved(BodyRigSaveResultEvent ev)
    {
        if (ev.Request != _keepRequest)
            return false;

        _keeping = false;
        _keepRequest = -1;
        if (ev.Entry is { } entry)
            SetStatus(Loc.GetString("wg-character-studio-kept", ("name", entry.Name)), false);
        else
            SetStatus(_bodies.ErrorText(ev), true);

        return true;
    }

    private void ExportBody()
    {
        EndStroke();
        if (_doc.Body is { } body)
            WriteBody(body, _doc.BodyName);
    }

    /// <summary>Writes a body or a part to a file, for other players to import.</summary>
    private void WriteBody(BodyRigData body, string name)
    {
        WriteFile(name, FileExtension, () => BodyRigCodec.Encode(body, true), "wg-character-studio-error-export-body");
    }

    /// <summary>Writes a file to the user data folder and says so, or why not.</summary>
    private void WriteFile(string name, string extension, Func<byte[]> encode, string error)
    {
        try
        {
            _res.UserData.CreateDir(ExportFolder);
            var path = FreePath(Clean(name), extension);
            using (var stream = _res.UserData.OpenWrite(path))
            {
                stream.Write(encode());
            }

            // The client can't see where the game data folder is, so the path starts there and the button opens it.
            SetStatus(Loc.GetString("wg-character-studio-exported", ("path", path.ToRelativePath().ToString())), false);
            _openFolder.Visible = true;
        }
        catch (Exception e)
        {
            _log.GetSawmill("wg.character_studio").Error($"Exporting failed: {e}");
            SetStatus(Loc.GetString(error), true);
        }
    }

    /// <summary>A path in the export folder that nothing has.</summary>
    private ResPath FreePath(string name, string extension)
    {
        var path = ExportFolder / $"{name}.{extension}";
        for (var copy = 2; _res.UserData.Exists(path); copy++)
        {
            path = ExportFolder / $"{name} ({copy}).{extension}";
        }

        return path;
    }

    private async void ImportBody()
    {
        if (_busy)
            return;

        _busy = true;
        try
        {
            await using var file = await _dialog.OpenFile(new FileDialogFilters(new FileDialogFilters.Group("dat", "wgbody")));
            if (file == null || Disposed || _closed.IsCancellationRequested)
                return;

            ReadFile(file.Length <= BodyRigCodec.MaxBytes ? file.CopyToArray() : Array.Empty<byte>());
        }
        catch (Exception e)
        {
            _log.GetSawmill("wg.character_studio").Error($"Importing a body failed: {e}");
            SetStatus(Loc.GetString("wg-character-studio-error-import-body"), true);
        }
        finally
        {
            _busy = false;
        }
    }

    /// <summary>
    /// Opens the body a file holds as a new one, or adds the part it holds to the body. Returns whether it holds one
    /// this server takes.
    /// </summary>
    public bool ReadFile(byte[] bytes)
    {
        if (BodyRigCodec.Decode(bytes, BodyRigPixels.Read) is not { } body)
        {
            SetStatus(Loc.GetString("wg-character-studio-error-import-body"), true);
            return false;
        }

        var loose = BodyRigRules.Count(body, BodyRigKind.Torso) == 0;
        if (BodyRigRules.Validate(body, _bodies.Limits with { Loose = loose, MinPixels = 0, Fair = false }) is { } error)
        {
            SetStatus(_bodies.ErrorText(error), true);
            return false;
        }

        if (loose)
            AddLoose(body, body.Parts[0].Name);
        else
            OpenCopy(body, Loc.GetString("wg-character-studio-body-default"));

        return true;
    }
}
