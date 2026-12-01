using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Maps every asset a save can refer to (critter species, tools, ingredients,
/// dialogues) to a stable string ID - its Unity asset GUID, which survives
/// renaming and moving the asset. Saves store IDs; loading turns them back
/// into the assets.
///
/// Lives at Assets/Resources/SaveAssetDatabase.asset. Filled AUTOMATICALLY by
/// the editor (SaveAssetDatabaseBuilder) on entering Play mode and before
/// every build - adding a new critter/tool/ingredient needs no setup. Manual
/// refresh: Tools > ShinyHunt > Save > Rebuild Asset Database.
///
/// Also holds MealVisualConfig: meal pictures are re-derived from it on load
/// instead of being saved as sprite references.
/// </summary>
public class SaveAssetDatabase : ScriptableObject
{
    public const string ResourcePath = "SaveAssetDatabase";

    [Serializable]
    public class Entry
    {
        public string id;
        public UnityEngine.Object asset;
    }

    [SerializeField] private List<Entry> entries = new List<Entry>();
    [Tooltip("Used to rebuild loaded meals' pictures. Filled automatically if the project has exactly one.")]
    public MealVisualConfig mealVisualConfig;

    private Dictionary<string, UnityEngine.Object> byId;
    private Dictionary<UnityEngine.Object, string> byAsset;

    private static SaveAssetDatabase instance;

    public static SaveAssetDatabase Instance
    {
        get
        {
            if (instance == null)
            {
                instance = Resources.Load<SaveAssetDatabase>(ResourcePath);
                if (instance == null) Debug.LogError($"Save: no '{ResourcePath}' asset in a Resources folder - enter Play mode once in the editor to generate it.");
            }
            return instance;
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => instance = null;

    public static string GetId(UnityEngine.Object asset)
    {
        if (asset == null || Instance == null) return string.Empty;
        Instance.BuildLookups();
        if (Instance.byAsset.TryGetValue(asset, out string id)) return id;

        Debug.LogWarning($"Save: '{asset.name}' isn't in the SaveAssetDatabase - it won't be saved. Rebuild it (Tools > ShinyHunt > Save).");
        return string.Empty;
    }

    public static T Get<T>(string id) where T : UnityEngine.Object
    {
        if (string.IsNullOrEmpty(id) || Instance == null) return null;
        Instance.BuildLookups();
        if (Instance.byId.TryGetValue(id, out var asset) && asset is T typed) return typed;

        Debug.LogWarning($"Save: no {typeof(T).Name} with ID '{id}' any more - skipped.");
        return null;
    }

    private void BuildLookups()
    {
        if (byId != null) return;

        byId = new Dictionary<string, UnityEngine.Object>();
        byAsset = new Dictionary<UnityEngine.Object, string>();
        foreach (var e in entries)
        {
            if (e == null || e.asset == null || string.IsNullOrEmpty(e.id)) continue;
            byId[e.id] = e.asset;
            byAsset[e.asset] = e.id;
        }
    }

#if UNITY_EDITOR
    /// <summary>Editor only (SaveAssetDatabaseBuilder).</summary>
    public void EditorSetEntries(List<Entry> newEntries, MealVisualConfig visuals)
    {
        entries = newEntries;
        if (visuals != null) mealVisualConfig = visuals;
        byId = null;
        byAsset = null;
    }

    public List<Entry> EditorEntries => entries;
#endif
}
