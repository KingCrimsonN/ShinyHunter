using UnityEngine;

/// <summary>
/// Where GameSettings keeps its values: one global Easy Save file,
/// persistentDataPath/Settings.es3 - shared by every save slot (slots hold
/// game progress only, see SaveSystem).
///
/// Held in memory (ES3File); Set* change only memory, Save() writes the file.
/// Values from before this existed (PlayerPrefs) are read as a fallback, so
/// players keep their settings; the next Save() moves them into the file.
/// </summary>
public static class SettingsStore
{
    public const string FilePath = "Settings.es3";

    private static ES3File file;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => file = null;

    private static ES3File File
    {
        get
        {
            if (file != null) return file;
            try
            {
                file = new ES3File(FilePath, true);
            }
            catch (System.Exception e)
            {
                Debug.LogWarning($"Settings: couldn't read {FilePath} ({e.Message}) - starting from defaults.");
                file = new ES3File(FilePath, false);
            }
            return file;
        }
    }

    public static int GetInt(string key, int defaultValue) =>
        File.KeyExists(key) ? SafeLoad(key, defaultValue) : PlayerPrefs.GetInt(key, defaultValue);

    public static float GetFloat(string key, float defaultValue) =>
        File.KeyExists(key) ? SafeLoad(key, defaultValue) : PlayerPrefs.GetFloat(key, defaultValue);

    public static void SetInt(string key, int value) => File.Save(key, value);

    public static void SetFloat(string key, float value) => File.Save(key, value);

    /// <summary>Writes the settings file (only if something changed).</summary>
    public static void Save()
    {
        try { File.Sync(); }
        catch (System.Exception e) { Debug.LogError($"Settings: couldn't write {FilePath}.\n{e}"); }
    }

    private static T SafeLoad<T>(string key, T defaultValue)
    {
        try { return File.Load(key, defaultValue); }
        catch { return defaultValue; }
    }
}
