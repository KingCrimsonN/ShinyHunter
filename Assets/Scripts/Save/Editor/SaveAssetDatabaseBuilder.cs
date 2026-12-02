using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

/// <summary>
/// Keeps Assets/Resources/SaveAssetDatabase.asset up to date: every
/// CreatureData, ToolData, ResourceData and DialogueData in the project, keyed
/// by asset GUID. Runs on entering Play mode and before builds (and from the
/// menu), creating the asset if it doesn't exist. Only writes when something changed.
/// </summary>
[InitializeOnLoad]
public class SaveAssetDatabaseBuilder : IPreprocessBuildWithReport
{
    private const string AssetPath = "Assets/Resources/SaveAssetDatabase.asset";

    /// <summary>Asset types a save can reference. Add a type here if a new ISaveable needs to save references to it.</summary>
    private static readonly string[] SavedTypes = { "CreatureData", "ToolData", "ResourceData", "DialogueData" };

    static SaveAssetDatabaseBuilder()
    {
        EditorApplication.playModeStateChanged += state =>
        {
            if (state == PlayModeStateChange.ExitingEditMode) Rebuild(false);
        };
    }

    public int callbackOrder => 0;
    public void OnPreprocessBuild(BuildReport report) => Rebuild(false);

    [MenuItem("Tools/ShinyHunt/Save/Rebuild Asset Database")]
    private static void RebuildFromMenu() => Rebuild(true);

    [MenuItem("Tools/ShinyHunt/Save/Open Save Folder")]
    private static void OpenSaveFolder() => EditorUtility.RevealInFinder(Application.persistentDataPath);

    public static void Rebuild(bool log)
    {
        var database = AssetDatabase.LoadAssetAtPath<SaveAssetDatabase>(AssetPath);
        if (database == null)
        {
            database = ScriptableObject.CreateInstance<SaveAssetDatabase>();
            AssetDatabase.CreateAsset(database, AssetPath);
        }

        var entries = new List<SaveAssetDatabase.Entry>();
        foreach (var type in SavedTypes)
        {
            foreach (var guid in AssetDatabase.FindAssets("t:" + type))
            {
                var asset = AssetDatabase.LoadMainAssetAtPath(AssetDatabase.GUIDToAssetPath(guid));
                if (asset != null && asset.GetType().Name == type)
                    entries.Add(new SaveAssetDatabase.Entry { id = guid, asset = asset });
            }
        }
        entries = entries.OrderBy(e => e.id).ToList(); // stable order = clean diffs

        MealVisualConfig visuals = database.mealVisualConfig;
        if (visuals == null)
        {
            var found = AssetDatabase.FindAssets("t:MealVisualConfig");
            if (found.Length == 1)
                visuals = AssetDatabase.LoadAssetAtPath<MealVisualConfig>(AssetDatabase.GUIDToAssetPath(found[0]));
        }

        bool changed = visuals != database.mealVisualConfig || !SameEntries(database.EditorEntries, entries);
        if (changed)
        {
            database.EditorSetEntries(entries, visuals);
            EditorUtility.SetDirty(database);
            AssetDatabase.SaveAssetIfDirty(database);
        }

        if (log) Debug.Log($"SaveAssetDatabase: {entries.Count} assets{(changed ? " (updated)" : " (no change)")}.");
    }

    private static bool SameEntries(List<SaveAssetDatabase.Entry> a, List<SaveAssetDatabase.Entry> b)
    {
        if (a == null || a.Count != b.Count) return false;
        for (int i = 0; i < a.Count; i++)
            if (a[i] == null || a[i].id != b[i].id || a[i].asset != b[i].asset) return false;
        return true;
    }
}
