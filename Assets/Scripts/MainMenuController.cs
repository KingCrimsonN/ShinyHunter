using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// The main menu scene's own, scene-only script (nothing persistent).
///   - New Game: starts a fresh game in the first EMPTY save slot. With every
///     slot full it opens the slot menu to pick one to overwrite.
///   - Load Game: opens the slot menu (SaveSlotMenuUI).
///   - Quit exits.
/// The chosen slot is handed to the game through SaveSystem's pending request;
/// SaveManager (on the Hub's GameManagers) picks it up.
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
    [Tooltip("The Saved Games sub-menu.")]
    [SerializeField] private SaveSlotMenuUI slotMenu;
    [Tooltip("Optional: the Load Game button - disabled while there are no saves.")]
    [SerializeField] private UnityEngine.UI.Button loadGameButton;

    private void Start()
    {
        // Arriving from a game: the tablet may have left the game paused and the cursor hidden/locked.
        Time.timeScale = 1f;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        if (loadGameButton != null) loadGameButton.interactable = SaveSystem.MostRecentSlot() >= 0;
    }

    /// <summary>Wire to the New Game button's OnClick.</summary>
    public void NewGame()
    {
        int slot = SaveSystem.FirstEmptySlot();
        if (slot >= 0)
        {
            SaveSystem.RequestNewGame(slot);
            LaunchGame();
            return;
        }

        // Every slot is used: let the player choose which one the new game replaces.
        if (slotMenu != null) slotMenu.Open(SaveSlotMenuUI.Mode.NewGame);
        else Debug.LogWarning("MainMenuController: all save slots are full and no Slot Menu is assigned.");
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
