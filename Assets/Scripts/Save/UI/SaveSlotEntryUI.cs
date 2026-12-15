using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// One row of the slot menu: the slot's name and "date | play time", or
/// "NO SAVE DATA". Clicking/submitting it loads or starts it (SaveSlotMenuUI);
/// its hold-to-delete button wipes it. Purely a view - SaveSlotMenuUI fills it.
/// </summary>
public class SaveSlotEntryUI : MonoBehaviour, UnityEngine.EventSystems.ISelectHandler
{
    [Tooltip("Clicking it chooses the slot. Usually the row's own Button.")]
    [SerializeField] private Button selectButton;
    [SerializeField] private TMP_Text nameText;
    [SerializeField] private TMP_Text detailsText;
    [Tooltip("Shown when the slot has a save (e.g. the parent of the name/details texts).")]
    [SerializeField] private GameObject filledContent;
    [Tooltip("Shown when it doesn't (the 'NO SAVE DATA' label).")]
    [SerializeField] private GameObject emptyContent;
    [Tooltip("Shown on the selected row (frame/highlight).")]
    [SerializeField] private GameObject selectedHighlight;
    [SerializeField] private HoldToConfirmButton deleteButton;

    [Header("Format")]
    [Tooltip("Date/time format of the last save - see .NET custom date formats. Empty = the system's short date + long time.")]
    [SerializeField] private string dateFormat = "MMM d, yyyy, h:mm:ss tt";
    [Tooltip("{0} = date, {1} = play time.")]
    [SerializeField] private string detailsFormat = "{0} | \n {1}";
    [SerializeField] private bool upperCaseName = true;

    public int Slot { get; private set; } = -1;
    public bool HasSave { get; private set; }
    public Button SelectButton => selectButton;
    public HoldToConfirmButton DeleteButton => deleteButton;

    private Action<int> onSelected;
    private Action<int> onClicked;
    private Action<int> onDeleteConfirmed;

    private void Awake()
    {
        if (selectButton != null) selectButton.onClick.AddListener(() => onClicked?.Invoke(Slot));
        if (deleteButton != null)
        {
            deleteButton.onConfirmed.AddListener(() => onDeleteConfirmed?.Invoke(Slot));
            deleteButton.Focused += () => onSelected?.Invoke(Slot); // shows which row it would delete
        }
    }

    /// <summary>Focus moving onto the row highlights it - only a click/submit acts on it (put this on the row's Button object for that).</summary>
    public void OnSelect(UnityEngine.EventSystems.BaseEventData eventData) => onSelected?.Invoke(Slot);

    public void Bind(int slot, Action<int> selected, Action<int> clicked, Action<int> deleteConfirmed)
    {
        Slot = slot;
        onSelected = selected;
        onClicked = clicked;
        onDeleteConfirmed = deleteConfirmed;
    }

    public void SetSelected(bool selected)
    {
        if (selectedHighlight != null) selectedHighlight.SetActive(selected);
    }

    /// <param name="choosable">False greys the row out and navigation skips it (an empty slot when loading).</param>
    public void Show(SaveSlotInfo info, bool selected, bool choosable)
    {
        HasSave = info != null;

        if (filledContent != null) filledContent.SetActive(HasSave);
        if (emptyContent != null) emptyContent.SetActive(!HasSave);
        if (deleteButton != null) deleteButton.gameObject.SetActive(HasSave);
        if (selectButton != null) selectButton.interactable = choosable;
        SetSelected(selected);

        if (!HasSave) return;

        if (nameText != null) nameText.text = upperCaseName ? SaveSystem.SlotName(Slot).ToUpperInvariant() : SaveSystem.SlotName(Slot);
        if (detailsText != null)
        {
            string date = string.IsNullOrEmpty(dateFormat) ? info.LastPlayed.ToString("g", TextLinks.Culture) : info.LastPlayed.ToString(dateFormat, TextLinks.Culture);
            detailsText.text = string.Format(detailsFormat, date, info.PlayTimeText);
        }
    }
}
