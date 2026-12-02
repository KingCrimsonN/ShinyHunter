using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// The main menu's "Saved Games" sub-menu: one row per slot (SaveSlotEntryUI),
/// Back / Rename / Load Game at the bottom, and a rename pop-up.
///
/// Two modes:
///   - Load: pick a slot with a save and load it. Opens on the most recently played one.
///   - NewGame: used when New Game finds every slot full - pick which save to
///     overwrite (the confirm button says so).
/// Starting goes through SaveSystem (RequestLoad / RequestNewGame) and then
/// MainMenuController.LaunchGame. Scene-scoped, main menu only.
/// </summary>
public class SaveSlotMenuUI : MonoBehaviour
{
    public enum Mode { Load, NewGame }

    [SerializeField] private MainMenuController menu;
    [Tooltip("What Open/Close shows and hides. Empty = this object.")]
    [SerializeField] private GameObject panelRoot;
    [Tooltip("Optional: the main menu buttons - hidden while this is open.")]
    [SerializeField] private GameObject hideWhileOpen;

    [Header("Slots (one row per slot, in order)")]
    [SerializeField] private SaveSlotEntryUI[] entries = new SaveSlotEntryUI[SaveSystem.SlotCount];

    [Header("Buttons")]
    [SerializeField] private Button backButton;
    [SerializeField] private Button renameButton;
    [SerializeField] private Button confirmButton;
    [SerializeField] private TMP_Text confirmLabel;
    [SerializeField] private string loadLabel = "LOAD GAME";
    [SerializeField] private string overwriteLabel = "OVERWRITE & START";

    [Header("Title (optional)")]
    [SerializeField] private TMP_Text titleText;
    [SerializeField] private string loadTitle = "Saved Games";
    [SerializeField] private string newGameTitle = "Choose a Slot";

    [Header("Rename pop-up")]
    [SerializeField] private GameObject renamePopup;
    [SerializeField] private TMP_InputField renameInput;
    [SerializeField] private Button renameConfirmButton;
    [SerializeField] private Button renameCancelButton;
    [SerializeField, Min(1)] private int maxNameLength = 24;

    private Mode mode;
    private int selectedSlot = -1;
    private readonly SaveSlotInfo[] infos = new SaveSlotInfo[SaveSystem.SlotCount];
    private InputAction cancelAction;

    private GameObject Root => panelRoot != null ? panelRoot : gameObject;
    public bool IsOpen => Root.activeSelf;

    private void Awake()
    {
        for (int i = 0; i < entries.Length; i++)
            if (entries[i] != null) entries[i].Bind(i, Select, DeleteSlot);

        if (backButton != null) backButton.onClick.AddListener(Close);
        if (renameButton != null) renameButton.onClick.AddListener(OpenRename);
        if (confirmButton != null) confirmButton.onClick.AddListener(Confirm);
        if (renameConfirmButton != null) renameConfirmButton.onClick.AddListener(ConfirmRename);
        if (renameCancelButton != null) renameCancelButton.onClick.AddListener(CloseRename);
        if (renameInput != null)
        {
            renameInput.characterLimit = maxNameLength;
            renameInput.onSubmit.AddListener(_ => ConfirmRename());
        }
        if (renamePopup != null) renamePopup.SetActive(false);

        // Back: Escape / gamepad B. Closes the rename pop-up first, then the menu.
        cancelAction = new InputAction("SlotMenuBack", InputActionType.Button);
        cancelAction.AddBinding("<Keyboard>/escape");
        cancelAction.AddBinding("<Gamepad>/buttonEast");
        cancelAction.performed += _ => Back();
    }

    private void OnEnable() => cancelAction?.Enable();
    private void OnDisable() => cancelAction?.Disable();
    private void OnDestroy() => cancelAction?.Dispose();

    // ---------------- Open / Close ----------------

    public void OpenLoad() => Open(Mode.Load);

    public void Open(Mode openMode)
    {
        mode = openMode;
        if (hideWhileOpen != null) hideWhileOpen.SetActive(false);
        Root.SetActive(true);
        CloseRename();

        RefreshInfos();
        selectedSlot = mode == Mode.Load ? SaveSystem.MostRecentSlot() : OldestSlot();
        if (selectedSlot < 0) selectedSlot = 0;

        if (titleText != null) titleText.text = mode == Mode.Load ? loadTitle : newGameTitle;
        if (confirmLabel != null) confirmLabel.text = mode == Mode.Load ? loadLabel : overwriteLabel;

        Refresh();
        var entry = EntryFor(selectedSlot);
        if (entry != null && entry.SelectButton != null) entry.SelectButton.Select(); // keyboard/gamepad start here
    }

    public void Close()
    {
        CloseRename();
        Root.SetActive(false);
        if (hideWhileOpen != null) hideWhileOpen.SetActive(true);
    }

    private void Back()
    {
        if (renamePopup != null && renamePopup.activeSelf) CloseRename();
        else if (IsOpen) Close();
    }

    // ---------------- Slots ----------------

    private void RefreshInfos()
    {
        for (int i = 0; i < infos.Length; i++) infos[i] = SaveSystem.GetSlotInfo(i);
    }

    private void Refresh()
    {
        for (int i = 0; i < entries.Length; i++)
            if (entries[i] != null) entries[i].Show(i < infos.Length ? infos[i] : null, i == selectedSlot);

        bool hasSave = SaveSystem.IsValidSlot(selectedSlot) && infos[selectedSlot] != null;
        if (renameButton != null) renameButton.interactable = hasSave;
        if (confirmButton != null) confirmButton.interactable = mode == Mode.NewGame ? SaveSystem.IsValidSlot(selectedSlot) : hasSave;
    }

    private void Select(int slot)
    {
        if (selectedSlot == slot) return;
        selectedSlot = slot;
        Refresh();
    }

    private void DeleteSlot(int slot)
    {
        SaveSystem.DeleteSlot(slot);
        RefreshInfos();
        Refresh();
    }

    private void Confirm()
    {
        if (!SaveSystem.IsValidSlot(selectedSlot)) return;

        if (mode == Mode.Load)
        {
            if (infos[selectedSlot] == null) return;
            SaveSystem.RequestLoad(selectedSlot);
        }
        else
        {
            SaveSystem.RequestNewGame(selectedSlot); // the old save is replaced by the new game's first save
        }

        if (menu != null) menu.LaunchGame();
    }

    /// <summary>For New Game with every slot full: suggest the one played longest ago.</summary>
    private int OldestSlot()
    {
        int best = -1;
        long bestTicks = long.MaxValue;
        for (int i = 0; i < infos.Length; i++)
            if (infos[i] != null && infos[i].lastPlayedTicks < bestTicks) { bestTicks = infos[i].lastPlayedTicks; best = i; }
        return best;
    }

    private SaveSlotEntryUI EntryFor(int slot) => slot >= 0 && slot < entries.Length ? entries[slot] : null;

    // ---------------- Rename ----------------

    private void OpenRename()
    {
        if (renamePopup == null || !SaveSystem.IsValidSlot(selectedSlot) || infos[selectedSlot] == null) return;

        renamePopup.SetActive(true);
        if (renameInput != null)
        {
            renameInput.text = infos[selectedSlot].DisplayName;
            renameInput.Select();
            renameInput.ActivateInputField();
        }
    }

    private void ConfirmRename()
    {
        if (renamePopup == null || !renamePopup.activeSelf) return;

        string newName = renameInput != null ? renameInput.text.Trim() : string.Empty;
        if (newName.Length > maxNameLength) newName = newName.Substring(0, maxNameLength);
        SaveSystem.RenameSlot(selectedSlot, newName == SaveSystem.DefaultSlotName(selectedSlot) ? string.Empty : newName);

        CloseRename();
        RefreshInfos();
        Refresh();
    }

    private void CloseRename()
    {
        if (renamePopup != null) renamePopup.SetActive(false);
        var entry = EntryFor(selectedSlot);
        if (entry != null && entry.SelectButton != null && IsOpen) entry.SelectButton.Select();
    }
}
