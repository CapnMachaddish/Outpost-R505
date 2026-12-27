using Content.Shared._WG.Contracts;

namespace Content.Client._WG.Contracts;

/// <summary>The groups of offers the board's rail shows or hides.</summary>
public enum WGContractGroup
{
    Station,
    Space,
    Planet,
    Story,
    Goal,
}

/// <summary>The offer filters and the chart or list choice, kept for the session and shared by every board and the PDA app.</summary>
public static class WGContractFilters
{
    public static readonly HashSet<WGContractGroup> HiddenGroups = new();
    public static readonly HashSet<string> HiddenBands = new();
    public static readonly HashSet<string> HiddenCareers = new();
    public static readonly HashSet<int> HiddenTiers = new();

    /// <summary>The one contractor whose work is shown, or null for every one.</summary>
    public static string? Contractor;

    /// <summary>Whether only offers the viewer can sign now are shown.</summary>
    public static bool CanTake;

    /// <summary>Whether only work that needs no ship is shown.</summary>
    public static bool OnFoot;

    /// <summary>Whether work of no career, odd jobs and story chapters, is hidden.</summary>
    public static bool HideOther;

    /// <summary>What a contract's title or its contractor has to contain to be listed; empty for every one.</summary>
    public static string Search = string.Empty;

    /// <summary>Whether the board shows its chart, as it does at first.</summary>
    public static bool BoardChart = true;

    /// <summary>Whether the PDA app shows its chart; it opens on the list.</summary>
    public static bool PdaChart;

    /// <summary>Whether an offer of a career, or of none, is shown by the career filter.</summary>
    public static bool CareerShown(string? career)
    {
        return career == null ? !HideOther : !HiddenCareers.Contains(career);
    }

    /// <summary>Whether the search finds a contract, by its title or its contractor.</summary>
    public static bool Found(WGContractView contract)
    {
        var search = Search.Trim();
        return contract.Title.Contains(search, StringComparison.OrdinalIgnoreCase)
               || contract.Contractor.Contains(search, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Clears every filter, keeping the chart or list choice.</summary>
    public static void ShowAll()
    {
        HiddenGroups.Clear();
        HiddenBands.Clear();
        HiddenCareers.Clear();
        HiddenTiers.Clear();
        Contractor = null;
        CanTake = false;
        OnFoot = false;
        HideOther = false;
        Search = string.Empty;
    }

    /// <summary>Shows everything again, as a fresh client does.</summary>
    public static void Reset()
    {
        ShowAll();
        BoardChart = true;
        PdaChart = false;
    }
}
