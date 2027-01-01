using Content.Shared._WG.Augments;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Augments;

// The hardware leaves a character at once, and its profile when the save comes to it, which may wait for a payment.
public sealed partial class WGAugmentSystem
{
    /// <summary>Paid-for copies a character's hardware is gone of, but that its profile still lists.</summary>
    private readonly Dictionary<(WGAugmentOwner Owner, ProtoId<WGAugmentPrototype> Id), int> _givenUp = new();

    /// <summary>Notes copies a waiting save takes off a character, so a sale that is saved before it pays nothing for them.</summary>
    private GivenUpCopies GiveUp(WGAugmentOwner owner, List<ProtoId<WGAugmentPrototype>> copies)
    {
        foreach (var id in copies)
        {
            _givenUp[(owner, id)] = _givenUp.GetValueOrDefault((owner, id)) + 1;
        }

        return new GivenUpCopies(this, owner, copies);
    }

    /// <summary>Dispose once the profile has been changed. A second time does nothing.</summary>
    private sealed class GivenUpCopies(WGAugmentSystem system, WGAugmentOwner owner, List<ProtoId<WGAugmentPrototype>> copies) : IDisposable
    {
        private bool _settled;

        public void Dispose()
        {
            if (_settled)
                return;

            _settled = true;
            foreach (var id in copies)
            {
                var left = system._givenUp.GetValueOrDefault((owner, id)) - 1;
                if (left > 0)
                    system._givenUp[(owner, id)] = left;
                else
                    system._givenUp.Remove((owner, id));
            }
        }
    }
}
