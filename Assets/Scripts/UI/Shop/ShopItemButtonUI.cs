using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using TMPro;

/// <summary>One grid cell in a shop screen: icon, name, price per unit, how many the player has. Click opens the quantity panel and stays highlighted while it's open; hover shows a separate highlight.</summary>
public class ShopItemButtonUI : MonoBehaviour, IPointerClickHandler, IPointerEnterHandler, IPointerExitHandler
{
    [SerializeField] private Image icon;
    [SerializeField] private TMP_Text nameText;
    [Tooltip("Optional: the rarity of a critter or ingredient (empty for tools).")]
    [SerializeField] private TMP_Text rarityText;
    [Tooltip("Optional: shown on critters that give double ingredients.")]
    [SerializeField] private GameObject doubleYieldMark;
    [SerializeField] private TMP_Text priceText;
    [SerializeField] private GameObject hoverHighlight;
    [SerializeField] private TMP_Text onHandText;
    [Tooltip("Stays active while this item's quantity panel is open - separate from hoverHighlight, which is only active while the cursor is directly over the button.")]
    [SerializeField] private GameObject selectedHighlight;

    private Action<ShopItemButtonUI> onClicked;

    public ShopOffer Offer { get; private set; }

    public void Set(ShopOffer offer, Action<ShopItemButtonUI> onClicked)
    {
        Offer = offer;
        this.onClicked = onClicked;

        if (icon != null) icon.sprite = offer.icon;
        if (nameText != null) nameText.text = offer.name;
        if (rarityText != null) rarityText.text = offer.rarity ?? string.Empty;
        if (doubleYieldMark != null) doubleYieldMark.SetActive(offer.doubleYield);
        if (priceText != null) priceText.text = offer.unitPrice.ToString("N0");
        if (onHandText != null) onHandText.text = offer.owned > 0 ? offer.owned.ToString() : string.Empty;

        if (hoverHighlight != null) hoverHighlight.SetActive(false);
        SetSelected(false); // ShopGridUI re-applies this right after Set() if this item's panel is open
    }

    public void SetSelected(bool selected)
    {
        if (selectedHighlight != null) selectedHighlight.SetActive(selected);
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        onClicked?.Invoke(this);
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        if (hoverHighlight != null) hoverHighlight.SetActive(true);
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        if (hoverHighlight != null) hoverHighlight.SetActive(false);
    }
}
