using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// The main menu scene's own, scene-only script (nothing persistent).
///   - New Game: opens the slot menu (SaveSlotMenuUI) to pick where to start -
///     an empty slot starts right away, a taken one asks to overwrite it.
///   - Load Game: opens the same slot menu to pick a save, which loads right away.
///   - Quit exits.
/// The chosen slot is handed to the game through SaveSystem's pending request;
/// SaveManager (on the Hub's GameManagers) picks it up.
///
/// Put it on the menu's Canvas: it adds MenuNavigation there, which makes the
/// whole menu usable with mouse, keyboard and controller.
///
/// Loads the game scene directly rather than through SceneTransitionManager -
/// that is a persistent manager meant for in-game fades, and the menu needs
/// none of the persistent managers at all (the Hub scene brings its own
/// GameManagers + Overlay, which become the persistent ones). So the menu
/// scene should contain NO GameManagers instance.
/// </summary>
public class MainMenuController : MonoBehaviour
{
    [SerializeField] private string gameSceneName = SceneNames.Hub;
    [Tooltip("The save slot sub-menu, used by both New Game and Load Game.")]
    [SerializeField] private SaveSlotMenuUI slotMenu;
    [Tooltip("Optional: the Load Game button - disabled while there are no saves.")]
    [SerializeField] private UnityEngine.UI.Button loadGameButton;

    private void Awake()
    {
        if (GetComponent<MenuNavigation>() == null) gameObject.AddComponent<MenuNavigation>();
        if (slotMenu != null) slotMenu.Closed += RefreshLoadButton;
    }

    private void OnDestroy()
    {
        if (slotMenu != null) slotMenu.Closed -= RefreshLoadButton;
    }

    private void Start()
    {
        // Arriving from a game: the tablet may have left the game paused and the cursor hidden/locked.
        Time.timeScale = 1f;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        if (slotMenu != null) slotMenu.Close(); // in case it was left visible in the scene

        RefreshLoadButton();
    }

    private void RefreshLoadButton()
    {
        if (loadGameButton != null) loadGameButton.interactable = SaveSystem.MostRecentSlot() >= 0;
    }

    /// <summary>Wire to the New Game button's OnClick.</summary>
    public void NewGame()
    {
        if (slotMenu != null) slotMenu.Open(SaveSlotMenuUI.Mode.NewGame);
        else Debug.LogError("MainMenuController: no Slot Menu assigned - can't pick a slot for the new game.", this);
    }

    /// <summary>Old name of NewGame - kept so existing Start-button wiring keeps working.</summary>
    public void StartGame() => NewGame();

    /// <summary>Wire to the Load Game button's OnClick.</summary>
    public void OpenLoadGame()
    {
        if (slotMenu != null) slotMenu.Open(SaveSlotMenuUI.Mode.Load);
    }

    /// <summary>Loads the game scene. Call after SaveSystem.RequestNewGame/RequestLoad.</summary>
    public void LaunchGame()
    {
        if (!Application.CanStreamedLevelBeLoaded(gameSceneName))
        {
            Debug.LogError($"MainMenuController: scene '{gameSceneName}' can't be loaded - is it in the Build Settings?");
            return;
        }

        SceneManager.LoadScene(gameSceneName);
    }

    /// <summary>Wire to the Quit button's OnClick.</summary>
    public void QuitGame() => GameSession.Quit();
}
