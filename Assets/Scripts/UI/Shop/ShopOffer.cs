using System;
using UnityEngine;

/// <summary>
/// One line in a shop screen, for buying and selling alike: what is shown, what
/// one costs, and how to hand it over. Built by a ShopGridUI, shown by
/// ShopItemButtonUI and ShopQuantityPanelUI - neither needs to know whether it's
/// a tool, an ingredient or a critter.
/// </summary>
public class ShopOffer
{
    /// <summary>What it is (the asset, or species + rarity + double yield). The grid is rebuilt after every trade - this finds the same item again.</summary>
    public object key;

    public Sprite icon;
    public string name;
    public string description;
    /// <summary>Empty for things without a rarity.</summary>
    public string rarity;
    /// <summary>Critters only: these give double ingredients on the processing table.</summary>
    public bool doubleYield;

    public int unitPrice;
    /// <summary>How many the player has.</summary>
    public int owned;
    /// <summary>The most that can be traded at once, money aside. 0 = none, and Blocked Message says why.</summary>
    public int maxQuantity;
    public string blockedMessage;

    /// <summary>Gives (buying) or takes (selling) this many. Returns how many could NOT be moved.</summary>
    public Func<int, int> transfer;
}
