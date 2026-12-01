using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Persistent manager (GameManagers) that runs saving/loading for the slot
/// this session plays in. It owns no game data itself: every system holding
/// state implements ISaveable and registers here; SaveManager just asks each
/// one to write/read its section of the slot file (SaveSection over an
/// Easy Save ES3File), plus the slot's metadata (SaveSlotInfo).
///
/// Session flow:
///   - Menu: SaveSystem.RequestNewGame / RequestLoad, then the Hub loads.
///   - Start (once - this object is persistent): takes the request. Load =
///     every ISaveable reads its section. New game = nothing to read; the
///     slot is written right away so it's claimed in the menu.
///   - Coming back to the Hub from an expedition = autosave (a frame after
///     the Hub loads, once every manager has done its own hub-arrival work).
///   - Optionally also saves when quitting / going to the menu FROM THE HUB
///     (purchases, brewing...). Never mid-expedition: leaving a run loses it.
///
/// Started without the menu (Play from a scene in the editor): no slot, no
/// saving - unless Slot Without Menu is set, for testing.
/// </summary>
public class SaveManager : MonoBehaviour
{
    public static SaveManager Instance { get; private set; }

    [Tooltip("Also save when leaving the game (main menu / quit) while in the hub, so hub-only changes like purchases aren't lost.")]
    [SerializeField] private bool saveWhenLeavingFromHub = true;
    [Tooltip("Testing: the slot (1-3) used when the game is started without the main menu (Play from the Hub/a level in the editor). It's loaded if it exists, started fresh if not. 0 = no slot, nothing is saved.")]
    [SerializeField, Range(0, SaveSystem.SlotCount)] private int slotWithoutMenu = 0;

    /// <summary>The slot this session saves to (0-based), or -1 = not saving.</summary>
    public int ActiveSlot { get; private set; } = -1;
    public bool HasSlot => SaveSystem.IsValidSlot(ActiveSlot);

    /// <summary>Total play time of this slot, including the current session.</summary>
    public double PlayTimeSeconds => loadedPlayTime + sessionPlayTime;

    public event Action OnSaved;
    public event Action OnLoaded;

    private static readonly List<ISaveable> saveables = new List<ISaveable>();

    private SaveSlotInfo slotInfo;
    private double loadedPlayTime;
    private double sessionPlayTime;
    private bool inExpedition;
    private bool saving;

    // ---------------- Registration ----------------

    /// <summary>Call from an ISaveable's Awake (after its singleton check). Safe before SaveManager exists.</summary>
    public static void Register(ISaveable saveable)
    {
        if (saveable != null && !saveables.Contains(saveable)) saveables.Add(saveable);
    }

    public static void Unregister(ISaveable saveable) => saveables.Remove(saveable);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        saveables.Clear();
        Instance = null;
    }

    // ---------------- Lifecycle ----------------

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
        Application.quitting += OnApplicationQuitting;
    }

    private void OnDestroy()
    {
        if (Instance != this) return;
        SceneManager.sceneLoaded -= OnSceneLoaded;
        Application.quitting -= OnApplicationQuitting;
        Instance = null;
    }

    /// <summary>After every manager's Awake (they register there) - the session's load happens here, once.</summary>
    private void Start()
    {
        if (!SaveSystem.TryConsumeRequest(out var request, out int slot))
        {
            if (slotWithoutMenu <= 0) return; // no slot: play without saving
            slot = slotWithoutMenu - 1;
            request = SaveSystem.SlotExists(slot) ? SaveSystem.RequestType.Load : SaveSystem.RequestType.NewGame;
        }

        ActiveSlot = slot;

        if (request == SaveSystem.RequestType.Load && LoadSlot(slot)) return;

        // New game (or a load that failed): fresh state, claim the slot right away.
        slotInfo = new SaveSlotInfo { slot = slot, name = string.Empty };
        StartCoroutine(SaveNextFrame());
    }

    private void Update()
    {
        if (HasSlot) sessionPlayTime += Time.unscaledDeltaTime; // the tablet pauses with timeScale 0 - still playing
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (scene.name == SceneNames.MainMenu) return;

        if (SceneNames.IsHub(scene.name))
        {
            if (inExpedition)
            {
                inExpedition = false;
                if (HasSlot) StartCoroutine(SaveNextFrame()); // after the hub-arrival handlers (run end, meals...) have run
            }
        }
        else
        {
            inExpedition = true;
        }
    }

    private IEnumerator SaveNextFrame()
    {
        yield return null;
        Save();
    }

    /// <summary>GameSession calls this before tearing the session down (main menu / quit).</summary>
    public void OnSessionEnding()
    {
        if (sessionEnded) return; // Quit() and Application.quitting both lead here - save once
        sessionEnded = true;

        if (saveWhenLeavingFromHub && HasSlot && !inExpedition && SceneNames.IsHub(SceneManager.GetActiveScene().name))
            Save();
    }

    private bool sessionEnded;

    private void OnApplicationQuitting() => OnSessionEnding();

    // ---------------- Save / Load ----------------

    /// <summary>Writes the whole session to the active slot. Safe to call any time; does nothing without a slot.</summary>
    public bool Save()
    {
        if (!HasSlot || saving) return false;
        saving = true;

        try
        {
            var settings = SaveSystem.SlotSettings(ActiveSlot);
            var file = new ES3File(settings, false); // start empty: the slot is exactly what's saved now, no stale keys

            if (slotInfo == null) slotInfo = SaveSystem.GetSlotInfo(ActiveSlot) ?? new SaveSlotInfo { slot = ActiveSlot };
            slotInfo.slot = ActiveSlot;
            slotInfo.lastPlayedTicks = DateTime.Now.Ticks;
            slotInfo.playTimeSeconds = PlayTimeSeconds;
            slotInfo.version = SaveSystem.CurrentVersion;
            file.Save(SaveSystem.MetaKey, slotInfo);

            foreach (var saveable in saveables)
            {
                if (!IsAlive(saveable)) continue;
                try
                {
                    saveable.Save(new SaveSection(file, saveable.SaveKey, SaveSystem.CurrentVersion));
                }
                catch (Exception e)
                {
                    Debug.LogError($"Save: '{saveable.SaveKey}' failed to save - the rest is still saved.\n{e}");
                }
            }

            // Keep the previous save as a backup (.bac), then write (Easy Save writes to a temp file and swaps it in).
            if (ES3.FileExists(settings)) ES3.CreateBackup(settings);
            file.Sync();

            OnSaved?.Invoke();
            return true;
        }
        catch (Exception e)
        {
            Debug.LogError($"Save: writing slot {ActiveSlot + 1} failed.\n{e}");
            return false;
        }
        finally
        {
            saving = false;
        }
    }

    /// <summary>Reads a slot into this (fresh) session. Falls back to the backup if the file is broken.</summary>
    private bool LoadSlot(int slot)
    {
        if (TryLoad(slot)) return true;

        Debug.LogWarning($"Save: slot {slot + 1} couldn't be loaded - trying its backup.");
        var settings = SaveSystem.SlotSettings(slot);
        if (ES3.RestoreBackup(settings) && TryLoad(slot)) return true;

        Debug.LogError($"Save: slot {slot + 1} and its backup are unreadable - starting fresh in that slot.");
        return false;
    }

    private bool TryLoad(int slot)
    {
        try
        {
            var settings = SaveSystem.SlotSettings(slot);
            if (!ES3.FileExists(settings)) return false;

            var file = new ES3File(settings, true);
            if (!file.KeyExists(SaveSystem.MetaKey)) return false;

            slotInfo = file.Load<SaveSlotInfo>(SaveSystem.MetaKey);
            slotInfo.slot = slot;
            loadedPlayTime = slotInfo.playTimeSeconds;
            sessionPlayTime = 0;

            foreach (var saveable in saveables)
            {
                if (!IsAlive(saveable)) continue;
                try
                {
                    saveable.Load(new SaveSection(file, saveable.SaveKey, slotInfo.version));
                }
                catch (Exception e)
                {
                    Debug.LogError($"Save: '{saveable.SaveKey}' failed to load - it keeps its new-game state.\n{e}");
                }
            }

            OnLoaded?.Invoke();
            return true;
        }
        catch (Exception e)
        {
            Debug.LogWarning($"Save: {e.Message}");
            return false;
        }
    }

    /// <summary>ISaveables are usually MonoBehaviours - skip destroyed ones (interface null-check doesn't see that).</summary>
    private static bool IsAlive(ISaveable saveable) =>
        saveable != null && !(saveable is UnityEngine.Object o && o == null);
}
