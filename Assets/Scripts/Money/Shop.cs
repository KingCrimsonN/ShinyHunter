using UnityEngine;

/// <summary>
/// The shop popup's open/close. It isn't interacted with directly: the
/// shopkeeper's dialogue opens it (Virgil's NPCDialogueTrigger action
/// "OpenShop" -> Open). It used to be an IInteractable on the same object as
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
    public GameObject shopUI;

    public bool IsOpen => shopUI != null && shopUI.activeSelf;

    // UIManager is persistent and lives on the shared Overlay - always go
    // through Instance rather than caching a FindFirstObjectByType result,
    // which can grab a duplicate Overlay that's about to be destroyed.
    private static void SetExtraOpened(bool value)
    {
        if (UIManager.Instance != null) UIManager.Instance.extraOpened = value;
    }

    /// <summary>Opens the shop and freezes the player (Escape closes it). Does nothing if it's already open.</summary>
    public void Open()
    {
        if (shopUI == null || IsOpen) return;

        SetExtraOpened(true);
        shopUI.SetActive(true);
        PlayerStateManager.Instance.Freeze(CloseShop);
    }

    public void CloseShop()
    {
        if (shopUI != null)
        {
            SetExtraOpened(false);
            shopUI.SetActive(false);
            PlayerStateManager.Instance.Unfreeze();
        }
    }
}
