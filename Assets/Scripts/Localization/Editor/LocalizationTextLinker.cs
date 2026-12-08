using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.Localization;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.Localization.Components;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

/// <summary>
/// Tools > ShinyHunt > Localization > Link Text To Tables.
///
/// Collects first (LocalizationTextCollector), then connects the game to the tables:
///   - fixed labels get a Localize String Event (the package's own component), in
///     the prefab they belong to or in the scene
///   - data assets, and UI components with texts of their own, get their hidden
///     TextLinks filled in
///
/// Safe to run again, and needed after changing or adding text. Only files with
/// something to change are saved. A label linked by hand to another entry is kept.
/// </summary>
public static class LocalizationTextLinker
{
    [MenuItem("Tools/ShinyHunt/Localization/Link Text To Tables", true)]
    private static bool CanLink() => !EditorApplication.isPlayingOrWillChangePlaymode && !EditorApplication.isCompiling;

    [MenuItem("Tools/ShinyHunt/Localization/Link Text To Tables")]
    private static void LinkFromMenu()
    {
        if (!EditorUtility.DisplayDialog("Localization",
                "Collects the game's text into the tables, then links labels and data assets to them.\n\n" +
                "This edits prefabs, scenes and data assets. Commit your work first, so it's easy to undo.", "Link", "Cancel")) return;

        // Scenes and prefabs are read from disk, and saved at the end.
        StageUtility.GoToMainStage();
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        if (PrefabStageUtility.GetCurrentPrefabStage() != null || LoadedScenes().Any(s => s.isDirty))
        {
            EditorUtility.DisplayDialog("Localization", "Save or discard your open changes first.", "OK");
            return;
        }

        if (EditorUtility.DisplayDialog("Localization", Link(), "Open Tables", "Close"))
            EditorApplication.ExecuteMenuItem("Window/Asset Management/Localization Tables");
    }

    /// <summary>Does everything and returns a summary.</summary>
    public static string Link()
    {
        LocalizationTextCollector.Collect(out var log, out var result);
        try
        {
            EditorUtility.DisplayProgressBar("Localization", "Linking...", 0.5f);
            foreach (var asset in LocalizationTextCollector.DataAssets())
                if (SetTextLinks(asset, LocalizationTextCollector.TextsOf(asset), log)) result.linked.Add(AssetDatabase.GetAssetPath(asset));

            // Inner prefabs first, so the ones using them see the links they inherit.
            foreach (var path in result.prefabs.OrderBy(p => AssetDatabase.GetDependencies(p, true).Length)) LinkPrefab(path, log, result);
            foreach (var path in result.scenes) LinkScene(path, log, result);

            EditorUtility.SetDirty(log);
            AssetDatabase.SaveAssets();
            return LocalizationTextCollector.WriteReport(result);
        }
        finally
        {
            EditorUtility.ClearProgressBar();
        }
    }

    // ---------------- Files ----------------

    private static void LinkPrefab(string path, CollectedTextLog log, LocalizationTextCollector.Result result)
    {
        if (!HasTexts(path, new[] { AssetDatabase.LoadAssetAtPath<GameObject>(path) }, result)) return;

        var root = PrefabUtility.LoadPrefabContents(path);
        try
        {
            if (LinkObjects(path, new[] { root }, log, result)) PrefabUtility.SaveAsPrefabAsset(root, path);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    private static void LinkScene(string path, CollectedTextLog log, LocalizationTextCollector.Result result)
    {
        // Tried on a copy that's thrown away: most scenes have nothing to change and needn't be opened and saved.
        var preview = EditorSceneManager.OpenPreviewScene(path);
        bool changes;
        try
        {
            var roots = preview.GetRootGameObjects();
            changes = HasTexts(path, roots, result) && LinkObjects(path, roots, log, result, true);
        }
        finally
        {
            EditorSceneManager.ClosePreviewScene(preview);
        }
        if (!changes) return;

        var scene = SceneManager.GetSceneByPath(path);
        bool wasLoaded = scene.isLoaded;
        if (!wasLoaded) scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
        try
        {
            LinkObjects(path, scene.GetRootGameObjects(), log, result);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }
        finally
        {
            if (!wasLoaded) EditorSceneManager.CloseScene(scene, true);
        }
    }

    private static bool HasTexts(string path, GameObject[] roots, LocalizationTextCollector.Result result) =>
        result.labels.Any(l => l.file == path) || roots.Any(r => r != null && LocalizationTextCollector.ComponentTexts(r).Any());

    private static IEnumerable<Scene> LoadedScenes() => Enumerable.Range(0, SceneManager.sceneCount).Select(SceneManager.GetSceneAt);

    // ---------------- Links ----------------

    /// <returns>True if anything changed.</returns>
    /// <param name="trial">On a copy: nothing is reported or remembered.</param>
    private static bool LinkObjects(string path, GameObject[] roots, CollectedTextLog log, LocalizationTextCollector.Result result, bool trial = false)
    {
        bool changed = false;
        foreach (var root in roots)
        {
            foreach (var (component, texts) in LocalizationTextCollector.ComponentTexts(root))
            {
                if (!SetTextLinks(component, texts, log)) continue;
                changed = true;
                if (!trial) result.linked.Add($"{Path.GetFileNameWithoutExtension(path)}: {component.name} ({component.GetType().Name})");
            }
        }

        var labels = roots.Select(r => r.GetComponentsInChildren<TMP_Text>(true)).ToArray();
        foreach (var info in result.labels.Where(l => l.file == path))
            if (LinkLabel(labels[info.root][info.index], info, log, result, trial)) changed = true;
        return changed;
    }

    private static bool LinkLabel(TMP_Text label, LocalizationTextCollector.Label info, CollectedTextLog log, LocalizationTextCollector.Result result, bool trial)
    {
        var localizer = label.GetComponent<LocalizeStringEvent>();
        long id = info.text != null ? FindEntry(LocalizationTextCollector.UI, info.text, log) : 0;
        if (localizer == null && id == 0) return false;

        long current = CurrentEntry(localizer);
        var remembered = log.labelLinks.Find(l => l.label == info.source);

        if (localizer != null && current != 0 && current != id)
        {
            var inherited = PrefabUtility.GetCorrespondingObjectFromSource(localizer);
            bool byTool = (remembered != null && remembered.id == current) || CurrentEntry(inherited) == current;
            if (!byTool)
            {
                if (!trial) result.linkedByHand.Add($"{info.where} \"{info.text}\"");
                return false;
            }
        }

        if (id == 0)
        {
            // A number, or an entry that was deleted from the table: the label keeps what's typed in it.
            if (!localizer.enabled) return false;
            localizer.enabled = false;
            Save(localizer);
            return true;
        }

        if (!trial)
        {
            if (remembered == null) log.labelLinks.Add(remembered = new CollectedTextLog.LabelLink { label = info.source });
            remembered.id = id;
        }
        if (current == id) return false;

        if (localizer == null)
        {
            // What the package's own "Localize" menu does.
            localizer = label.gameObject.AddComponent<LocalizeStringEvent>();
            var setText = (UnityAction<string>)Delegate.CreateDelegate(typeof(UnityAction<string>), label, label.GetType().GetProperty("text").GetSetMethod());
            UnityEventTools.AddPersistentListener(localizer.OnUpdateString, setText);
            localizer.OnUpdateString.SetPersistentListenerState(0, UnityEventCallState.EditorAndRuntime);
        }
        var collection = LocalizationEditorSettings.GetStringTableCollection(LocalizationTextCollector.UI);
        localizer.StringReference.SetReference(collection.TableCollectionNameReference, id);
        localizer.enabled = true;
        Save(localizer);
        if (!trial) result.linked.Add($"{info.where} -> {collection.SharedData.GetKey(id)}");
        return true;
    }

    private static void Save(Object target)
    {
        EditorUtility.SetDirty(target);
        PrefabUtility.RecordPrefabInstancePropertyModifications(target);
    }

    /// <summary>The table entry a label shows now. 0 = none, or one that no longer exists.</summary>
    private static long CurrentEntry(LocalizeStringEvent localizer)
    {
        if (localizer == null || localizer.StringReference == null || localizer.StringReference.IsEmpty) return 0;
        var collection = LocalizationEditorSettings.GetStringTableCollection(localizer.StringReference.TableReference);
        var entry = collection != null ? collection.SharedData.GetEntryFromReference(localizer.StringReference.TableEntryReference) : null;
        return entry != null ? entry.Id : 0;
    }

    /// <summary>Fills the hidden textLinks field of an asset or component. True if it changed.</summary>
    private static bool SetTextLinks(Object target, List<LocalizationTextCollector.Found> texts, CollectedTextLog log)
    {
        var data = new SerializedObject(target);
        var property = data.FindProperty("textLinks");
        if (property == null)
        {
            Debug.LogError($"Localization: {target.GetType().Name} has no textLinks field - see TextLinks.", target);
            return false;
        }

        string table = texts.Count > 0 ? texts[0].table : "";
        var wanted = texts.Select(t => (hash: TextLinks.Hash(t.text), id: FindEntry(t.table, t.text, log))).Where(l => l.id != 0).Distinct().ToList();

        var tableProperty = property.FindPropertyRelative("table");
        var links = property.FindPropertyRelative("links");
        bool same = links.arraySize == wanted.Count && (wanted.Count == 0 || tableProperty.stringValue == table);
        for (int i = 0; same && i < wanted.Count; i++)
        {
            var link = links.GetArrayElementAtIndex(i);
            same = link.FindPropertyRelative("hash").intValue == wanted[i].hash && link.FindPropertyRelative("id").longValue == wanted[i].id;
        }
        if (same) return false;

        tableProperty.stringValue = table;
        links.arraySize = wanted.Count;
        for (int i = 0; i < wanted.Count; i++)
        {
            var link = links.GetArrayElementAtIndex(i);
            link.FindPropertyRelative("hash").intValue = wanted[i].hash;
            link.FindPropertyRelative("id").longValue = wanted[i].id;
        }
        data.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(target);
        return true;
    }

    /// <summary>The entry a text was collected into. 0 if that was deleted from the table.</summary>
    private static long FindEntry(string table, string text, CollectedTextLog log)
    {
        var entry = log.entries.Find(e => e.table == table && e.text == text);
        return entry != null && LocalizationEditorSettings.GetStringTableCollection(table).SharedData.Contains(entry.id) ? entry.id : 0;
    }
}
