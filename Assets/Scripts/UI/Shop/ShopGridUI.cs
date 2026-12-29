using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

/// <summary>
/// The item list of a shop screen: one button per ShopOffer, opening the
/// quantity panel on click. ShopCatalogUI (buying) and ShopSellUI (selling) say
/// what is in it. Fully rebuilds on OnEnable and whenever the inventories they
/// listen to change (same "grid rebuilds fully on refresh" convention as every
/// other grid UI, see CLAUDE.md #8), which keeps each button's "on hand" count
/// live as things are traded.
///
/// A rebuild destroys/recreates every button, so the currently-selected item's
/// highlight is re-applied to whichever NEW button shows the same item.
/// </summary>
public abstract class ShopGridUI : MonoBehaviour
{
    [SerializeField] private Transform gridParent;
    [SerializeField] private ShopItemButtonUI itemButtonPrefab;
    [FormerlySerializedAs("purchasePanel")]
    [SerializeField] private ShopQuantityPanelUI quantityPanel;

    private readonly List<ShopItemButtonUI> spawned = new List<ShopItemButtonUI>();
    private ShopItemButtonUI selectedButton;
    private object selectedKey;

    protected abstract List<ShopOffer> GetOffers();

    /// <summary>Subscribe Rebuild to (or unsubscribe it from) whatever changes the offers.</summary>
    protected abstract void Listen(bool listen);

    protected virtual void OnEnable()
    {
        if (quantityPanel != null) quantityPanel.OnClosed += Deselect;
        Listen(true);
        Rebuild();
    }

    protected virtual void OnDisable()
    {
        if (quantityPanel != null) quantityPanel.OnClosed -= Deselect;
        Listen(false);
        Deselect();
    }

    protected virtual void Rebuild()
    {
        foreach (var button in spawned)
            if (button != null) Destroy(button.gameObject);
        spawned.Clear();
        selectedButton = null;

        foreach (var offer in GetOffers())
        {
            var button = Instantiate(itemButtonPrefab, gridParent);
            button.Set(offer, OnItemClicked);
            spawned.Add(button);

            if (offer.key.Equals(selectedKey)) Select(button);
        }
    }

    protected int OfferCount => spawned.Count;

    protected void CloseQuantityPanel()
    {
        if (quantityPanel != null) quantityPanel.Hide();
    }

    private void OnItemClicked(ShopItemButtonUI button)
    {
        Deselect();
        Select(button);
        if (quantityPanel != null) quantityPanel.Show(button.Offer);
    }

    private void Select(ShopItemButtonUI button)
    {
        selectedButton = button;
        selectedKey = button.Offer.key;
        button.SetSelected(true);
    }

    private void Deselect()
    {
        if (selectedButton != null) selectedButton.SetSelected(false);
        selectedButton = null;
        selectedKey = null;
    }
}
