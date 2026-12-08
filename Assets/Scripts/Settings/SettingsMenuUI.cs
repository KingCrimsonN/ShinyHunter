using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Serialization;
using UnityEngine.UI;

/// <summary>
/// The settings panel: fills its controls from GameSettings, and writes every
/// change straight back (applied immediately - no Apply button). Every control
/// is optional, so a panel can show only some of them.
///
/// Works with the Option prefab rows (each row has a Dropdown, a Toggle and a
/// Slider - drag in whichever one that row uses). Dropdown options and slider
/// ranges are set here in code, whatever the prefab says.
///
/// Keyboard/controller: up/down through the controls, left/right on sliders,
/// Submit on toggles and dropdowns, Escape / gamepad B goes back (an open
/// dropdown list closes first).
///
/// Open()/Close() toggle Panel Root. It doesn't freeze the player or touch the
/// cursor (the main menu has no player) - if it's ever opened in-game, the
/// caller does that, as for any popup. Scene-scoped.
/// </summary>
public class SettingsMenuUI : MonoBehaviour
{
    [Tooltip("What Open/Close shows and hides. Empty = this object.")]
    [SerializeField] private GameObject panelRoot;
    [Tooltip("Optional: shown again when the panel closes (e.g. the main menu buttons), hidden while it's open.")]
    [SerializeField] private GameObject hideWhileOpen;
    [Tooltip("Escape / gamepad B closes the panel.")]
    [FormerlySerializedAs("closeOnEscape")]
    [SerializeField] private bool closeOnBack = true;

    [Header("Focus (keyboard/controller/hover)")]
    [Tooltip("Shown behind the row whose control is focused. Empty = the selected sprite of the button that opened the panel.")]
    [SerializeField] private Sprite focusedRowSprite;
    [SerializeField] private Color focusedRowColor = Color.white;
    [Tooltip("Background of the focused entry in an open dropdown list - used when the list's own background is black, which can't show a tint.")]
    [SerializeField] private Color focusedListItemColor = new Color(0.42f, 0.24f, 0.05f, 1f);

    [Header("Video")]
    [SerializeField] private TMP_Dropdown windowModeDropdown;
    [Tooltip("Labels for GameSettings.WindowMode, in order: Fullscreen (exclusive), Borderless, Windowed.")]
    [SerializeField] private string[] windowModeLabels = { "Fullscreen", "Borderless", "Windowed" };
    [SerializeField, HideInInspector] private TextLinks textLinks = new TextLinks();
    [SerializeField] private TMP_Dropdown resolutionDropdown;
    [SerializeField] private TMP_Dropdown qualityDropdown;
    [SerializeField] private Toggle vSyncToggle;

    [Header("Gameplay")]
    [SerializeField] private Slider mouseSensitivitySlider;
    [Tooltip("Optional value readout, e.g. '1.0x'.")]
    [SerializeField] private TMP_Text mouseSensitivityValue;

    [Header("Audio")]
    [SerializeField] private Slider masterVolumeSlider;
    [SerializeField] private TMP_Text masterVolumeValue;
    [SerializeField] private Slider musicVolumeSlider;
    [SerializeField] private TMP_Text musicVolumeValue;
    [SerializeField] private Slider sfxVolumeSlider;
    [SerializeField] private TMP_Text sfxVolumeValue;

    [Header("Misc")]
    [SerializeField] private TMP_Dropdown languageDropdown;
    [Tooltip("Labels for GameSettings.Language, in order: English, Spanish, Catalan (each in its own language).")]
    [SerializeField] private string[] languageLabels = { "English", "Español", "Català" };
    [Tooltip("Language is saved but nothing is translated yet - untick to grey the dropdown out until it is.")]
    [SerializeField] private bool languageSelectable = true;

    private readonly List<Vector2Int> resolutions = new List<Vector2Int>();
    private bool initialized;
    private InputAction backAction;
    private GameObject returnFocus; // the button that opened the panel
    private Transform rows;         // the scroll list's content
    private Image rowHighlight;

    public bool IsOpen => Root.activeSelf;
    private GameObject Root => panelRoot != null ? panelRoot : gameObject;

    private void Awake()
    {
        Initialize();
        backAction = MenuNavigation.CreateBackAction(Back);
    }

    private void OnEnable()
    {
        RefreshValues();
        backAction?.Enable();
    }

    private void OnDisable()
    {
        backAction?.Disable();
        GameSettings.Save();
    }

    private void OnDestroy() => backAction?.Dispose();

    private void LateUpdate() => HighlightFocusedRow();

    // ---------------- Open / Close ----------------

    /// <summary>Wire to the menu's Settings button.</summary>
    public void Open()
    {
        if (!IsOpen) returnFocus = MenuNavigation.Focused;
        if (hideWhileOpen != null) hideWhileOpen.SetActive(false);
        Root.SetActive(true);
        RefreshValues();
        MenuNavigation.Focus(LinkNavigation());
    }

    /// <summary>Wire to a Back/Close button. Saves.</summary>
    public void Close()
    {
        GameSettings.Save();
        Root.SetActive(false);
        if (hideWhileOpen != null) hideWhileOpen.SetActive(true);
        MenuNavigation.Focus(returnFocus);
        returnFocus = null;
    }

    private void Back()
    {
        if (!closeOnBack || !IsOpen) return;

        foreach (var dropdown in new[] { windowModeDropdown, resolutionDropdown, qualityDropdown, languageDropdown })
        {
            if (dropdown == null || !dropdown.IsExpanded) continue;
            dropdown.Hide();
            return;
        }

        Close();
    }

    /// <summary>
    /// Up/down order: what's outside the scroll list (the close button, at the top), then the list's controls from top
    /// to bottom. Returns the list's first control.
    /// </summary>
    private Selectable LinkNavigation()
    {
        var scroll = Root.GetComponentInChildren<ScrollRect>();
        rows = scroll != null ? scroll.content : null;

        var order = new List<Selectable>();
        int outside = 0;
        foreach (var control in Root.GetComponentsInChildren<Selectable>())
        {
            if (control is Scrollbar || !control.IsInteractable()) continue;
            if (control.GetComponentInParent<ScrollRect>() == null) order.Insert(outside++, control);
            else order.Add(control);
        }

        MenuNavigation.LinkVertical(order);
        return outside < order.Count ? order[outside] : order.Count > 0 ? order[0] : null;
    }

    /// <summary>One image that moves into the focused control's row, between its background and its content.</summary>
    private void HighlightFocusedRow()
    {
        var focused = MenuNavigation.Focused;
        Transform row = focused != null && rows != null && focused.transform.IsChildOf(rows) ? focused.transform : null;
        while (row != null && row.parent != rows) row = row.parent;

        if (row == null)
        {
            if (rowHighlight != null) rowHighlight.enabled = false;
            return;
        }

        if (rowHighlight == null)
        {
            rowHighlight = new GameObject("FocusedRow", typeof(RectTransform)).AddComponent<Image>();
            rowHighlight.raycastTarget = false;
            rowHighlight.color = focusedRowColor;
            rowHighlight.sprite = focusedRowSprite;
            if (focusedRowSprite == null && returnFocus != null && returnFocus.TryGetComponent(out Selectable opener))
                rowHighlight.sprite = opener.spriteState.selectedSprite;
        }

        rowHighlight.enabled = rowHighlight.sprite != null;
        if (rowHighlight.transform.parent == row) return;

        var rect = rowHighlight.rectTransform;
        rect.SetParent(row, false);
        rect.SetAsFirstSibling();
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
    }

    public void ToggleOpen()
    {
        if (IsOpen) Close(); else Open();
    }

    // ---------------- Setup ----------------

    private void Initialize()
    {
        if (initialized) return;
        initialized = true;

        if (windowModeDropdown != null)
            windowModeDropdown.onValueChanged.AddListener(i => GameSettings.SetWindowMode((GameSettings.WindowMode)i));

        if (resolutionDropdown != null)
        {
            BuildResolutionList();
            var labels = new List<string>();
            foreach (var r in resolutions) labels.Add($"{r.x} x {r.y}");
            SetOptions(resolutionDropdown, labels);
            resolutionDropdown.onValueChanged.AddListener(i =>
            {
                if (i >= 0 && i < resolutions.Count) GameSettings.SetResolution(resolutions[i].x, resolutions[i].y);
            });
        }

        if (qualityDropdown != null)
            qualityDropdown.onValueChanged.AddListener(GameSettings.SetQualityLevel);

        if (vSyncToggle != null)
            vSyncToggle.onValueChanged.AddListener(GameSettings.SetVSync);

        if (mouseSensitivitySlider != null)
        {
            mouseSensitivitySlider.wholeNumbers = false;
            mouseSensitivitySlider.minValue = GameSettings.MinMouseSensitivity;
            mouseSensitivitySlider.maxValue = GameSettings.MaxMouseSensitivity;
            mouseSensitivitySlider.onValueChanged.AddListener(v =>
            {
                GameSettings.SetMouseSensitivity(v);
                SetText(mouseSensitivityValue, $"{GameSettings.MouseSensitivity:0.0}x");
            });
        }

        SetupVolume(masterVolumeSlider, masterVolumeValue, GameSettings.VolumeChannel.Master);
        SetupVolume(musicVolumeSlider, musicVolumeValue, GameSettings.VolumeChannel.Music);
        SetupVolume(sfxVolumeSlider, sfxVolumeValue, GameSettings.VolumeChannel.Sfx);

        if (languageDropdown != null)
        {
            SetOptions(languageDropdown, languageLabels);
            languageDropdown.interactable = languageSelectable;
            languageDropdown.onValueChanged.AddListener(i => GameSettings.SetLanguage((GameSettings.Language)i));
        }
    }

    private void SetupVolume(Slider slider, TMP_Text valueText, GameSettings.VolumeChannel channel)
    {
        if (slider == null) return;
        slider.wholeNumbers = false;
        slider.minValue = 0f;
        slider.maxValue = 1f;
        slider.onValueChanged.AddListener(v =>
        {
            GameSettings.SetVolume(channel, v);
            SetText(valueText, VolumeLabel(v));
        });
    }

    /// <summary>Distinct sizes the monitor supports (refresh rates merged), biggest first, plus the saved one if it isn't among them.</summary>
    private void BuildResolutionList()
    {
        resolutions.Clear();
        foreach (var r in Screen.resolutions)
        {
            var size = new Vector2Int(r.width, r.height);
            if (!resolutions.Contains(size)) resolutions.Add(size);
        }

        var saved = new Vector2Int(GameSettings.ResolutionWidth, GameSettings.ResolutionHeight);
        if (saved.x > 0 && saved.y > 0 && !resolutions.Contains(saved)) resolutions.Add(saved);

        resolutions.Sort((a, b) => a.x != b.x ? b.x.CompareTo(a.x) : b.y.CompareTo(a.y));
    }

    /// <summary>Shows the current values without firing the change listeners.</summary>
    private void RefreshValues()
    {
        if (!initialized) return;

        // Every time, not once: the language may have changed since.
        if (windowModeDropdown != null) SetOptions(windowModeDropdown, System.Array.ConvertAll(windowModeLabels, textLinks.Get));
        if (qualityDropdown != null) SetOptions(qualityDropdown, GameTexts.QualityLevels());

        if (windowModeDropdown != null) SetDropdown(windowModeDropdown, (int)GameSettings.CurrentWindowMode);
        if (resolutionDropdown != null)
            SetDropdown(resolutionDropdown, resolutions.IndexOf(new Vector2Int(GameSettings.ResolutionWidth, GameSettings.ResolutionHeight)));
        if (qualityDropdown != null) SetDropdown(qualityDropdown, GameSettings.QualityLevel);
        if (vSyncToggle != null) vSyncToggle.SetIsOnWithoutNotify(GameSettings.VSync);

        if (mouseSensitivitySlider != null)
        {
            mouseSensitivitySlider.SetValueWithoutNotify(GameSettings.MouseSensitivity);
            SetText(mouseSensitivityValue, $"{GameSettings.MouseSensitivity:0.0}x");
        }

        RefreshVolume(masterVolumeSlider, masterVolumeValue, GameSettings.VolumeChannel.Master);
        RefreshVolume(musicVolumeSlider, musicVolumeValue, GameSettings.VolumeChannel.Music);
        RefreshVolume(sfxVolumeSlider, sfxVolumeValue, GameSettings.VolumeChannel.Sfx);

        if (languageDropdown != null) SetDropdown(languageDropdown, (int)GameSettings.CurrentLanguage);
    }

    private static void RefreshVolume(Slider slider, TMP_Text valueText, GameSettings.VolumeChannel channel)
    {
        if (slider == null) return;
        float v = GameSettings.GetVolume(channel);
        slider.SetValueWithoutNotify(v);
        SetText(valueText, VolumeLabel(v));
    }

    // ---------------- Helpers ----------------

    private void SetOptions(TMP_Dropdown dropdown, IList<string> labels)
    {
        EnsureItemText(dropdown);
        EnsureItemFocusVisible(dropdown);
        dropdown.ClearOptions();
        var options = new List<TMP_Dropdown.OptionData>();
        foreach (var label in labels) options.Add(new TMP_Dropdown.OptionData(label));
        dropdown.AddOptions(options);
    }

    /// <summary>
    /// A TMP_Dropdown with no Item Text leaves every list entry showing the template's placeholder text.
    /// If it's unassigned, use the template item's label (the one named "Item Label", else the first text under the item's Toggle).
    /// </summary>
    private static void EnsureItemText(TMP_Dropdown dropdown)
    {
        if (dropdown.itemText != null || dropdown.template == null) return;

        var item = dropdown.template.GetComponentInChildren<Toggle>(true);
        if (item == null) return;

        TMP_Text label = null;
        foreach (var text in item.GetComponentsInChildren<TMP_Text>(true))
        {
            if (label == null) label = text;
            if (text.name == "Item Label") { label = text; break; }
        }

        if (label != null) dropdown.itemText = label;
        else Debug.LogWarning($"SettingsMenuUI: dropdown '{dropdown.name}' has no Item Text and no label in its template item.", dropdown);
    }

    /// <summary>Tints multiply: on a black item background every state stays black. Make it white and let the tint be the colour.</summary>
    private void EnsureItemFocusVisible(TMP_Dropdown dropdown)
    {
        var item = dropdown.template != null ? dropdown.template.GetComponentInChildren<Toggle>(true) : null;
        if (item == null || item.targetGraphic == null || item.transition != Selectable.Transition.ColorTint) return;
        if (item.targetGraphic.color.maxColorComponent > 0.1f) return;

        var colors = item.colors;
        colors.normalColor = item.targetGraphic.color;
        colors.highlightedColor = colors.selectedColor = colors.pressedColor = focusedListItemColor;
        item.colors = colors;
        item.targetGraphic.color = Color.white;
    }

    private static void SetDropdown(TMP_Dropdown dropdown, int index)
    {
        if (index < 0 || index >= dropdown.options.Count) return;
        dropdown.SetValueWithoutNotify(index);
        dropdown.RefreshShownValue();
    }

    private static string VolumeLabel(float v) => $"{Mathf.RoundToInt(v * 100f)}%";

    private static void SetText(TMP_Text text, string value)
    {
        if (text != null) text.text = value;
    }
}
