using UnityEngine;

/// <summary>
/// The shop's open/close: two screens, one for buying and one for selling. It
/// isn't interacted with directly: the shopkeeper's dialogue opens it (Virgil's
/// NPCDialogueTrigger actions "OpenShop" -> Open, "OpenSell" -> OpenSell). It used to be an IInteractable on the same object as
/// Virgil, and Interactor only ever takes the FIRST IInteractable it finds -
/// so which of the two answered E depended on component order.
///
/// Escape used to be handled here directly (its own Update() checking
/// Input.GetKeyDown(KeyCode.Escape)) - removed. UIManager's Escape handling
/// is now the single place that decides what Escape does; it calls
/// PlayerStateManager.TryCloseCurrentPopup(), which invokes whatever's
/// registered - see the Freeze(CloseShop) call below. Having both this and
/// UIManager listening for the same keypress raced (no defined order for
/// two separate Update() calls), which is what let closing the shop also
/// pop the tablet's Settings page open on the same press. See decision log.
/// </summary>
public class Shop : MonoBehaviour
{
    [Tooltip("The buying screen.")]
    public GameObject shopUI;
    [Tooltip("The selling screen (with a ShopSellUI list).")]
    [SerializeField] private GameObject sellUI;

    public bool IsOpen => IsShown(shopUI) || IsShown(sellUI);

    private static bool IsShown(GameObject screen) => screen != null && screen.activeSelf;

    // UIManager is persistent and lives on the shared Overlay - always go
    // through Instance rather than caching a FindFirstObjectByType result,
    // which can grab a duplicate Overlay that's about to be destroyed.
    private static void SetExtraOpened(bool value)
    {
        if (UIManager.Instance != null) UIManager.Instance.extraOpened = value;
    }

    /// <summary>Opens the buying screen and freezes the player (Escape closes it). From the selling screen it switches over.</summary>
    public void Open() => Show(shopUI);

    /// <summary>The same for the selling screen.</summary>
    public void OpenSell() => Show(sellUI);

    private void Show(GameObject screen)
    {
        if (screen == null)
        {
            Debug.LogWarning("Shop: that screen isn't assigned.", this);
            return;
        }
        if (IsShown(screen)) return;

        HideScreens();
        SetExtraOpened(true);
        screen.SetActive(true);
        PlayerStateManager.Instance.Freeze(CloseShop);
        TutorialManager.TryShow(TutorialTopic.Shop);
    }

    public void CloseShop()
    {
        if (!IsOpen) return;
        HideScreens();
        SetExtraOpened(false);
        PlayerStateManager.Instance.Unfreeze();
    }

    private void HideScreens()
    {
        if (shopUI != null) shopUI.SetActive(false);
        if (sellUI != null) sellUI.SetActive(false);
    }
}
