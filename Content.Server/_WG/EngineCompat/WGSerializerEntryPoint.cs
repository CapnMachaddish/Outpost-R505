using Robust.Shared.ContentPack;
using Robust.Shared.Serialization;

namespace Content.Server._WG.EngineCompat;

/// <summary>Has the server read a NaN from a client as 0, since NaN passes range checks. Set before the serializer starts.</summary>
public sealed class WGSerializerEntryPoint : GameServer
{
    public override void PreInit()
    {
        IoCManager.Resolve<IRobustSerializer>().FloatFlags = SerializerFloatFlags.RemoveReadNan;
    }
}
