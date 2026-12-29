using UnityEngine;

/// <summary>
/// Buying: never more than the player can pay for - the selector simply stops at
/// the affordable amount. If the inventory can't fit everything (e.g. slots
/// full), the unfit portion is automatically refunded - the player should never
/// pay for items they didn't actually receive.
/// </summary>
public class ShopPurchasePanelUI : ShopQuantityPanelUI
{
    protected override int MaxQuantity
    {
        get
        {
            if (Offer.unitPrice <= 0) return Offer.maxQuantity; // free item - nothing to afford
            return Mathf.Min(MoneyManager.Instance.GetCurrentMoney() / Offer.unitPrice, Offer.maxQuantity);
        }
    }

    protected override string BlockedMessage => GameTexts.NotEnoughMoney;

    protected override void Trade()
    {
        if (!MoneyManager.Instance.TrySpendMoney(Quantity * Offer.unitPrice)) return;

        int leftover = Offer.transfer(Quantity);
        if (leftover <= 0) return;

        MoneyManager.Instance.AddMoney(leftover * Offer.unitPrice);
        ShowFeedback(GameTexts.InventoryFullRefund(leftover));
    }
}
