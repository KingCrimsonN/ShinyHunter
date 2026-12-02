using System;
using UnityEngine;

/// <summary>
/// Static save-slot utilities, usable from anywhere - including the main menu,
/// where no managers exist. Owns the file layout:
///
///   persistentDataPath/Saves/Slot1.es3 ... SlotN.es3   one file per slot (Easy Save)
///   persistentDataPath/Settings.es3                     global settings (GameSettings)
///
/// Each slot file has "Meta.info" (SaveSlotInfo, for the menu) plus one
/// section per ISaveable ("Critters.list", "Money.amount"...).
///
/// The menu hands the choice to the game through a pending request
/// (RequestNewGame / RequestLoad), which SaveManager picks up when the Hub's
/// fresh managers wake up.
/// </summary>
public static class SaveSystem
{
    public const int SlotCount = 3;

    /// <summary>
    /// Bump when the saved data changes shape in a way old saves need help with;
    /// sections can check SaveSection.Version to migrate.
    /// </summary>
    public const int CurrentVersion = 1;

    public const string MetaKey = "Meta.info";

    public enum RequestType { None, NewGame, Load }

    public static RequestType PendingRequest { get; private set; }
    public static int PendingSlot { get; private set; } = -1;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        PendingRequest = RequestType.None;
        PendingSlot = -1;
    }

    // ---------------- Paths ----------------

    public static string SlotPath(int slot) => $"Saves/Slot{slot + 1}.es3";

    public static ES3Settings SlotSettings(int slot) => new ES3Settings(SlotPath(slot));

    public static string DefaultSlotName(int slot) => $"Save Slot {slot + 1}";

    public static bool IsValidSlot(int slot) => slot >= 0 && slot < SlotCount;

    // ---------------- Queries (cheap enough for the menu) ----------------

    public static bool SlotExists(int slot)
    {
        if (!IsValidSlot(slot)) return false;
        try { return ES3.FileExists(SlotSettings(slot)); }
        catch (Exception e) { Debug.LogWarning($"Save: {e.Message}"); return false; }
    }

    /// <summary>The slot's summary, or null if the slot is empty or unreadable.</summary>
    public static SaveSlotInfo GetSlotInfo(int slot)
    {
        if (!SlotExists(slot)) return null;

        try
        {
            var settings = SlotSettings(slot);
            if (!ES3.KeyExists(MetaKey, settings)) return null;
            var info = ES3.Load<SaveSlotInfo>(MetaKey, settings);
            info.slot = slot;
            return info;
        }
        catch (Exception e)
        {
            Debug.LogWarning($"Save: slot {slot + 1} is unreadable ({e.Message}).");
            return null;
        }
    }

    /// <summary>First slot with no save, or -1 if all are used.</summary>
    public static int FirstEmptySlot()
    {
        for (int i = 0; i < SlotCount; i++)
            if (!SlotExists(i)) return i;
        return -1;
    }

    /// <summary>The slot saved most recently, or -1 if none.</summary>
    public static int MostRecentSlot()
    {
        int best = -1;
        long bestTicks = long.MinValue;
        for (int i = 0; i < SlotCount; i++)
        {
            var info = GetSlotInfo(i);
            if (info != null && info.lastPlayedTicks > bestTicks)
            {
                bestTicks = info.lastPlayedTicks;
                best = i;
            }
        }
        return best;
    }

    // ---------------- Slot management ----------------

    public static void DeleteSlot(int slot)
    {
        if (!IsValidSlot(slot)) return;
        var settings = SlotSettings(slot);
        ES3.DeleteFile(settings);
        ES3.DeleteFile(new ES3Settings(SlotPath(slot) + ".bac")); // the backup ES3.CreateBackup makes (Easy Save's own suffix)
    }

    /// <summary>Changes only the slot's display name (empty = back to "Save Slot N").</summary>
    public static void RenameSlot(int slot, string newName)
    {
        var info = GetSlotInfo(slot);
        if (info == null) return;

        info.name = newName != null ? newName.Trim() : string.Empty;
        ES3.Save(MetaKey, info, SlotSettings(slot));
    }

    // ---------------- Menu -> game hand-off ----------------

    /// <summary>The next session starts fresh and saves into this slot (overwriting whatever was there).</summary>
    public static void RequestNewGame(int slot)
    {
        PendingRequest = RequestType.NewGame;
        PendingSlot = slot;
    }

    /// <summary>The next session loads this slot.</summary>
    public static void RequestLoad(int slot)
    {
        PendingRequest = RequestType.Load;
        PendingSlot = slot;
    }

    /// <summary>SaveManager takes the request (once).</summary>
    public static bool TryConsumeRequest(out RequestType type, out int slot)
    {
        type = PendingRequest;
        slot = PendingSlot;
        PendingRequest = RequestType.None;
        PendingSlot = -1;
        return type != RequestType.None && IsValidSlot(slot);
    }
}
