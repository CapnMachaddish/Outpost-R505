using Content.Shared.Eui;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.BodyRig;

/// <summary>Which of the stored bodies and parts the admin library lists.</summary>
[Serializable, NetSerializable]
public enum BodyRigAdminFilter : byte
{
    /// <summary>What players share.</summary>
    Shared,

    /// <summary>All that is in anyone's library.</summary>
    Saved,

    /// <summary>What admins took out of the shared library.</summary>
    Unlisted,

    Blocked,
}

[Serializable, NetSerializable]
public enum BodyRigAdminAction : byte
{
    /// <summary>Takes a body or part out of the shared library for good. Those who have it keep it.</summary>
    Unlist,
    List,

    /// <summary>Takes it off everyone, and refuses it from then on.</summary>
    Block,
    Unblock,

    /// <summary>Takes all a player shares out of the shared library, and lets them share nothing more.</summary>
    Ban,
    Unban,
}

/// <summary>A body or part as the admin library lists it.</summary>
/// <param name="Owner">Whose library it is in, or who first saved it when it is in none.</param>
/// <param name="Kept">How many libraries have it.</param>
/// <param name="Worn">How many saved characters wear it.</param>
/// <param name="Banned">Whether its owner may not share anything.</param>
[Serializable, NetSerializable]
public sealed record BodyRigAdminRow(
    string Name,
    Guid Owner,
    string OwnerName,
    string Hash,
    DateTime Time,
    int Kept,
    int Worn,
    bool Shared,
    bool Unlisted,
    bool Blocked,
    bool Banned);

/// <summary>A page of the admin library, as it was asked for.</summary>
[Serializable, NetSerializable]
public sealed class BodyRigAdminEuiState : EuiStateBase
{
    public BodyRigAdminFilter Filter;
    public bool Part = true;
    public string Search = string.Empty;
    public int Page;
    public List<BodyRigAdminRow> Rows = new();

    /// <summary>Whether there is another page after this one.</summary>
    public bool More;

    /// <summary>Whether the page is still being read.</summary>
    public bool Loading;

    /// <summary>The Fluent id of what went wrong, if anything did.</summary>
    public string? Error;
}

[Serializable, NetSerializable]
public sealed class BodyRigAdminSearchMessage(BodyRigAdminFilter filter, bool part, string search, int page) : EuiMessageBase
{
    public readonly BodyRigAdminFilter Filter = filter;
    public readonly bool Part = part;

    /// <summary>Text the name, the player's name or the hash has to contain; empty for any.</summary>
    public readonly string Search = search;

    public readonly int Page = page;
}

/// <param name="player">The player a ban is about.</param>
[Serializable, NetSerializable]
public sealed class BodyRigAdminActionMessage(BodyRigAdminAction action, string hash, Guid player) : EuiMessageBase
{
    public readonly BodyRigAdminAction Action = action;
    public readonly string Hash = hash;
    public readonly Guid Player = player;
}

/// <summary>The server sends a listed body or part, blocked ones too, as <see cref="BodyRigCodec"/> encodes it.</summary>
[Serializable, NetSerializable]
public sealed class BodyRigAdminArtMessage(string hash, byte[]? data) : EuiMessageBase
{
    public readonly string Hash = hash;
    public readonly byte[]? Data = data;
}
