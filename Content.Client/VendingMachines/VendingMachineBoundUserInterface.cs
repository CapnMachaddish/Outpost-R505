using Content.Client.UserInterface.Controls;
using Content.Client.VendingMachines.UI;
using Content.Shared.VendingMachines;
using Robust.Client.UserInterface;
using Robust.Shared.Input;
using System.Linq;
using Content.Client._Mono.Economy;
// WOLFGATE(EngineCompat) START: Engine v291 serialization generation cannot use a namespace named Component.
// using Content.Shared._Mono.Economy.Component; // Mono
using Content.Shared._Mono.Economy.Components; // Mono
// WOLFGATE END
using Robust.Client.GameObjects;
using Content.Shared._NF.Bank.Components; // Frontier
using Content.Shared.Containers.ItemSlots; // Frontier
using Content.Shared.Stacks; // Frontier
// WOLFGATE(Gags): expose prototype defaults for eligible vending items
using Content.Client._WG.Gags;
using Robust.Shared.Prototypes;

namespace Content.Client.VendingMachines
{
    // WOLFGATE(ShipCommand): partial, for the viewer's own prices in _WG/ShipCommand
    public sealed partial class VendingMachineBoundUserInterface : BoundUserInterface
    {
        [Dependency] private CreditReceiverSystem _credit = default!; // Mono
        // WOLFGATE(Gags) START: apply the selected vendor colour options
        [Dependency] private WGGagsSystem _gags = default!;
        private VendingMachineInventoryEntry? _recolorEntry;
        // WOLFGATE END

        [ViewVariables]
        private VendingMachineMenu? _menu;

        [ViewVariables]
        private List<VendingMachineInventoryEntry> _cachedInventory = new();

        // Frontier: market price modifier & balance
        private UserInterfaceSystem _uiSystem = default!;
        private ItemSlotsSystem _itemSlots = default!;

        [ViewVariables]
        private float _mod = 1f;
        [ViewVariables]
        private int _balance = 0;
        [ViewVariables]
        private int _cashSlotBalance = 0;
        // End Frontier
        [ViewVariables]
        private bool _requiresCash; // mono

        public VendingMachineBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey)
        {
        }

        protected override void Open()
        {
            base.Open();

            // Frontier: state, market modifier, balance status
            _uiSystem = EntMan.System<UserInterfaceSystem>();
            _itemSlots = EntMan.System<ItemSlotsSystem>();

            if (EntMan.TryGetComponent<MarketModifierComponent>(Owner, out var market))
                _mod = market.Mod;
            // End Frontier

            _menu = this.CreateWindowCenteredLeft<VendingMachineMenu>();
            // Frontier: no exceptions
            if (EntMan.TryGetComponent(Owner, out MetaDataComponent? meta))
                _menu.Title = meta.EntityName;
            else
                _menu.Title = Loc.GetString("vending-machine-nf-fallback-title");
            // End Frontier: no exceptions
            _menu.OnItemSelected += OnItemSelected;
            // WOLFGATE(Gags): recolouring requires explicit confirmation before purchase
            _menu.OnRecolorConfirmed += OnRecolorConfirmed;
            _menu.WgVendor = Owner; // WOLFGATE(TradeGoods): the menu reads the vendor's live trade-good prices
            Update();
        }

        public override void Update()
        {
            // WOLFGATE: skip updates queued before Open(), _uiSystem is still null and the NRE crashes state handling
            // The engine lists a BUI as open a tick before it calls Open(), so vending/cash state can land in between.
            if (!IsOpened)
                return;

            var system = EntMan.System<VendingMachineSystem>();
            _cachedInventory = system.GetAllInventory(Owner);

            // Frontier: state, market modifier, balance status
            var uiUsers = _uiSystem.GetActors(Owner, UiKey);
            foreach (var uiUser in uiUsers)
            {
                if (EntMan.TryGetComponent<BankAccountComponent>(uiUser, out var bank))
                    _balance = bank.Balance;
            }
            if (EntMan.TryGetComponent<VendingMachineComponent>(Owner, out var vendingMachine) // Mono start - Separation of Cash from VendingMachineComp
                && EntMan.TryGetComponent<CreditReceiverComponent>(Owner, out var creditReceiver))
            {
                _credit.TryGetCash(Owner, out _, out var cash);
                _cashSlotBalance = cash;
                _requiresCash = vendingMachine.RequiresCash; // Mono end - Separation of Cash from VendingMachineComp
            }
            else
            {
                _cashSlotBalance = 0;
            }
            // End Frontier

            _menu?.Populate(_cachedInventory, _mod, _balance, _cashSlotBalance, _requiresCash); // Frontier: add _balance, mono: add _cashSlotBalance and _requiresCash (for ironman characters)
            WgRequestTerms(); // WOLFGATE(ShipCommand): ask what the viewer pays here, which may differ from the list
        }

        private void OnItemSelected(GUIBoundKeyEventArgs args, ListData data)
        {
            if (args.Function != EngineKeyFunctions.UIClick)
                return;

            if (data is not VendorItemsListData { ItemIndex: var itemIndex })
                return;

            if (_cachedInventory.Count == 0)
                return;

            var selectedItem = _cachedInventory.ElementAtOrDefault(itemIndex);

            if (selectedItem == null)
                return;

            // WOLFGATE(Gags) START: stop at a colour editor for recolourable products in enabled machines
            if (EntMan.TryGetComponent<VendingMachineComponent>(Owner, out var vending) &&
                vending.CanRecolor &&
                _gags.DefaultColors(new EntProtoId(selectedItem.ID)) is { } defaults)
            {
                _recolorEntry = selectedItem;
                _menu?.ShowRecolorItem(
                    data is VendorItemsListData { ItemText: var itemName } ? itemName : selectedItem.ID,
                    selectedItem.ID,
                    defaults);
                return;
            }

            _recolorEntry = null;
            _menu?.HideRecolorItem();
            // WOLFGATE END
            SendMessage(new VendingMachineEjectMessage(selectedItem.Type, selectedItem.ID));
        }

        // WOLFGATE(Gags) START: buy the item with the editor's final colours
        private void OnRecolorConfirmed(List<Color>? colors)
        {
            if (_recolorEntry is not { } entry)
                return;

            SendMessage(new VendingMachineEjectMessage(entry.Type, entry.ID, colors));
            _recolorEntry = null;
            _menu?.HideRecolorItem();
        }
        // WOLFGATE END

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (!disposing)
                return;

            if (_menu == null)
                return;

            _menu.OnItemSelected -= OnItemSelected;
            // WOLFGATE(Gags): release the recolour purchase handler
            _menu.OnRecolorConfirmed -= OnRecolorConfirmed;
            _menu.OnClose -= Close;
            _menu.Dispose();
        }
    }
}
