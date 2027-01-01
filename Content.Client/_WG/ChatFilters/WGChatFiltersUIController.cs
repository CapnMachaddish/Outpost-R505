using Content.Shared._Mono.Company;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._WG.ChatFilters;
using Content.Shared._WG.Companies;
using Content.Shared._WG.ShipAi;
using Content.Shared.Access.Systems;
using Content.Shared.CCVar;
using Content.Shared.Chat;
using Robust.Client.Player;
using Robust.Client.UserInterface.Controllers;
using Robust.Shared.Configuration;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client._WG.ChatFilters;

/// <summary>
/// The player's chat filters: quick filters for who they are playing (name, job, faction, company, ship) and their
/// own words. A chat line that mentions one has the words coloured and is marked as a hit.
/// </summary>
public sealed partial class WGChatFiltersUIController : UIController
{
    /// <summary>How often the character's details are read again, in seconds: a job, company or ship can change mid-round.</summary>
    private const float IdentityInterval = 5f;

    private static readonly ProtoId<CompanyPrototype> NoFaction = "None";

    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;

    private readonly HashSet<WGChatQuickFilter> _quick = new();
    private List<string> _terms = new();
    private WGChatIdentity _identity;
    private WGChatFilterMatcher _matcher = WGChatFilterMatcher.None;
    private Color _color = Color.White;
    private float _sinceIdentity;

    /// <summary>The quick filters, the custom terms or the character changed.</summary>
    public event Action? Changed;

    /// <summary>What is known about the character being played.</summary>
    public WGChatIdentity Identity => _identity;

    /// <summary>The player's own words and phrases, in the order they were added.</summary>
    public IReadOnlyList<string> Terms => _terms;

    /// <summary>Everything looked for right now.</summary>
    public WGChatFilterMatcher Matcher => _matcher;

    public override void Initialize()
    {
        base.Initialize();

        Migrate();
        _cfg.OnValueChanged(WGChatFilterCVars.Quick, _ => Load(), false);
        _cfg.OnValueChanged(WGChatFilterCVars.Terms, _ => Load(), false);
        _cfg.OnValueChanged(CCVars.ChatHighlightsColor, _ => Load(), false);
        _player.LocalPlayerAttached += _ => RefreshIdentity();
        _player.LocalPlayerDetached += _ => RefreshIdentity();
        Load();
    }

    public override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);

        _sinceIdentity += args.DeltaSeconds;
        if (_sinceIdentity >= IdentityInterval)
            RefreshIdentity();
    }

    /// <summary>
    /// Brings the old highlight box's saved keywords over once, as custom terms, and switches on the name and job
    /// filters for a player who had its auto-fill on.
    /// </summary>
    private void Migrate()
    {
        if (_cfg.GetCVar(WGChatFilterCVars.Migrated))
            return;

        var terms = WGChatFilterTerms.Merge(
            WGChatFilterTerms.Parse(_cfg.GetCVar(WGChatFilterCVars.Terms)),
            WGChatFilterMigration.Terms(_cfg.GetCVar(CCVars.ChatHighlights)));
        _cfg.SetCVar(WGChatFilterCVars.Terms, WGChatFilterTerms.Format(terms));

        if (_cfg.GetCVar(CCVars.ChatAutoFillHighlights))
        {
            var quick = WGChatQuickFilters.Parse(_cfg.GetCVar(WGChatFilterCVars.Quick));
            quick.Add(WGChatQuickFilter.Name);
            quick.Add(WGChatQuickFilter.FirstName);
            quick.Add(WGChatQuickFilter.LastName);
            quick.Add(WGChatQuickFilter.Job);
            _cfg.SetCVar(WGChatFilterCVars.Quick, WGChatQuickFilters.Format(quick));
        }

        _cfg.SetCVar(WGChatFilterCVars.Migrated, true);
        _cfg.SaveToFile();
    }

    private void Load()
    {
        _quick.Clear();
        _quick.UnionWith(WGChatQuickFilters.Parse(_cfg.GetCVar(WGChatFilterCVars.Quick)));
        _terms = WGChatFilterTerms.Parse(_cfg.GetCVar(WGChatFilterCVars.Terms));
        if (!Color.TryFromHex(_cfg.GetCVar(CCVars.ChatHighlightsColor), out _color))
            _color = Color.FromHex(CCVars.ChatHighlightsColor.DefaultValue);

        Rebuild();
    }

    private void Rebuild()
    {
        var terms = WGChatQuickFilters.Terms(_quick, _identity);
        terms.AddRange(_terms);
        _matcher = new WGChatFilterMatcher(terms);
        Changed?.Invoke();
    }

    /// <summary>Whether a quick filter is switched on.</summary>
    public bool IsOn(WGChatQuickFilter filter)
    {
        return _quick.Contains(filter);
    }

    /// <summary>Switches a quick filter on or off, and saves it.</summary>
    public void SetQuick(WGChatQuickFilter filter, bool on)
    {
        var quick = new HashSet<WGChatQuickFilter>(_quick);
        if (on ? !quick.Add(filter) : !quick.Remove(filter))
            return;

        Save(WGChatFilterCVars.Quick, WGChatQuickFilters.Format(quick));
    }

    /// <summary>Adds a word or phrase of the player's own; false when it is empty, too long or already there.</summary>
    public bool AddTerm(string term)
    {
        var merged = WGChatFilterTerms.Merge(_terms, new[] { term });
        if (merged.Count == _terms.Count)
            return false;

        Save(WGChatFilterCVars.Terms, WGChatFilterTerms.Format(merged));
        return true;
    }

    /// <summary>Removes one of the player's own terms.</summary>
    public void RemoveTerm(string term)
    {
        var terms = new List<string>(_terms);
        if (!terms.Remove(term))
            return;

        Save(WGChatFilterCVars.Terms, WGChatFilterTerms.Format(terms));
    }

    private void Save(CVarDef<string> cvar, string value)
    {
        // The change handler loads it back and rebuilds.
        _cfg.SetCVar(cvar, value);
        _cfg.SaveToFile();
    }

    /// <summary>Reads the character's details again and rebuilds the filters if they changed.</summary>
    public void RefreshIdentity()
    {
        _sinceIdentity = 0;
        SetIdentity(ReadIdentity());
    }

    /// <summary>Takes the character's details; the quick filters follow them.</summary>
    public void SetIdentity(WGChatIdentity identity)
    {
        if (identity == _identity)
            return;

        _identity = identity;
        Rebuild();
    }

    private WGChatIdentity ReadIdentity()
    {
        if (_player.LocalEntity is not { } body || !_entities.TryGetComponent(body, out MetaDataComponent? meta))
            return default;

        var faction = string.Empty;
        if (_entities.TryGetComponent(body, out CompanyComponent? member)
            && member.CompanyName != NoFaction
            && _prototypes.TryIndex(member.CompanyName, out var factionProto))
            faction = factionProto.Name;

        var job = string.Empty;
        var company = string.Empty;
        var tag = string.Empty;
        var ship = string.Empty;
        if (_entities.System<SharedIdCardSystem>().TryFindIdCard(body, out var card))
        {
            job = card.Comp.LocalizedJobTitle ?? string.Empty;
            if (_entities.TryGetComponent(card.Owner, out WGCompanyIdComponent? companyId))
            {
                company = companyId.Company;
                tag = companyId.Tag;
            }

            // The deed names its ship only while the client has the grid in view.
            if (_entities.TryGetComponent(card.Owner, out ShuttleDeedComponent? deed)
                && deed.ShuttleUid is { } grid
                && _entities.TryGetComponent(grid, out MetaDataComponent? gridMeta))
                ship = WGChatQuickFilters.ShipName(gridMeta.EntityName);
        }

        // An AI's deed stays in its core, so the server names its ship.
        if (ship.Length == 0 && _entities.TryGetComponent(body, out WGAiOwnedShipComponent? owned))
            ship = WGChatQuickFilters.ShipName(owned.Ship);

        return new WGChatIdentity(meta.EntityName, job, faction, company, tag, ship);
    }

    /// <summary>
    /// Colours the filtered words in a message from someone else and marks it as a hit; true when it had any. A
    /// message is judged by what was said, so a speaker who happens to be named like a term doesn't match by name
    /// alone.
    /// </summary>
    public bool Apply(ChatMessage message)
    {
        if (_matcher.IsEmpty || !_matcher.Matches(message.Message))
            return false;

        if (_player.LocalEntity is { } local && message.SenderEntity == _entities.GetNetEntity(local))
            return false;

        var marked = _matcher.Highlight(message.WrappedMessage, _color);
        if (marked == message.WrappedMessage)
            return false;

        message.WrappedMessage = marked;
        return true;
    }
}
