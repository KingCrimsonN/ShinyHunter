using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// The main menu's save slot sub-menu: one row per slot (SaveSlotEntryUI).
/// Choosing a row - a click, or Submit (Enter / gamepad A) on the focused one -
/// acts right away:
///   - Load: loads that save. Empty rows can't be chosen. Opens on the most
///     recently played slot.
///   - NewGame: an empty slot starts immediately; a taken one first asks to
///     overwrite it (overwrite prompt). Opens on the first empty slot.
/// Right from a row goes to its hold-to-delete button, Escape / gamepad B back.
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

    [Header("Title (optional)")]
    [SerializeField] private TMP_Text titleText;
    [SerializeField] private string loadTitle = "Saved Games";
    [SerializeField] private string newGameTitle = "Choose a Slot";

    [SerializeField, HideInInspector] private TextLinks textLinks = new TextLinks();

    [Header("Overwrite prompt (New Game on a taken slot)")]
    [Tooltip("Shown on top of the slots. Give it a full-screen background Image so the rows behind can't be clicked.")]
    [SerializeField] private GameObject overwritePrompt;
    [Tooltip("Optional: the question. {0} = slot name.")]
    [SerializeField] private TMP_Text overwriteText;
    [SerializeField, TextArea] private string overwriteFormat = "Overwrite {0}?\nIts progress will be lost.";
    [SerializeField] private Button overwriteConfirmButton;
    [SerializeField] private Button overwriteCancelButton;

    /// <summary>The menu closed and the main menu buttons are back (a save may have been deleted meanwhile).</summary>
    public event Action Closed;

    private Mode mode;
    private int selectedSlot = -1;
    private readonly SaveSlotInfo[] infos = new SaveSlotInfo[SaveSystem.SlotCount];
    private InputAction backAction;
    private GameObject returnFocus; // the button that opened this

    private GameObject Root => panelRoot != null ? panelRoot : gameObject;
    public bool IsOpen => Root.activeSelf;
    private bool IsPromptOpen => overwritePrompt != null && overwritePrompt.activeSelf;

    private void Awake()
    {
        for (int i = 0; i < entries.Length; i++)
        {
            if (entries[i] == null) continue;
            entries[i].Bind(i, Select, Choose, DeleteSlot);
            FocusScale.AddTo(entries[i].DeleteButton, 1.3f);
        }

        if (backButton != null) backButton.onClick.AddListener(Back);
        if (overwriteConfirmButton != null) overwriteConfirmButton.onClick.AddListener(ConfirmOverwrite);
        if (overwriteCancelButton != null) overwriteCancelButton.onClick.AddListener(CancelOverwrite);
        if (overwritePrompt != null) overwritePrompt.SetActive(false);
        MenuNavigation.LinkPair(overwriteConfirmButton, overwriteCancelButton);
        FocusScale.AddTo(overwriteConfirmButton, 1.1f);
        FocusScale.AddTo(overwriteCancelButton, 1.1f);

        backAction = MenuNavigation.CreateBackAction(Back);
    }

    private void OnEnable() => backAction?.Enable();
    private void OnDisable() => backAction?.Disable();
    private void OnDestroy() => backAction?.Dispose();

    // ---------------- Open / Close ----------------

    public void Open(Mode openMode)
    {
        mode = openMode;
        returnFocus = MenuNavigation.Focused;
        if (hideWhileOpen != null) hideWhileOpen.SetActive(false);
        Root.SetActive(true);
        if (overwritePrompt != null) overwritePrompt.SetActive(false);
        if (titleText != null) titleText.text = textLinks.Get(mode == Mode.Load ? loadTitle : newGameTitle);

        RefreshInfos();
        selectedSlot = DefaultSlot();
        Refresh();
        FocusSelectedRow();
    }

    public void Close()
    {
        if (overwritePrompt != null) overwritePrompt.SetActive(false);
        Root.SetActive(false);
        if (hideWhileOpen != null) hideWhileOpen.SetActive(true);

        Closed?.Invoke(); // before the focus: it may disable the Load button
        MenuNavigation.Focus(returnFocus);
        returnFocus = null;
    }

    /// <summary>The back button, Escape / gamepad B: closes the overwrite prompt first, then the menu.</summary>
    private void Back()
    {
        if (IsPromptOpen) CancelOverwrite();
        else if (IsOpen) Close();
    }

    // ---------------- Slots ----------------

    private void RefreshInfos()
    {
        for (int i = 0; i < infos.Length; i++) infos[i] = SaveSystem.GetSlotInfo(i);
    }

    /// <summary>Load: the latest save, -1 if there's none. New game: the first empty slot, else the first one.</summary>
    private int DefaultSlot() =>
        mode == Mode.Load ? SaveSystem.MostRecentSlot() : Mathf.Max(0, SaveSystem.FirstEmptySlot());

    private bool CanChoose(int slot) => SaveSystem.IsValidSlot(slot) && (mode == Mode.NewGame || infos[slot] != null);

    private void Refresh()
    {
        for (int i = 0; i < entries.Length; i++)
            if (entries[i] != null) entries[i].Show(i < infos.Length ? infos[i] : null, i == selectedSlot, CanChoose(i));

        LinkNavigation();
    }

    /// <summary>
    /// Up/down: back button (it's at the top), then the rows that can be chosen. Right/left: a row's delete button and
    /// back. Set by hand because Unity's automatic navigation can't reach a button that sits inside another one.
    /// </summary>
    private void LinkNavigation()
    {
        var order = new List<Selectable>();
        if (backButton != null) order.Add(backButton);
        for (int i = 0; i < entries.Length; i++)
            if (entries[i] != null && entries[i].SelectButton != null && CanChoose(i)) order.Add(entries[i].SelectButton);
        MenuNavigation.LinkVertical(order);

        foreach (var entry in entries)
        {
            if (entry == null || !entry.HasSave || entry.SelectButton == null || entry.DeleteButton == null) continue;

            var row = entry.SelectButton.navigation;
            entry.DeleteButton.navigation = new Navigation
            {
                mode = Navigation.Mode.Explicit,
                selectOnLeft = entry.SelectButton,
                selectOnUp = row.selectOnUp,
                selectOnDown = row.selectOnDown
            };
            row.selectOnRight = entry.DeleteButton;
            entry.SelectButton.navigation = row;
        }
    }

    /// <summary>Highlights a row - it (or its delete button) got the focus.</summary>
    private void Select(int slot)
    {
        if (IsPromptOpen || selectedSlot == slot) return;
        selectedSlot = slot;
        for (int i = 0; i < entries.Length; i++)
            if (entries[i] != null) entries[i].SetSelected(i == selectedSlot);
    }

    /// <summary>A row was clicked, or submitted with Enter / gamepad A.</summary>
    private void Choose(int slot)
    {
        if (IsPromptOpen || !CanChoose(slot)) return;
        Select(slot);

        if (mode == Mode.Load) LoadGame();
        // SlotExists rather than infos: a file that can't be read shows as empty, but must not be wiped without asking.
        else if (SaveSystem.SlotExists(slot)) AskOverwrite();
        else StartNewGame();
    }

    private void DeleteSlot(int slot)
    {
        if (IsPromptOpen) return;
        SaveSystem.DeleteSlot(slot);
        RefreshInfos();
        if (!CanChoose(selectedSlot)) selectedSlot = DefaultSlot();
        Refresh();
        FocusSelectedRow(); // the delete button that had the focus just disappeared
    }

    private void LoadGame()
    {
        SaveSystem.RequestLoad(selectedSlot);
        if (menu != null) menu.LaunchGame();
    }

    private void StartNewGame()
    {
        SaveSystem.RequestNewGame(selectedSlot); // an old save there is replaced by the new game's first save
        if (menu != null) menu.LaunchGame();
    }

    private void FocusSelectedRow()
    {
        if (!IsOpen) return;
        var entry = selectedSlot >= 0 && selectedSlot < entries.Length ? entries[selectedSlot] : null;
        if (entry == null || !MenuNavigation.Focus(entry.SelectButton)) MenuNavigation.Focus(backButton);
    }

    // ---------------- Overwrite prompt ----------------

    private void AskOverwrite()
    {
        if (overwritePrompt == null)
        {
            // Never overwrite a save without asking.
            Debug.LogError("SaveSlotMenuUI: no Overwrite Prompt assigned - can't start a new game in a taken slot.", this);
            return;
        }

        if (overwriteText != null) overwriteText.text = string.Format(textLinks.Get(overwriteFormat), SaveSystem.SlotName(selectedSlot));
        overwritePrompt.SetActive(true);
        MenuNavigation.Modal = overwritePrompt;
        MenuNavigation.Focus(overwriteCancelButton); // the safe answer has the focus
    }

    private void ConfirmOverwrite()
    {
        if (IsPromptOpen) StartNewGame();
    }

    private void CancelOverwrite()
    {
        if (overwritePrompt != null) overwritePrompt.SetActive(false);
        FocusSelectedRow();
    }
}
