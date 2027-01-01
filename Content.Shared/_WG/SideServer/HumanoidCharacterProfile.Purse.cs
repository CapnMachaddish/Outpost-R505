using Content.Shared._WG.SideServer;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.SideServer
{
    /// <summary>Where a character's balance is kept.</summary>
    [Serializable, NetSerializable]
    public enum WGPurse : byte
    {
        /// <summary>The character's bank.</summary>
        Bank,

        /// <summary>A wallet that belongs to one side server.</summary>
        Wallet,

        /// <summary>Nowhere: the balance is a figure that is always enough and never saved.</summary>
        None,
    }

    public static class WGPurseRules
    {
        /// <summary>The balance shown where money doesn't count.</summary>
        public const int Plenty = 999_999_999;

        /// <summary>Which money a side server uses. A word nobody knows means none, so a typing error can't reach a bank.</summary>
        public static WGPurse Parse(string mode)
        {
            return mode.Trim().ToLowerInvariant() switch
            {
                "shared" => WGPurse.Bank,
                "separate" => WGPurse.Wallet,
                _ => WGPurse.None,
            };
        }
    }
}

namespace Content.Shared.Preferences
{
    public sealed partial class HumanoidCharacterProfile
    {
        /// <summary>
        /// Which purse <see cref="BankBalance"/> is the balance of. It is saved back there and nowhere else, also after
        /// the server has gone over to another kind of money. Set by the server alone.
        /// </summary>
        public WGPurse Purse { get; private set; }

        /// <summary>The character with the balance of a purse.</summary>
        public HumanoidCharacterProfile WithPurse(WGPurse purse, int balance)
        {
            return new(this) { Purse = purse, BankBalance = balance };
        }
    }
}
