using System.Linq;
using System.Text.Json.Serialization;

namespace Content.Shared._WG.Guidebook.Account;

/// <summary>Whether a page changed since the player last read it.</summary>
public enum WGGuideMark : byte
{
    /// <summary>Read as it is now, or not known yet.</summary>
    None,

    /// <summary>Never read.</summary>
    New,

    /// <summary>Read, but its text changed since.</summary>
    Updated,
}

/// <summary>
/// One account's guidebook data: favourite pages, the text hash of each page as last read, and whether the player
/// agreed to the page licence. The server keeps it as JSON in the database; clients hold a copy.
/// </summary>
public sealed class WGGuideAccountData
{
    public const int CurrentVersion = 1;

    public const int MaxFavorites = 100;
    public const int MaxRead = 800;

    /// <summary>The length of a stored page hash: 16 hex digits.</summary>
    public const int HashLength = 16;

    /// <summary>The format's version, for reading older documents.</summary>
    [JsonPropertyName("version")]
    public int Version { get; set; } = CurrentVersion;

    /// <summary>Favourite guide entry IDs, in the player's order.</summary>
    [JsonPropertyName("favorites")]
    public List<string> Favorites { get; set; } = new();

    /// <summary>Guide entry ID to the hash of its text when last read.</summary>
    [JsonPropertyName("read")]
    public Dictionary<string, string> Read { get; set; } = new();

    /// <summary>Whether every page in the book was marked read once, so a new account starts without marks.</summary>
    [JsonPropertyName("seeded")]
    public bool Seeded { get; set; }

    /// <summary>Whether the player agreed to the licence for the page edits they suggest.</summary>
    [JsonPropertyName("licenseAgreed")]
    public bool LicenseAgreed { get; set; }

    /// <summary>When they agreed, UTC.</summary>
    [JsonPropertyName("licenseAgreedAt")]
    public DateTime? LicenseAgreedAt { get; set; }

    /// <summary>Whether a string is a stored page hash: 16 hex digits.</summary>
    public static bool IsHash(string? hash)
    {
        if (hash == null || hash.Length != HashLength)
            return false;

        foreach (var c in hash)
        {
            if (!char.IsAsciiHexDigit(c))
                return false;
        }

        return true;
    }

    /// <summary>A page's mark from the hash it was last read at (null if never) and its hash now.</summary>
    public static WGGuideMark MarkOf(string? readHash, string currentHash)
    {
        if (readHash == null)
            return WGGuideMark.New;

        return string.Equals(readHash, currentHash, StringComparison.OrdinalIgnoreCase)
            ? WGGuideMark.None
            : WGGuideMark.Updated;
    }

    /// <summary>A page's mark against its hash now.</summary>
    public WGGuideMark MarkFor(string id, string currentHash)
    {
        return MarkOf(Read.TryGetValue(id, out var read) ? read : null, currentHash);
    }

    public bool IsFavorite(string id)
    {
        return Favorites.Contains(id);
    }

    /// <summary>Adds a favourite at the end. False when it is unknown, already there or the list is full.</summary>
    public bool AddFavorite(string id, Func<string, bool> isEntry)
    {
        if (Favorites.Count >= MaxFavorites || Favorites.Contains(id) || !isEntry(id))
            return false;

        Favorites.Add(id);
        return true;
    }

    /// <summary>Removes a favourite. False when it wasn't one.</summary>
    public bool RemoveFavorite(string id)
    {
        return Favorites.Remove(id);
    }

    /// <summary>Moves a favourite to an index, clamped to the list. False when nothing moved.</summary>
    public bool MoveFavorite(string id, int index)
    {
        var from = Favorites.IndexOf(id);
        if (from < 0)
            return false;

        index = Math.Clamp(index, 0, Favorites.Count - 1);
        if (index == from)
            return false;

        Favorites.RemoveAt(from);
        Favorites.Insert(index, id);
        return true;
    }

    /// <summary>
    /// Puts the favourites in a new order. IDs that aren't favourites are skipped; favourites the order leaves out keep
    /// their old order after the rest. False when the order didn't change.
    /// </summary>
    public bool ReorderFavorites(IReadOnlyList<string> order)
    {
        var current = new HashSet<string>(Favorites);
        var placed = new HashSet<string>();
        var result = new List<string>(Favorites.Count);
        foreach (var id in order)
        {
            if (current.Contains(id) && placed.Add(id))
                result.Add(id);
        }

        foreach (var id in Favorites)
        {
            if (placed.Add(id))
                result.Add(id);
        }

        if (result.SequenceEqual(Favorites))
            return false;

        Favorites = result;
        return true;
    }

    /// <summary>
    /// Records a page as read at a hash. False when the page is unknown, the hash isn't 16 hex digits, it is already
    /// read at that hash, or it is new and the list is full.
    /// </summary>
    public bool MarkRead(string id, string hash, Func<string, bool> isEntry)
    {
        if (!IsHash(hash))
            return false;

        hash = hash.ToLowerInvariant();
        if (Read.TryGetValue(id, out var old))
        {
            if (old == hash)
                return false;
        }
        else if (Read.Count >= MaxRead)
        {
            return false;
        }

        if (!isEntry(id))
            return false;

        Read[id] = hash;
        return true;
    }

    /// <summary>
    /// Brings a document within its limits: unknown or repeated favourites, unknown pages and bad hashes are dropped,
    /// and anything past the limits. Returns the same document.
    /// </summary>
    public WGGuideAccountData Sanitize(Func<string, bool> isEntry)
    {
        Version = CurrentVersion;

        var favorites = new List<string>();
        var seen = new HashSet<string>();
        foreach (var id in Favorites ?? new List<string>())
        {
            if (favorites.Count >= MaxFavorites)
                break;

            if (!string.IsNullOrEmpty(id) && seen.Add(id) && isEntry(id))
                favorites.Add(id);
        }

        var read = new Dictionary<string, string>();
        foreach (var (id, hash) in Read ?? new Dictionary<string, string>())
        {
            if (read.Count >= MaxRead)
                break;

            if (!string.IsNullOrEmpty(id) && IsHash(hash) && isEntry(id))
                read[id] = hash.ToLowerInvariant();
        }

        Favorites = favorites;
        Read = read;
        if (!LicenseAgreed)
            LicenseAgreedAt = null;

        return this;
    }
}
