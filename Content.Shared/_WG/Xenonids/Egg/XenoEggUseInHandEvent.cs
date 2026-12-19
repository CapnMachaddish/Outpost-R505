using Robust.Shared.Serialization;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Content.Shared._WG.Xenonids.Egg;

[Serializable, NetSerializable]
public sealed partial class XenoEggUseInHandEvent : EntityEventArgs, IHandleableEvent
{
    /// <inheritdoc/>
    public bool Handled { get; set; }

    public NetEntity UsedEgg;

    public XenoEggUseInHandEvent(NetEntity usedEgg)
    {
        UsedEgg = usedEgg;
    }
}
