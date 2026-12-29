using System;
using TMPro;
using UnityEngine;
using UnityEngine.Serialization;
using UnityEngine.UI;

/// <summary>
/// The panel shown after clicking an item in a shop screen: the item, a quantity
/// selector, the total, and the button that closes the deal. Buying
/// (ShopPurchasePanelUI) and selling (ShopSellPanelUI) only differ in the limit
/// and in what the deal does.
/// </summary>
public abstract class ShopQuantityPanelUI : MonoBehaviour
{
    [SerializeField] private GameObject panelRoot;
    [SerializeField] private Image icon;
    [SerializeField] private TMP_Text nameText;
    [Tooltip("Optional: the rarity of a critter or ingredient (empty for tools).")]
    [SerializeField] private TMP_Text rarityText;
    [SerializeField] private TMP_Text quantityText;
    [FormerlySerializedAs("totalCostText")]
    [SerializeField] private TMP_Text totalText;
    [SerializeField] private TMP_Text descriptionText;

    [Header("Quantity buttons (hold-to-accelerate)")]
    [SerializeField] private HoldButtonUI increaseHold;
    [SerializeField] private HoldButtonUI decreaseHold;

    [Tooltip("The Purchase / Sell button. The E key does the same.")]
    [FormerlySerializedAs("purchaseButton")]
    [SerializeField] private Button confirmButton;
    [SerializeField] private Button cancelButton;
    [Tooltip("Why the deal can't be made (not enough money, last doll...).")]
    [SerializeField] private TMP_Text feedbackText;

    [Header("Money display (shop screen total, shown top-right)")]
    [SerializeField] private ShopMoneyDisplayUI moneyDisplay;
    [SerializeField] private Animator shopKeeperPortrait;

    protected ShopOffer Offer { get; private set; }
    protected int Quantity { get; private set; } = 1;

    /// <summary>Fires whenever this panel closes - ShopGridUI uses this to drop the item button's persistent selection highlight.</summary>
    public event Action OnClosed;

    /// <summary>The most that can be traded right now; 0 = the deal can't be made.</summary>
    protected abstract int MaxQuantity { get; }

    /// <summary>Shown when Max Quantity is 0.</summary>
    protected abstract string BlockedMessage { get; }

    /// <summary>Moves the goods and the money, for Quantity of Offer.</summary>
    protected abstract void Trade();

    private void Awake()
    {
        if (panelRoot != null) panelRoot.SetActive(false);

        if (increaseHold != null) increaseHold.OnRepeat += () => ChangeQuantity(1);
        if (decreaseHold != null) decreaseHold.OnRepeat += () => ChangeQuantity(-1);
        if (confirmButton != null) confirmButton.onClick.AddListener(Confirm);
        if (cancelButton != null) cancelButton.onClick.AddListener(Hide);
    }

    private void Update()
    {
        if (Input.GetKeyDown(KeyCode.E)) Confirm();
    }

    public void Show(ShopOffer offer)
    {
        Offer = offer;
        Quantity = 1;

        if (icon != null) icon.sprite = offer.icon;
        if (nameText != null) nameText.text = offer.name;
        if (rarityText != null) rarityText.text = offer.rarity ?? string.Empty;
        if (descriptionText != null) descriptionText.text = offer.description;
        ShowFeedback(MaxQuantity > 0 ? string.Empty : BlockedMessage);

        RefreshDisplay();

        if (panelRoot != null) panelRoot.SetActive(true);
    }

    /// <summary>Wire to a Cancel button's OnClick - also called internally once a deal completes.</summary>
    public void Hide()
    {
        if (panelRoot != null) panelRoot.SetActive(false);
        Offer = null;
        OnClosed?.Invoke();
    }

    /// <summary>
    /// Covers closing the WHOLE screen (Shop deactivating it, which this object
    /// is a descendant of) rather than just this panel - Hide() only runs for
    /// the normal cancel/deal path, where panelRoot toggles but this component's
    /// own object stays active, so that path alone wouldn't catch "the whole
    /// shop just closed while this panel was open". Firing OnClosed again if
    /// Hide() already ran is harmless. See decision log.
    /// </summary>
    private void OnDisable()
    {
        Offer = null;
        OnClosed?.Invoke();
    }

    private void ChangeQuantity(int delta)
    {
        if (Offer == null) return;
        Quantity += delta;
        RefreshDisplay();
    }

    /// <summary>Clamps the quantity (what is possible can change while the panel is open) and shows it. The selector has no 0: if nothing can be traded, the button is disabled instead.</summary>
    private void RefreshDisplay()
    {
        int max = MaxQuantity;
        Quantity = Mathf.Clamp(Quantity, 1, Mathf.Max(1, max));

        if (quantityText != null) quantityText.text = Quantity.ToString();
        if (totalText != null) totalText.text = (Quantity * Offer.unitPrice).ToString("N0");
        if (confirmButton != null) confirmButton.interactable = max > 0;
    }

    private void Confirm()
    {
        if (Offer == null) return;
        if (Quantity > MaxQuantity)
        {
            ShowFeedback(BlockedMessage);
            return;
        }

        int moneyBefore = MoneyManager.Instance.GetCurrentMoney();
        Trade();

        if (shopKeeperPortrait != null) shopKeeperPortrait.SetTrigger("buy");
        if (moneyDisplay != null) moneyDisplay.AnimateFrom(moneyBefore);
        Hide();
    }

    protected void ShowFeedback(string text)
    {
        if (feedbackText != null) feedbackText.text = text;
    }
}
