using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// One ISaveable's slice of a save file: every key it writes is prefixed with
/// its SaveKey ("Money.amount"), so sections can't collide. Wraps Easy Save's
/// in-memory ES3File - nothing touches the disk until SaveManager syncs the
/// whole slot at once.
///
/// Also carries the helpers every section needs: the asset ID lookups
/// (SaveAssetDatabase) and the version the file was written with, for
/// migrating old saves.
/// </summary>
public class SaveSection
{
    private readonly ES3File file;
    private readonly string prefix;

    /// <summary>SaveSystem.CurrentVersion when this file was written (0 = unknown/very old).</summary>
    public int Version { get; }

    public SaveSection(ES3File file, string saveKey, int version)
    {
        this.file = file;
        prefix = saveKey + ".";
        Version = version;
    }

    public void Write<T>(string key, T value) => file.Save(prefix + key, value);

    public T Read<T>(string key, T defaultValue = default)
    {
        string full = prefix + key;
        if (!file.KeyExists(full)) return defaultValue;

        try
        {
            return file.Load<T>(full);
        }
        catch (System.Exception e)
        {
            // One unreadable value (e.g. a type that changed shape) shouldn't lose the whole slot.
            Debug.LogWarning($"Save: couldn't read '{full}', using its default. {e.Message}");
            return defaultValue;
        }
    }

    public bool Has(string key) => file.KeyExists(prefix + key);

    // ---------------- Asset references ----------------

    /// <summary>The asset's save ID (empty for null).</summary>
    public static string Id(Object asset) => SaveAssetDatabase.GetId(asset);

    /// <summary>The asset with this ID, or null (logged) if it no longer exists - e.g. a critter removed from the game.</summary>
    public static T Asset<T>(string id) where T : Object => SaveAssetDatabase.Get<T>(id);

    /// <summary>IDs of a list of assets.</summary>
    public static List<string> Ids<T>(IEnumerable<T> assets) where T : Object
    {
        var ids = new List<string>();
        if (assets != null)
            foreach (var a in assets) ids.Add(Id(a));
        return ids;
    }

    /// <summary>Assets of a list of IDs - unknown ones are skipped.</summary>
    public static List<T> Assets<T>(IEnumerable<string> ids) where T : Object
    {
        var assets = new List<T>();
        if (ids != null)
            foreach (var id in ids)
            {
                var a = Asset<T>(id);
                if (a != null) assets.Add(a);
            }
        return assets;
    }
}
