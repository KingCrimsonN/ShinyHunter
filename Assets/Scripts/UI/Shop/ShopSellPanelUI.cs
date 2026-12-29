/// <summary>Selling: up to everything the player has of it (all but the last tool - see ShopSellUI). Only what really left the inventory is paid for.</summary>
public class ShopSellPanelUI : ShopQuantityPanelUI
{
    protected override int MaxQuantity => Offer.maxQuantity;

    protected override string BlockedMessage => Offer.blockedMessage;

    protected override void Trade()
    {
        var offer = Offer; // the inventory's change event rebuilds the grid meanwhile
        int sold = Quantity - offer.transfer(Quantity);
        MoneyManager.Instance.AddMoney(sold * offer.unitPrice);
    }
}
