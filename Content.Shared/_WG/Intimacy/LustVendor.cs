using Robust.Shared.Serialization;

namespace Content.Shared._WG.Intimacy;

/// <summary>One eligible product at its server-defined price.</summary>
[Serializable, NetSerializable]
public readonly record struct LustProduct(string Id, int Price, int Stock);

/// <summary>Private catalogue, replaced after each purchase and closed on loss of access.</summary>
[Serializable, NetSerializable]
public sealed class LustCatalogue(int token, LustProduct[] products, int cash) : EntityEventArgs
{
    public readonly int Token = token;
    public readonly LustProduct[] Products = products;
    public readonly int Cash = cash;
}

/// <summary>Only the current window may spend cash. An empty id closes it.</summary>
[Serializable, NetSerializable]
public sealed class LustOrder(int token, string id) : EntityEventArgs
{
    public readonly int Token = token;
    public readonly string Id = id;
}
