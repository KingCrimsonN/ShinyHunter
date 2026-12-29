using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The selling screen's list: what the player has, one category at a time
/// (critters, ingredients, tools), each with its tab button. Prices come from
/// SellPriceConfig; tools go for a share of what the shop asks for them.
///
/// Critters are always grouped by species and rarity here, with the double-yield
/// ones on a line of their own (marked), so they are never sold by accident.
///
/// The last tool can't be sold: Auntie gives free dolls to a player who has
/// none, so selling them all would be free money, over and over.
/// </summary>
public class ShopSellUI : ShopGridUI
{
    public enum Category { Critters, Ingredients, Tools }

    [Serializable]
    public class Tab
    {
        public Category category;
        public Button button;
        [Tooltip("Optional: shown on the open category's tab.")]
        public GameObject selectedMark;
    }

    [Header("Selling")]
    [SerializeField] private SellPriceConfig prices;
    [Tooltip("The buying screen's list: tools are sold for a share of the prices in it. A tool that isn't in it can't be sold.")]
    [SerializeField] private ShopCatalogUI catalog;
    [SerializeField] private Tab[] tabs;
    [Tooltip("Optional: says there is nothing to sell in this category.")]
    [SerializeField] private TMP_Text emptyText;

    private Category current;

    private void Awake()
    {
        foreach (var tab in tabs)
        {
            var category = tab.category;
            if (tab.button != null) tab.button.onClick.AddListener(() => ShowCategory(category));
        }
    }

    protected override void OnEnable()
    {
        current = Category.Critters; // always opens on the critters
        base.OnEnable();
    }

    public void ShowCategory(Category category)
    {
        if (category == current) return;
        CloseQuantityPanel();
        current = category;
        Rebuild();
    }

    protected override void Listen(bool listen)
    {
        var critters = InventoryManager.Instance;
        var ingredients = ResourceInventoryManager.Instance;
        var tools = ToolInventoryManager.Instance;
        if (listen)
        {
            if (critters != null) critters.OnInventoryChanged += Rebuild;
            if (ingredients != null) ingredients.OnInventoryChanged += Rebuild;
            if (tools != null) tools.OnInventoryChanged += Rebuild;
        }
        else
        {
            if (critters != null) critters.OnInventoryChanged -= Rebuild;
            if (ingredients != null) ingredients.OnInventoryChanged -= Rebuild;
            if (tools != null) tools.OnInventoryChanged -= Rebuild;
        }
    }

    protected override void Rebuild()
    {
        base.Rebuild();

        foreach (var tab in tabs)
            if (tab.selectedMark != null) tab.selectedMark.SetActive(tab.category == current);
        if (emptyText != null) emptyText.text = OfferCount == 0 ? GameTexts.NothingToSell : string.Empty;
    }

    // ---------------- Offers ----------------

    protected override List<ShopOffer> GetOffers()
    {
        var offers = new List<ShopOffer>();
        if (prices == null)
        {
            Debug.LogError("ShopSellUI: no Sell Price Config assigned - nothing can be sold.", this);
            return offers;
        }

        switch (current)
        {
            case Category.Critters: AddCritters(offers); break;
            case Category.Ingredients: AddIngredients(offers); break;
            case Category.Tools: AddTools(offers); break;
        }
        return offers;
    }

    private void AddCritters(List<ShopOffer> offers)
    {
        foreach (var stack in CritterStack.Build(InventoryManager.Instance.Critters, grouped: true))
        {
            AddCritters(offers, stack, doubleYield: false);
            AddCritters(offers, stack, doubleYield: true);
        }
    }

    /// <summary>One line for the plain or the double-yield critters of a stack, if it has any.</summary>
    private void AddCritters(List<ShopOffer> offers, CritterStack stack, bool doubleYield)
    {
        var critters = new List<CapturedCritter>();
        foreach (var critter in stack.Critters)
            if (critter.doubleYield == doubleYield) critters.Add(critter);
        if (critters.Count == 0) return;

        offers.Add(new ShopOffer
        {
            key = (stack.Species, stack.Rarity, doubleYield),
            icon = stack.Species.GetIcon(stack.Rarity),
            name = stack.Species.DisplayName,
            description = stack.Species.DisplayDescription,
            rarity = GameTexts.Rarity(stack.Rarity),
            doubleYield = doubleYield,
            unitPrice = prices.GetCritterPrice(stack.Rarity),
            owned = critters.Count,
            maxQuantity = critters.Count,
            transfer = amount =>
            {
                var sold = critters.GetRange(0, Mathf.Min(amount, critters.Count));
                InventoryManager.Instance.RemoveCritters(sold);
                return amount - sold.Count;
            },
        });
    }

    private void AddIngredients(List<ShopOffer> offers)
    {
        var inventory = ResourceInventoryManager.Instance;
        foreach (var ingredient in inventory.GetOrderedEntries())
        {
            int owned = inventory.GetCount(ingredient);
            offers.Add(new ShopOffer
            {
                key = ingredient,
                icon = ingredient.icon,
                name = ingredient.DisplayName,
                description = ingredient.DisplayDescription,
                rarity = GameTexts.Rarity(ingredient.rarity),
                unitPrice = prices.GetIngredientPrice(ingredient.rarity),
                owned = owned,
                maxQuantity = owned,
                transfer = amount =>
                {
                    ResourceInventoryManager.Instance.RemoveResource(ingredient, amount);
                    return 0;
                },
            });
        }
    }

    private void AddTools(List<ShopOffer> offers)
    {
        if (catalog == null)
        {
            Debug.LogError("ShopSellUI: no Catalog assigned - tools have no price.", this);
            return;
        }

        var inventory = ToolInventoryManager.Instance;
        int sellable = inventory.GetTotalOfAllTools() - 1; // the last one stays - see the class comment
        var listed = new HashSet<ToolData>();
        foreach (var slot in inventory.Slots)
        {
            var tool = slot.data;
            if (tool == null || !catalog.TryGetPrice(tool, out int buyPrice) || !listed.Add(tool)) continue;

            int owned = inventory.GetTotalCount(tool);
            offers.Add(new ShopOffer
            {
                key = tool,
                icon = tool.icon,
                name = tool.DisplayName,
                description = tool.DisplayDescription,
                unitPrice = prices.GetToolPrice(buyPrice),
                owned = owned,
                maxQuantity = Mathf.Min(owned, sellable),
                blockedMessage = GameTexts.KeepOneTool,
                transfer = amount => ToolInventoryManager.Instance.RemoveTool(tool, amount),
            });
        }
    }
}
