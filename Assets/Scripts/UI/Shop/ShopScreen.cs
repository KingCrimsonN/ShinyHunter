using UnityEngine;

public class ShopScreen : MonoBehaviour
{

    public void CloseShop()
    {
        if (PlayerStateManager.Instance != null && PlayerStateManager.Instance.IsFrozen)
        {
            PlayerStateManager.Instance.TryCloseCurrentPopup();
            return;
        }
    }

}
