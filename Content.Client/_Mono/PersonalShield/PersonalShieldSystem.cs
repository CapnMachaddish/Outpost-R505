using Robust.Client.Graphics;

namespace Content.Client._Mono.PersonalShield;

public sealed partial class PersonalShieldSystem : EntitySystem
{
    [Dependency] private IOverlayManager _overlayMan = default!;

    public override void Initialize()
    {
        base.Initialize();
        // WOLFGATE(EnergyShield) START: the hex skin on the wearer's sprite replaces the bubble overlay
        // _overlayMan.AddOverlay(new PersonalShieldOverlay());
        // WOLFGATE END
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _overlayMan.RemoveOverlay<PersonalShieldOverlay>();
    }
}
