using System.Collections.Generic;
using UnityEngine;

/// <summary>One purchasable line in the shop's catalog: which tool, and its per-unit price.</summary>
[System.Serializable]
public class ShopItemEntry
{
    public ToolData item;
    public int pricePerUnit;
}

/// <summary>The buying screen's list: a fixed catalog of tools and their prices. Tools are sold back for a share of these (ShopSellUI).</summary>
public class ShopCatalogUI : ShopGridUI
{
    [SerializeField] private List<ShopItemEntry> catalog = new List<ShopItemEntry>();

    /// <summary>What one costs here. False if it isn't sold.</summary>
    public bool TryGetPrice(ToolData tool, out int price)
    {
        foreach (var entry in catalog)
        {
            if (entry.item != tool) continue;
            price = entry.pricePerUnit;
            return true;
        }
        price = 0;
        return false;
    }

    protected override void Listen(bool listen)
    {
        var tools = ToolInventoryManager.Instance;
        if (tools == null) return;
        if (listen) tools.OnInventoryChanged += Rebuild;
        else tools.OnInventoryChanged -= Rebuild;
    }

    protected override List<ShopOffer> GetOffers()
    {
        var tools = ToolInventoryManager.Instance;
        var offers = new List<ShopOffer>();
        foreach (var entry in catalog)
        {
            var item = entry.item;
            if (item == null) continue;

            offers.Add(new ShopOffer
            {
                key = item,
                icon = item.icon,
                name = item.DisplayName,
                description = item.DisplayDescription,
                unitPrice = entry.pricePerUnit,
                owned = tools != null ? tools.GetTotalCount(item) : 0,
                maxQuantity = Mathf.Max(1, item.maxStack),
                transfer = amount => ToolInventoryManager.Instance.AddTool(item, amount),
            });
        }
        return offers;
    }
}
