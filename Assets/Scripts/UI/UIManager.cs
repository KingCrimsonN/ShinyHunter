using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Lives on the Overlay prefab's root and is persistent (DontDestroyOnLoad),
/// which makes the WHOLE Overlay persistent - every scene contains its own
/// Overlay instance, but only the first one survives (see Awake); later ones
/// destroy themselves. Anything under the Overlay must therefore not assume
/// it is re-created per scene: subscribe in OnEnable/OnDisable rather than
/// Start, and don't overwrite statics/singletons from a duplicate's Awake.
///
/// Because the Overlay is shared, it shows/hides its scene-dependent parts
/// itself on every scene load: expedition-only elements (the time/health
/// dial and the tool hotbar) are hidden in the hub, hub-only elements the
/// other way round. Add extra roots to the two arrays in the inspector.
///
/// Player freezing goes through PlayerStateManager like every other popup,
/// so no player references are held here (the player object isn't persistent).
/// </summary>
public class UIManager : MonoBehaviour
{
    [SerializeField] private GameObject tabletUI;
    [SerializeField] private GameObject creatureInventoryUI;
    [SerializeField] private GameObject inventoryPage;
    [SerializeField] private GameObject mapPage;
    [SerializeField] private GameObject settingsPage;
    [SerializeField] private GameObject critterDexPage;
    [SerializeField] private GameObject dialogPanel;
    [SerializeField] private Image hurtScreen;
    [SerializeField] private GameObject welcomeScreen;

    [SerializeField] private TMP_Text interactionText;

    [Header("Inventory tabs (Creatures is creatureInventoryUI above)")]
    [Tooltip("The Tools tab's panel root. Empty = the ToolInventoryPopupUI's popup under this Overlay.")]
    [SerializeField] private GameObject toolsPanel;
    [Tooltip("The Resources tab's panel. Empty = the object named 'ResourcesPanel' under the Inventory Page.")]
    [SerializeField] private GameObject resourcesPanel;

    public enum InventoryTab { Creatures, Tools, Resources }
    public InventoryTab CurrentInventoryTab { get; private set; }
    private ToolInventoryPopupUI toolsPopup;

    [Header("Scene-dependent visibility")]
    [Tooltip("Extra HUD roots visible ONLY on expeditions. The expedition time/health dial and the tool hotbar are found automatically - no need to list them.")]
    [SerializeField] private GameObject[] expeditionOnlyElements;
    [Tooltip("HUD roots visible ONLY in the hub.")]
    [SerializeField] private GameObject[] hubOnlyElements;

    [Header("SFX")]
    [Tooltip("The sound played when the tablet opens or closes.")]
    [SerializeField] private AudioClip tabletSound;

    public bool extraOpened;

    public static UIManager Instance { get; private set; }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);
        SceneManager.sceneLoaded += OnSceneLoaded;

        FindInventoryTabs();
    }

    private void FindInventoryTabs()
    {
        toolsPopup = GetComponentInChildren<ToolInventoryPopupUI>(true);
        if (resourcesPanel == null && inventoryPage != null)
        {
            foreach (var t in inventoryPage.GetComponentsInChildren<Transform>(true))
                if (t.name == "ResourcesPanel") { resourcesPanel = t.gameObject; break; }
        }
    }

    /// <summary>The tablet is open on the Inventory page.</summary>
    public bool IsInventoryOpen => tabletUI != null && tabletUI.activeSelf && inventoryPage != null && inventoryPage.activeSelf;

    /// <summary>
    /// Shows exactly one inventory tab and hides the other two - the one place
    /// that decides which is visible, so they can never stack.
    /// </summary>
    public void ShowInventoryTab(InventoryTab tab)
    {
        CurrentInventoryTab = tab;

        if (creatureInventoryUI != null) creatureInventoryUI.SetActive(tab == InventoryTab.Creatures);
        if (resourcesPanel != null) resourcesPanel.SetActive(tab == InventoryTab.Resources);

        if (toolsPanel != null) toolsPanel.SetActive(tab == InventoryTab.Tools);
        else if (toolsPopup != null)
        {
            if (tab == InventoryTab.Tools) toolsPopup.Show(); // Show also refreshes its grid
            else toolsPopup.Hide();
        }
    }

    // For the tab buttons' OnClick (one call each instead of three).
    public void ShowCreaturesTab() => ShowInventoryTab(InventoryTab.Creatures);
    public void ShowToolsTab() => ShowInventoryTab(InventoryTab.Tools);
    public void ShowResourcesTab() => ShowInventoryTab(InventoryTab.Resources);

    public void HideWelcomeScreen()
    {
        welcomeScreen.SetActive(false);
        PlayerStateManager.Instance.Unfreeze();
    }

    public void ShowHurtScreen()
    {
        if (hurtScreen != null)
        {

            DOTween.Kill(hurtScreen); // kill any existing tweens on the hurtScreen to prevent overlapping animations
            hurtScreen.DOFade(1f, 0f).OnComplete(() =>
            {
                hurtScreen.DOFade(0f, 0.75f).SetEase(Ease.OutCirc);
            });
            // hurtScreen.DOColor(new Color(hurtScreen.color.r, hurtScreen.color.g, hurtScreen.color.b, 1f), 0f).OnComplete(() =>
            // {
            // hurtScreen.DOColor(new Color(hurtScreen.color.r, hurtScreen.color.g, hurtScreen.color.b, 0f), 0.05f);
            // });

        }

    }



    private void OnDestroy()
    {
        if (Instance != this) return;

        SceneManager.sceneLoaded -= OnSceneLoaded;
        Instance = null;
    }

    private void Start()
    {
        if (tabletUI != null) tabletUI.SetActive(false);
        extraOpened = false;

        // Start only runs once for this persistent object, i.e. for whichever
        // scene loaded first - every later scene goes through OnSceneLoaded.
        ApplySceneVisibility(SceneManager.GetActiveScene().name);
        welcomeScreen.SetActive(true);
        PlayerStateManager.Instance.Freeze();
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        extraOpened = false;
        ApplySceneVisibility(scene.name);
    }

    private void ApplySceneVisibility(string sceneName)
    {
        bool inHub = SceneNames.IsHub(sceneName);

        var timeIndicator = GetComponentInChildren<ExpeditionTimeIndicator>(true);
        if (timeIndicator != null) timeIndicator.gameObject.SetActive(!inHub);

        var hotbar = GetComponentInChildren<ToolHotbarUI>(true);
        if (hotbar != null) hotbar.gameObject.SetActive(!inHub);

        SetAllActive(expeditionOnlyElements, !inHub);
        SetAllActive(hubOnlyElements, inHub);
    }

    private static void SetAllActive(GameObject[] elements, bool active)
    {
        if (elements == null) return;

        foreach (var element in elements)
            if (element != null) element.SetActive(active);
    }

    // Update is called once per frame
    private void Update()
    {
        // Escape is handled FIRST and unconditionally - NOT behind the
        // extraOpened guard below - because it has to be able to close
        // whatever popup set extraOpened in the first place (shop, brewing).
        // It used to be gated the same as I/M/J, which meant it could only
        // ever reach "open Settings" once whatever OTHER popup had already
        // closed itself (via that popup's own separate Escape check racing
        // this one in the same frame, with no defined order) - see decision log.
        if (Input.GetKeyDown(KeyCode.Escape))
        {
            HandleEscape();
            return;
        }

        if (extraOpened || TutorialManager.IsOpen)
            return;

        // Each tab has its own shortcut key straight to that page - see HandleTabletShortcut.
        if (Input.GetKeyDown(KeyCode.I)) HandleTabletShortcut(inventoryPage, ShowInventoryPage);
        if (Input.GetKeyDown(KeyCode.M)) HandleTabletShortcut(mapPage, ShowMapPage);
        if (Input.GetKeyDown(KeyCode.J)) HandleTabletShortcut(critterDexPage, ShowCritterDexPage);
    }

    /// <summary>
    /// The single place Escape's behaviour is decided, in priority order:
    /// (0) a tutorial on top of everything -> close only that; (1) tablet open -> close it (universal "back"); (2) something ELSE
    /// has the player frozen (shop, brewing, transform table...) -> close
    /// THAT via PlayerStateManager.TryCloseCurrentPopup instead, and stop -
    /// never fall through to opening the tablet while frozen, regardless of
    /// whether that popup registered a closer; (3) otherwise -> open the
    /// tablet to Settings.
    /// </summary>
    public void HandleEscape()
    {
        if (TutorialManager.IsOpen)
        {
            TutorialManager.Instance.Close();
            return;
        }

        if (tabletUI != null && tabletUI.activeSelf)
        {
            HideTabletUI();
            return;
        }

        if (PlayerStateManager.Instance != null && PlayerStateManager.Instance.IsFrozen)
        {
            PlayerStateManager.Instance.TryCloseCurrentPopup();
            return;
        }

        HandleTabletShortcut(settingsPage, ShowSettingsPage);
    }

    /// <summary>
    /// Shared behaviour for every tablet-tab shortcut key (I/M/J, and Escape
    /// once it's confirmed the tablet is closed): if the tablet is closed,
    /// opens it straight to this page (respecting the same "don't open over
    /// another frozen popup" guard ToggleTabletUI uses). If it's already open
    /// showing THIS SAME page, pressing the key again closes it - so I/M/J
    /// each double as their own close shortcut. If it's open on a DIFFERENT
    /// page, just switches to this one without closing.
    /// </summary>
    private void HandleTabletShortcut(GameObject page, System.Action showPage)
    {
        bool tabletOpen = tabletUI != null && tabletUI.activeSelf;

        if (tabletOpen)
        {
            if (page != null && page.activeSelf)
                HideTabletUI();
            else
                showPage();
            return;
        }

        if (!CanOpenTablet()) return;

        SetTabletOpen(true);
        showPage();
    }

    public void ShowDialogue()
    {
        dialogPanel.SetActive(true);
    }

    public void HideDialogue()
    {
        dialogPanel.SetActive(false);
    }

    public void ToggleTabletUI()
    {
        if (tabletUI == null) return;

        bool opening = !tabletUI.activeSelf;
        if (opening && !CanOpenTablet()) return;

        SetTabletOpen(opening);
        ShowPageTutorial();
    }

    public void HideTabletUI()
    {
        if (tabletUI != null && tabletUI.activeSelf)
            SetTabletOpen(false);
    }

    /// <summary>Another popup (dialogue, brewing, run summary...) already owns the player - opening the tablet on top of it would unfreeze/relock the cursor underneath that popup when the tablet closes again.</summary>
    private bool CanOpenTablet()
    {
        return PlayerStateManager.Instance == null || !PlayerStateManager.Instance.IsFrozen;
    }

    private void SetTabletOpen(bool open)
    {
        tabletUI.SetActive(open);
        if (open) ShowInventoryTab(InventoryTab.Creatures); // always opens on Creatures, whatever tab was left open
        else if (creatureInventoryUI != null) creatureInventoryUI.SetActive(false);

        if (open)
        {
            LockPlayer();
            if (tabletSound != null)
                SoundFXManager.instance.PlaySoundFX(tabletSound, transform, 1f);
        }
        else
            UnlockPlayer();
    }

    public void LockPlayer()
    {
        Time.timeScale = 0;
        if (PlayerStateManager.Instance != null)
            PlayerStateManager.Instance.Freeze();
    }

    public void UnlockPlayer()
    {
        Time.timeScale = 1;
        if (PlayerStateManager.Instance != null)
            PlayerStateManager.Instance.Unfreeze();
    }

    public void ShowCreatures()
    {
        if (creatureInventoryUI != null)
            creatureInventoryUI.SetActive(true);
    }

    public void HideCreatures()
    {
        if (creatureInventoryUI != null)
        {
            creatureInventoryUI.SetActive(false);
        }
    }

    public bool IsInteractionTextShown => interactionText != null && interactionText.gameObject.activeSelf;

    public void ShowInteractionText(string text)
    {
        if (interactionText != null)
        {
            interactionText.text = text;
            interactionText.gameObject.SetActive(true);
        }
    }

    public void HideInteractionText()
    {
        if (interactionText != null)
        {
            interactionText.gameObject.SetActive(false);
        }
    }

    public void ShowInventoryPage()
    {
        SetActivePage(inventoryPage);
        ShowInventoryTab(InventoryTab.Creatures);
    }
    public void ShowMapPage() => SetActivePage(mapPage);
    public void ShowSettingsPage() => SetActivePage(settingsPage);
    public void ShowCritterDexPage() => SetActivePage(critterDexPage);

    private void SetActivePage(GameObject page)
    {
        if (inventoryPage != null) inventoryPage.SetActive(page == inventoryPage);
        if (mapPage != null) mapPage.SetActive(page == mapPage);
        if (settingsPage != null) settingsPage.SetActive(page == settingsPage);
        if (critterDexPage != null) critterDexPage.SetActive(page == critterDexPage);
        ShowPageTutorial();
    }

    /// <summary>The first time the inventory or the CritterDex is open, its tutorial comes up. (Not from SetTabletOpen: a shortcut key opens the tablet on the last page for a moment before switching to its own.)</summary>
    private void ShowPageTutorial()
    {
        if (tabletUI == null || !tabletUI.activeSelf) return;
        if (inventoryPage != null && inventoryPage.activeSelf) TutorialManager.TryShow(TutorialTopic.Inventory);
        else if (critterDexPage != null && critterDexPage.activeSelf) TutorialManager.TryShow(TutorialTopic.CritterDex);
    }
}
