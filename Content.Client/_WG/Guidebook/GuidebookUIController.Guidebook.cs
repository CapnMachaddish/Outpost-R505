using System.Linq;
using Content.Client._WG.Guidebook.Settings;
using Content.Client._WG.Guidebook.UI;
using Content.Client._WG.LoreBook;
using Content.Client.Lobby;
using Content.Shared._WG.CCVar;
using Content.Shared._WG.Guidebook;
using Content.Shared._WG.StartupPopups;
using Content.Shared.CCVar;
using Content.Shared.Guidebook;
using Content.Shared.Input;
using Robust.Client.State;
using Robust.Shared.Input.Binding;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Client.UserInterface.Systems.Guidebook;

public sealed partial class GuidebookUIController
{
    private WGGuidebookWindow? _wgWindow;

    /// <summary>The Wolfgate guidebook window, or null when the classic window is in use or no lobby or round is up.</summary>
    public WGGuidebookWindow? WGWindow => _wgWindow;

    /// <summary>Raised when a Wolfgate guidebook window is made, once for each lobby or round.</summary>
    public event Action<WGGuidebookWindow>? WGWindowCreated;

    /// <summary>
    /// Opens the guidebook on a page, then follows a link from it the way a click there would. Single rules have no
    /// row of their own, so this is how to open one with its ruleset behind it.
    /// </summary>
    public void OpenGuidebookLink(ProtoId<GuideEntryPrototype> page, string link)
    {
        OpenGuidebook(selected: page);
        if (_wgWindow != null)
            _wgWindow.HandleClick(link);
        else
            _guideWindow?.HandleClick(link);
    }

    /// <summary>Makes the Wolfgate window for a new lobby or round unless the classic cvar is on. True if it did.</summary>
    private bool WGStateEntered(State state)
    {
        if (_configuration.GetCVar(WGGuidebookCVars.Classic))
            return false;

        DebugTools.Assert(_wgWindow == null);
        var window = _wgWindow = UIManager.CreateWindow<WGGuidebookWindow>();
        window.OnClose += WGWindowClosed;
        window.OnOpen += OnWindowOpen;
        WGWindowCreated?.Invoke(window);

        if (state is LobbyState && WGIsNewPlayer() && WGStartupPopups.Allowed(_configuration) &&
            _configuration.GetCVar(WGGuidebookSettingsCVars.AutoOpenNewPlayers))
        {
            OpenGuidebook();
            window.RecenterWindow(new(0.5f, 0.5f));
            window.SetPositionFirst();
        }

        CommandBinds.Builder
            .Bind(ContentKeyFunctions.OpenGuidebook,
                InputCmdHandler.FromDelegate(_ => ToggleGuidebook()))
            .Register<GuidebookUIController>();
        return true;
    }

    /// <summary>Shuts the Wolfgate window down when its lobby or round ends. True if there was one.</summary>
    private bool WGStateExited()
    {
        if (_wgWindow == null)
            return false;

        _wgWindow.OnClose -= WGWindowClosed;
        _wgWindow.OnOpen -= OnWindowOpen;
        _wgWindow.SaveSettingsState();
        _wgWindow.Shutdown();
        _wgWindow = null;
        CommandBinds.Unregister<GuidebookUIController>();
        return true;
    }

    /// <summary>Opens or closes the Wolfgate window. True if it is the one in use.</summary>
    private bool WGToggle()
    {
        if (_wgWindow == null)
            return false;

        if (_wgWindow.IsOpen)
        {
            UIManager.ClickSound();
            _wgWindow.Close();
        }
        else
        {
            OpenGuidebook();
        }

        return true;
    }

    /// <summary>Closes the Wolfgate window. True if it is the one in use.</summary>
    private bool WGClose()
    {
        if (_wgWindow == null)
            return false;

        if (_wgWindow.IsOpen)
        {
            UIManager.ClickSound();
            _wgWindow.Close();
        }

        return true;
    }

    /// <summary>
    /// The stock <c>OpenGuidebook</c> for the Wolfgate window, once lore is taken out. An open window stays where it
    /// is. True if it is the one in use.
    /// </summary>
    private bool WGOpen(
        Dictionary<ProtoId<GuideEntryPrototype>, GuideEntry>? guides,
        List<ProtoId<GuideEntryPrototype>>? rootEntries,
        ProtoId<GuideEntryPrototype>? forceRoot,
        bool includeChildren,
        ProtoId<GuideEntryPrototype>? selected)
    {
        if (_wgWindow == null)
            return false;

        if (GuidebookButton != null)
            GuidebookButton.SetClickPressed(!_wgWindow.IsOpen);

        if (guides == null)
        {
            guides = _prototypeManager.EnumeratePrototypes<GuideEntryPrototype>()
                .ToDictionary(x => new ProtoId<GuideEntryPrototype>(x.ID), x => (GuideEntry) x);
        }
        else if (includeChildren)
        {
            var oldGuides = guides;
            guides = new(oldGuides);
            foreach (var guide in oldGuides.Values)
            {
                RecursivelyAddChildren(guide, guides);
            }
        }

        var wholeBook = rootEntries == null && forceRoot == null && WGIsWholeBook(guides);
        if (selected == null)
        {
            if (wholeBook)
            {
                Dictionary<ProtoId<GuideEntryPrototype>, GuideEntry> listed = guides;
                var start = WGGuideSettings.ChooseStart(
                    _configuration.GetCVar(WGGuidebookSettingsCVars.StartPage),
                    _lastEntry?.Id,
                    _configuration.GetCVar(WGGuidebookSettingsCVars.LastPage),
                    id => listed.ContainsKey(id),
                    _configuration.GetCVar(CCVars.DefaultGuide));
                selected = start == null ? (ProtoId<GuideEntryPrototype>?) null : new ProtoId<GuideEntryPrototype>(start);
            }
            else if (_lastEntry is { } lastEntry && guides.ContainsKey(lastEntry))
            {
                selected = lastEntry;
            }
            else
            {
                selected = _configuration.GetCVar(CCVars.DefaultGuide);
            }
        }

        _wgWindow.WholeBook = wholeBook;
        _wgWindow.UpdateGuides(guides, rootEntries, forceRoot, selected);

        if (_wgWindow.IsOpen)
            _wgWindow.MoveToFront();
        else
            _wgWindow.OpenCenteredRight();

        return true;
    }

    /// <summary>Whether the player is new enough for the guidebook to open in the lobby and show its start-here list.</summary>
    public bool WGIsNewPlayer()
    {
        return _jobRequirements.FetchOverallPlaytime() < TimeSpan.FromMinutes(PlaytimeOpenGuidebook);
    }

    public override void Initialize()
    {
        base.Initialize();
        _configuration.OnValueChanged(WGGuidebookSettingsCVars.TextScale, _ => _wgWindow?.ApplyTextScale());
        // A new skin replaces the stylesheet the scaled page text was copied from.
        _configuration.OnValueChanged(WolfgateCVars.UiStyle, _ => _wgWindow?.ApplyTextScale());
        _configuration.OnValueChanged(WGGuidebookSettingsCVars.TreeDepth, _ => WGRebuildTree());
        _configuration.OnValueChanged(WGGuidebookSettingsCVars.HiddenSections, value =>
        {
            _wgWindow?.SetHiddenSections(value);
            WGRebuildTree();
        });
        _configuration.OnValueChanged(WGGuidebookSettingsCVars.ChecklistRead, _ => _wgWindow?.RefreshChecklist());
        _configuration.OnValueChanged(WGGuidebookSettingsCVars.ChecklistDismissed, _ => _wgWindow?.RefreshChecklist());
    }

    private void WGRebuildTree()
    {
        if (_wgWindow != null && _wgWindow.Entries.Count > 0)
            _wgWindow.RebuildTree();
    }

    /// <summary>Whether a set of guides is the whole book: every guide entry that isn't lore.</summary>
    private bool WGIsWholeBook(Dictionary<ProtoId<GuideEntryPrototype>, GuideEntry> guides)
    {
        var lore = EntityManager.System<WGLoreBookSystem>();
        var count = 0;
        foreach (var proto in _prototypeManager.EnumeratePrototypes<GuideEntryPrototype>())
        {
            if (!lore.IsLore(proto.ID))
                count++;
        }

        return guides.Count >= count;
    }

    private void WGWindowClosed()
    {
        if (GuidebookButton != null)
            GuidebookButton.Pressed = false;

        if (_wgWindow != null)
            _lastEntry = _wgWindow.Current;
    }
}
