using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using TMPro;
using UnityEditor;
using UnityEditor.Localization;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Components;
using UnityEngine.Localization.Metadata;
using UnityEngine.Localization.Settings;
using UnityEngine.Localization.Tables;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Tools > ShinyHunt > Localization > Collect Text Into Tables.
///
/// First run: creates everything the Localization package needs in
/// Assets/Localization (settings, the three languages, the string tables).
/// Every run: copies the game's English text into the tables:
///   - data assets: the fields in AssetRules
///   - inspector texts on UI components: ComponentRules
///   - fixed TMP labels in the build's scenes and the prefabs they use. Labels a
///     script has a reference to are skipped (the script writes them) - the report
///     lists them.
///
/// Only READS the game: connecting it to the tables is LocalizationTextLinker's job
/// (which runs this first). The same text in one table is one entry.
///
/// Safe to run again any time. New text is added; changed text updates English
/// (unless that was edited in the table); translations are never touched; an
/// entry deleted from a table stays deleted. See CollectedTextLog.
/// </summary>
public static class LocalizationTextCollector
{
    public const string Root = "Assets/Localization";
    public const string LogPath = Root + "/Editor/CollectedText.asset";
    public const string ReportPath = Root + "/Editor/CollectReport.txt";

    private const string Source = "en";

    /// <summary>Same order as GameSettings.Language.</summary>
    private static readonly string[] Languages = { Source, "es", "ca" };

    internal const string UI = "UI";
    private const string Creatures = "Creatures", Items = "Items", Dialogue = "Dialogue";
    private static readonly string[] Tables = { UI, Creatures, Items, Dialogue };

    private class Rule
    {
        public Type type;
        public string field;   // "lines" also covers arrays, "choices.label" a field of every array element
        public string table;
        public string nameField; // keys start with this field's text; null = the asset's name, "" = nothing
        public string key;
        public string comment; // for the translator. {0} = asset name, {1} = its nameField
        public bool anyText;   // also collect texts without a word in them, like "{0} {1}"
    }

    /// <summary>Text in ScriptableObjects. A new text field or data type = a new line here.</summary>
    private static readonly Rule[] AssetRules =
    {
        new Rule { type = typeof(CreatureData), field = "creatureName", table = Creatures, nameField = "creatureName", key = "name", comment = "Critter name" },
        new Rule { type = typeof(CreatureData), field = "description", table = Creatures, nameField = "creatureName", key = "description", comment = "{1}: CritterDex description" },
        new Rule { type = typeof(CreatureData), field = "note", table = Creatures, nameField = "creatureName", key = "note", comment = "{1}: CritterDex note" },
        new Rule { type = typeof(CritterFrames), field = "familyDescriptions", table = Creatures, key = "family", comment = "Critter family description" },
        new Rule { type = typeof(ResourceData), field = "resourceName", table = Items, nameField = "resourceName", key = "name", comment = "Ingredient name" },
        new Rule { type = typeof(ResourceData), field = "description", table = Items, nameField = "resourceName", key = "description", comment = "{1}: ingredient description" },
        new Rule { type = typeof(ToolData), field = "toolName", table = Items, nameField = "toolName", key = "name", comment = "Tool name" },
        new Rule { type = typeof(ToolData), field = "description", table = Items, nameField = "toolName", key = "description", comment = "{1}: tool description" },
        new Rule { type = typeof(DialogueData), field = "npcName", table = Dialogue, key = "speaker", comment = "Speaker name" },
        new Rule { type = typeof(DialogueNodeData), field = "lines", table = Dialogue, key = "line", comment = "{0}: spoken line" },
        new Rule { type = typeof(DialogueNodeData), field = "choices.label", table = Dialogue, key = "choice", comment = "{0}: the player's answer (button)" },
        new Rule { type = typeof(MealCalculationConfig), field = "defaultMealName", table = Items, nameField = "", key = "meal.default", comment = "Name of the meal that's always available" },
        new Rule { type = typeof(TutorialData), field = "title", table = UI, key = "title", comment = "{0}: tutorial title" },
        new Rule { type = typeof(TutorialData), field = "pages.text", table = UI, key = "page", comment = "{0}: tutorial text" },
        Text("interact", "Shown when looking at something usable"),
        Text("notEnoughMoney", "Shop message"),
        Text("inventoryFullRefund", "Shop message. {{0}} = how many didn't fit and were paid back"),
        Text("nothingToSell", "Selling screen: the category is empty"),
        Text("keepOneTool", "Selling screen: the last doll can't be sold"),
        Text("bowlsFull", "Cooking message"),
        Text("noIngredients", "Cooking message"),
        Text("noMeals", "Choosing a meal before an expedition"),
        Text("saveSlot", "{{0}} = the slot's number"),
        Text("yes", "Yes/No"),
        Text("no", "Yes/No"),
        Text("rarities", "Critter rarity"),
        Text("families", "Critter family, one word. Used with a power: \"Bug Encounter Power\""),
        Text("scents", "A scent (adjective: smells sweet, fresh...)"),
        Text("powers", "A meal's power"),
        Text("powerWithFamily", "{{0}} = family (Bug), {{1}} = power (Encounter Power). Change the order or add words if needed", true),
        Text("qualityLevels", "Graphics quality in the settings"),
    };

    private static Rule Text(string field, string comment, bool anyText = false) =>
        new Rule { type = typeof(GameTexts), field = field, table = UI, nameField = "", key = ObjectNames.NicifyVariableName(field).ToLowerInvariant().Replace(' ', '_'), comment = comment, anyText = anyText };

    /// <summary>Text typed into UI components in prefabs and scenes. They all go to the UI table.</summary>
    private static readonly Rule[] ComponentRules =
    {
        new Rule { type = typeof(SaveSlotMenuUI), field = "loadTitle" },
        new Rule { type = typeof(SaveSlotMenuUI), field = "newGameTitle" },
        new Rule { type = typeof(SaveSlotMenuUI), field = "overwriteFormat" },
        new Rule { type = typeof(SettingsMenuUI), field = "windowModeLabels" },
        new Rule { type = typeof(CritterViewToggleButton), field = "showGroupedText" },
        new Rule { type = typeof(CritterViewToggleButton), field = "showIndividualText" },
        new Rule { type = typeof(MealDetailsUI), field = "emptyHint" },
        new Rule { type = typeof(CapturePopupUI), field = "nameFormats" },
    };

    /// <summary>Unity's default texts: a label nobody has filled in yet.</summary>
    private static readonly HashSet<string> Placeholders =
        new HashSet<string> { "New Text", "Button", "Label", "Toggle", "Option A", "Option B", "Option C", "Enter text..." };

    internal class Found
    {
        public string table, key, comment, text, source;
    }

    /// <summary>A TMP label in a prefab or scene, found again by its position among all labels of its root.</summary>
    internal class Label
    {
        public string file, where, source;
        public int root, index;
        public string text; // null = changed here to something that isn't collected (a number...)
    }

    internal class Result
    {
        public readonly List<Label> labels = new List<Label>();
        public string[] scenes, prefabs;
        public readonly List<string> linked = new List<string>(), linkedByHand = new List<string>(), conflicts = new List<string>();
        public readonly List<string> added = new List<string>(), changed = new List<string>(), recheck = new List<string>(),
            kept = new List<string>(), unused = new List<string>(), skipped = new List<string>();
    }

    // ---------------- Menu ----------------

    [MenuItem("Tools/ShinyHunt/Localization/Collect Text Into Tables", true)]
    private static bool CanCollect() => !EditorApplication.isPlayingOrWillChangePlaymode && !EditorApplication.isCompiling;

    [MenuItem("Tools/ShinyHunt/Localization/Collect Text Into Tables")]
    private static void CollectFromMenu()
    {
        string summary = Collect(out _, out _);
        if (EditorUtility.DisplayDialog("Localization", summary, "Open Tables", "Close"))
            EditorApplication.ExecuteMenuItem("Window/Asset Management/Localization Tables");
    }

    /// <summary>Sets up what's missing, collects everything and returns a summary. The details go to ReportPath.</summary>
    internal static string Collect(out CollectedTextLog log, out Result result)
    {
        try
        {
            // A language previewed in the editor shows up in the labels - it must not be collected as English.
            if (LocalizationEditorSettings.ActiveLocalizationSettings != null) LocalizationSettings.SelectedLocale = null;

            EditorUtility.DisplayProgressBar("Localization", "Setting up...", 0f);
            var collections = SetUp(out var newTables);
            log = LoadLog();
            log.entries.RemoveAll(e => newTables.Contains(e.table)); // the table was deleted: start it over

            result = new Result();
            var found = new List<Found>();
            CollectAssets(found);
            CollectInterface(log, found, result);

            foreach (var table in Tables)
                Merge(collections[table], log, found.Where(f => f.table == table).ToList(), result);

            EditorUtility.SetDirty(log);
            AssetDatabase.SaveAssets();
            return WriteReport(result);
        }
        finally
        {
            EditorUtility.ClearProgressBar();
        }
    }

    // ---------------- Setup ----------------

    /// <summary>Creates only what doesn't exist yet - existing settings, languages and tables are kept as they are.</summary>
    private static Dictionary<string, StringTableCollection> SetUp(out HashSet<string> newTables)
    {
        Directory.CreateDirectory(Root + "/Editor");
        Directory.CreateDirectory(Root + "/Languages");
        Directory.CreateDirectory(Root + "/Tables");
        AssetDatabase.Refresh();

        bool newSettings = LocalizationEditorSettings.ActiveLocalizationSettings == null;
        if (newSettings)
        {
            var settings = ScriptableObject.CreateInstance<LocalizationSettings>();
            // The game's own Settings decide the language, not the computer's: start in English until they're connected.
            var selectors = settings.GetStartupLocaleSelectors();
            selectors.RemoveAll(s => s is SystemLocaleSelector);
            foreach (var selector in selectors.OfType<SpecificLocaleSelector>()) selector.LocaleId = Source;
            settings.GetStringDatabase().UseFallback = true; // not translated yet = show English
            LoadAtOnce(settings);
            AssetDatabase.CreateAsset(settings, Root + "/LocalizationSettings.asset");
            LocalizationEditorSettings.ActiveLocalizationSettings = settings;
        }

        else LoadAtOnce(LocalizationEditorSettings.ActiveLocalizationSettings);

        if (Resources.Load<GameTexts>(GameTexts.ResourceName) == null)
            AssetDatabase.CreateAsset(ScriptableObject.CreateInstance<GameTexts>(), $"Assets/Resources/{GameTexts.ResourceName}.asset");

        foreach (var code in Languages)
        {
            if (LocalizationEditorSettings.GetLocale(code) != null) continue;
            var locale = Locale.CreateLocale(new LocaleIdentifier(code));
            AssetDatabase.CreateAsset(locale, $"{Root}/Languages/{locale.Identifier}.asset");
            if (code != Source) locale.Metadata.AddMetadata(new FallbackLocale(LocalizationEditorSettings.GetLocale(Source)));
            EditorUtility.SetDirty(locale);
            LocalizationEditorSettings.AddLocale(locale);
        }

        newTables = new HashSet<string>();
        var collections = new Dictionary<string, StringTableCollection>();
        foreach (var table in Tables)
        {
            var collection = LocalizationEditorSettings.GetStringTableCollection(table);
            if (collection == null)
            {
                collection = LocalizationEditorSettings.CreateStringTableCollection(table, $"{Root}/Tables/{table}");
                collection.SetPreloadTableFlag(true); // loaded at startup, so texts are there at once
                newTables.Add(table);
            }
            foreach (var code in Languages)
                if (!collection.ContainsTable(code)) collection.AddNewTable(code);
            collections[table] = collection;
        }
        return collections;
    }

    /// <summary>Ready on the first frame, so labels don't flash in English first.</summary>
    private static void LoadAtOnce(LocalizationSettings settings)
    {
        var data = new SerializedObject(settings);
        data.FindProperty("m_InitializeSynchronously").boolValue = true;
        data.ApplyModifiedPropertiesWithoutUndo();
    }

    private static CollectedTextLog LoadLog()
    {
        var log = AssetDatabase.LoadAssetAtPath<CollectedTextLog>(LogPath);
        if (log != null) return log;
        log = ScriptableObject.CreateInstance<CollectedTextLog>();
        AssetDatabase.CreateAsset(log, LogPath);
        return log;
    }

    // ---------------- Finding text ----------------

    private static void CollectAssets(List<Found> found)
    {
        foreach (var asset in DataAssets()) found.AddRange(TextsOf(asset));
    }

    /// <summary>Every asset with text in it.</summary>
    internal static IEnumerable<ScriptableObject> DataAssets()
    {
        foreach (var type in AssetRules.Select(r => r.type).Append(typeof(MealVisualConfig)).Distinct())
        {
            var paths = AssetDatabase.FindAssets("t:" + type.Name).Select(AssetDatabase.GUIDToAssetPath).OrderBy(p => p, StringComparer.Ordinal);
            foreach (var path in paths)
                if (AssetDatabase.LoadAssetAtPath(path, type) is ScriptableObject asset) yield return asset;
        }
    }

    internal static List<Found> TextsOf(ScriptableObject asset)
    {
        var found = new List<Found>();
        var data = new SerializedObject(asset);
        string guid = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(asset));

        foreach (var rule in AssetRules.Where(r => r.type == asset.GetType()))
        {
            string title = string.IsNullOrEmpty(rule.nameField) ? "" : Clean(data.FindProperty(rule.nameField).stringValue);
            string owner = rule.nameField == "" ? ""
                : Slug(title.Length > 0 ? title : Regex.Replace(asset.name, "(?<=[a-z])(?=[A-Z])", " ")) + "."; // AuntieStart -> auntie_start
            foreach (var property in Strings(data, rule.field))
            {
                int index = ArrayIndex(property.propertyPath);
                Add(found, rule.table, $"{owner}{rule.key}{(index >= 0 ? "_" + (index + 1) : "")}",
                    string.Format(rule.comment, asset.name, title), property.stringValue, guid + ":" + property.propertyPath, rule.anyText);
            }
        }

        if (asset is MealVisualConfig meals)
            foreach (var meal in meals.AllMealNames())
                Add(found, Items, "meal." + Slug(meal.name), "Meal name: what the meal does + the dish", meal.name, guid + ":" + meal.id);
        return found;
    }

    private static void CollectInterface(CollectedTextLog log, List<Found> found, Result result)
    {
        var scenes = EditorBuildSettings.scenes.Where(s => s.enabled && !log.skippedScenes.Contains(s.path) && File.Exists(s.path))
            .Select(s => s.path).ToArray();
        var prefabs = AssetDatabase.GetDependencies(scenes, true).Where(p => p.EndsWith(".prefab"))
            .OrderBy(p => p, StringComparer.Ordinal).ToArray();

        result.scenes = scenes;
        result.prefabs = prefabs;

        var files = new List<(string path, GameObject[] roots)>();
        var opened = new List<Scene>();
        try
        {
            foreach (var path in prefabs)
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (prefab != null) files.Add((path, new[] { prefab }));
            }
            for (int i = 0; i < scenes.Length; i++)
            {
                EditorUtility.DisplayProgressBar("Localization", "Reading " + Path.GetFileName(scenes[i]), (float)i / scenes.Length);
                var scene = EditorSceneManager.OpenPreviewScene(scenes[i]); // separate from the scenes open in the editor
                opened.Add(scene);
                files.Add((scenes[i], scene.GetRootGameObjects()));
            }

            // All files first: a scene's script can write a label that lives in a prefab.
            var writers = new Dictionary<TMP_Text, string>();
            foreach (var file in files)
                foreach (var root in file.roots) FindWriters(root, writers);

            foreach (var file in files)
                for (int i = 0; i < file.roots.Length; i++) CollectFrom(file.path, file.roots[i], i, writers, found, result);
        }
        finally
        {
            foreach (var scene in opened) EditorSceneManager.ClosePreviewScene(scene);
        }
    }

    /// <summary>Labels a script refers to, or sits on: the script sets their text, so what's typed in them is only a placeholder.</summary>
    private static void FindWriters(GameObject root, Dictionary<TMP_Text, string> writers)
    {
        foreach (var component in root.GetComponentsInChildren<MonoBehaviour>(true))
        {
            if (component == null || component is TMP_Text || component is TMP_SubMeshUI || component is LocalizeStringEvent) continue;

            if (component.GetType().Assembly == typeof(CreatureData).Assembly && component.TryGetComponent(out TMP_Text own))
                Mark(own, component.GetType().Name);

            var property = new SerializedObject(component).GetIterator();
            while (property.Next(true))
            {
                if (property.propertyType != SerializedPropertyType.ObjectReference) continue;
                if (component is Selectable && property.name == "m_TargetGraphic") continue; // only tints it
                if (property.objectReferenceValue is TMP_Text label) Mark(label, component.GetType().Name + "." + property.propertyPath);
            }
        }

        void Mark(TMP_Text label, string writer)
        {
            for (var l = label; l != null; l = PrefabUtility.GetCorrespondingObjectFromSource(l)) // in the prefab it comes from, too
                if (!writers.ContainsKey(l)) writers[l] = writer;
        }
    }

    private static void CollectFrom(string path, GameObject root, int rootIndex, Dictionary<TMP_Text, string> writers, List<Found> found, Result result)
    {
        string file = Path.GetFileNameWithoutExtension(path);
        string guid = AssetDatabase.AssetPathToGUID(path);

        var labels = root.GetComponentsInChildren<TMP_Text>(true);
        for (int i = 0; i < labels.Length; i++)
        {
            var label = labels[i];
            // Part of another prefab and unchanged here: collected from that prefab.
            if (PrefabUtility.GetCorrespondingObjectFromSource(label) != null &&
                !new SerializedObject(label).FindProperty("m_text").prefabOverride) continue;

            string where = HierarchyPath(label.transform);
            var info = new Label { file = path, where = $"{file}: {where}", source = guid + ":" + where, root = rootIndex, index = i };
            string writer = Writer(label, writers);

            if (writer != null)
            {
                if (IsText(label.text)) result.skipped.Add($"{info.where} \"{OneLine(label.text)}\" - {writer}");
                if (label.GetComponent<LocalizeStringEvent>() != null) result.conflicts.Add($"{info.where} - {writer}");
                continue;
            }

            if (IsText(label.text))
            {
                info.text = Clean(label.text);
                Add(found, UI, Slug(info.text), info.where, label.text, info.source);
            }
            result.labels.Add(info);
        }

        foreach (var rule in ComponentRules)
        {
            foreach (var component in root.GetComponentsInChildren(rule.type, true))
                found.AddRange(TextsOf(component, rule, file, guid));
        }
    }

    private static List<Found> TextsOf(Component component, Rule rule, string file, string guid)
    {
        var found = new List<Found>();
        foreach (var property in Strings(new SerializedObject(component), rule.field))
            Add(found, UI, Slug(Clean(property.stringValue)), $"{file}: {rule.type.Name}, {ObjectNames.NicifyVariableName(rule.field)}", property.stringValue,
                $"{guid}:{HierarchyPath(component.transform)}:{rule.type.Name}.{property.propertyPath}");
        return found;
    }

    /// <summary>The components under root that have texts of their own, with those texts.</summary>
    internal static IEnumerable<(Component component, List<Found> texts)> ComponentTexts(GameObject root)
    {
        foreach (var rules in ComponentRules.GroupBy(r => r.type))
            foreach (var component in root.GetComponentsInChildren(rules.Key, true))
                yield return (component, rules.SelectMany(rule => TextsOf(component, rule, "", "")).ToList());
    }

    private static string Writer(TMP_Text label, Dictionary<TMP_Text, string> writers)
    {
        for (var l = label; l != null; l = PrefabUtility.GetCorrespondingObjectFromSource(l))
            if (writers.TryGetValue(l, out var writer)) return writer;
        return null;
    }

    private static void Add(List<Found> found, string table, string key, string comment, string text, string source, bool anyText = false)
    {
        if (anyText ? string.IsNullOrWhiteSpace(text) : !IsText(text)) return;
        text = Clean(text);
        if (text.Contains("{0}") && !comment.Contains("{0}")) comment += ". The game replaces {0} - keep it";
        found.Add(new Found { table = table, key = key, comment = comment, text = text, source = source });
    }

    /// <summary>The string(s) at "field", "array" or "array.field".</summary>
    private static IEnumerable<SerializedProperty> Strings(SerializedObject data, string field)
    {
        var parts = field.Split('.');
        var property = data.FindProperty(parts[0]);
        if (property == null) { Debug.LogError($"Localization: {data.targetObject.GetType().Name} has no field '{parts[0]}' - update the rules in LocalizationTextCollector."); yield break; }
        if (property.propertyType == SerializedPropertyType.String) { yield return property; yield break; }
        for (int i = 0; i < property.arraySize; i++)
        {
            var element = property.GetArrayElementAtIndex(i);
            yield return parts.Length > 1 ? element.FindPropertyRelative(parts[1]) : element;
        }
    }

    // ---------------- Into the tables ----------------

    private static void Merge(StringTableCollection collection, CollectedTextLog log, List<Found> found, Result result)
    {
        string name = collection.TableCollectionName;
        var shared = collection.SharedData;
        var english = (StringTable)collection.GetTable(Source);
        var known = log.entries.Where(e => e.table == name).ToList();
        var open = new List<CollectedTextLog.Entry>(known); // not found in the game (yet)
        var unmatched = new List<List<Found>>();

        // Text that's already known, wherever it is now.
        foreach (var same in found.GroupBy(f => f.text).Select(g => g.ToList()))
        {
            var entry = open.FirstOrDefault(e => e.text == same[0].text);
            if (entry == null) { unmatched.Add(same); continue; }
            open.Remove(entry);
            entry.sources = Sources(same);
        }

        foreach (var same in unmatched)
        {
            var sources = Sources(same);

            // Another text in the same place as before: it was changed.
            var entry = open.FirstOrDefault(e => e.sources.Intersect(sources).Any());
            if (entry != null && shared.Contains(entry.id))
            {
                open.Remove(entry);
                Change(collection, english, entry, same[0].text, result);
                entry.sources = sources;
                continue;
            }

            string key = same[0].key;
            for (int i = 2; shared.Contains(key); i++) key = same[0].key + "_" + i;
            var row = shared.AddKey(key);
            string comment = same[0].comment;
            if (same.Count > 1) comment += $" (used in {same.Count} places)";
            row.Metadata.AddMetadata(new Comment { CommentText = comment });
            english.AddEntry(row.Id, same[0].text);
            log.entries.Add(new CollectedTextLog.Entry { table = name, key = key, id = row.Id, text = same[0].text, sources = sources });
            result.added.Add($"{name}/{key}: {OneLine(same[0].text)}");
        }

        foreach (var entry in known)
        {
            var row = shared.GetEntry(entry.id);
            if (row == null) continue; // deleted from the table on purpose: stays in the log so it isn't added again
            entry.key = row.Key;
            if (open.Contains(entry)) result.unused.Add($"{name}/{row.Key}: {OneLine(entry.text)}");
        }

        EditorUtility.SetDirty(shared);
        EditorUtility.SetDirty(english);
        LocalizationEditorSettings.EditorEvents.RaiseCollectionModified(null, collection);
    }

    private static void Change(StringTableCollection collection, StringTable english, CollectedTextLog.Entry entry, string text, Result result)
    {
        string label = $"{collection.TableCollectionName}/{collection.SharedData.GetKey(entry.id)}";
        string current = english.GetEntry(entry.id)?.Value;
        if (current != entry.text && current != text)
        {
            result.kept.Add($"{label}: the table says \"{OneLine(current)}\", the game now says \"{OneLine(text)}\"");
        }
        else
        {
            english.AddEntry(entry.id, text);
            result.changed.Add($"{label}: {OneLine(text)}");
            if (collection.StringTables.Any(t => t != english && !string.IsNullOrEmpty(t.GetEntry(entry.id)?.Value))) result.recheck.Add(label);
        }
        entry.text = text;
    }

    private static List<string> Sources(List<Found> same) => same.Select(f => f.source).Distinct().ToList();

    // ---------------- Report ----------------

    internal static string WriteReport(Result r)
    {
        var report = new StringBuilder("Written by the tools in Tools > ShinyHunt > Localization. Replaced on every run.\n");
        Section("Translations to check - their English text changed", r.recheck);
        Section("English kept - it was edited in the table, and the game's text changed as well", r.kept);
        Section("No longer found in the game - delete them in the Localization Tables window if you don't need them", r.unused);
        Section("English updated", r.changed);
        Section("Added", r.added);
        Section("A script sets these labels, but they're also linked - remove their Localize String Event", r.conflicts);
        Section("Linked by hand to another entry - left alone", r.linkedByHand);
        Section("Linked to the tables", r.linked);
        Section("Labels skipped because a script sets them", r.skipped);
        File.WriteAllText(ReportPath, report.ToString());
        AssetDatabase.ImportAsset(ReportPath);

        string summary = $"{r.added.Count} texts added, {r.changed.Count} updated.";
        if (r.recheck.Count > 0) summary += $"\n{r.recheck.Count} translations to check: their English changed.";
        if (r.kept.Count > 0) summary += $"\n{r.kept.Count} changed both in the table and in the game - the table's text was kept.";
        if (r.unused.Count > 0) summary += $"\n{r.unused.Count} are no longer found in the game.";
        if (r.linked.Count > 0) summary += $"\n{r.linked.Count} links to the tables set.";
        if (r.conflicts.Count > 0) summary += $"\n{r.conflicts.Count} linked labels are also set by a script.";
        summary += $"\n\nDetails: {ReportPath}";
        Debug.Log("Localization: " + summary, AssetDatabase.LoadAssetAtPath<TextAsset>(ReportPath));
        return summary;

        void Section(string title, List<string> lines)
        {
            if (lines.Count == 0) return;
            report.Append($"\n{title} ({lines.Count})\n");
            foreach (var line in lines) report.Append("  ").Append(line).Append('\n');
        }
    }

    // ---------------- Text helpers ----------------

    private static string Clean(string text) => TextLinks.Clean(text);

    /// <summary>Not empty, a number, a single key ("E"), a version or Unity's default text.</summary>
    private static bool IsText(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return false;
        text = Clean(text);
        return Regex.IsMatch(text, @"\p{L}{2}") && !Regex.IsMatch(text, @"^\d+\.\d+") && !Placeholders.Contains(text);
    }

    /// <summary>"Select a Save Slot" -> "select_a_save_slot", at most six words.</summary>
    private static string Slug(string text)
    {
        text = Regex.Replace(text, "<[^>]*>", "").Replace("'", "").Replace("\u2019", "").Replace("\u00b4", "").ToLowerInvariant();
        var words = Regex.Matches(text, @"[\p{L}\p{N}]+").Cast<Match>().Select(m => m.Value).Take(6);
        string slug = string.Join("_", words);
        return slug.Length > 0 ? slug : "text";
    }

    private static int ArrayIndex(string propertyPath)
    {
        var match = Regex.Match(propertyPath, @"\[(\d+)\]");
        return match.Success ? int.Parse(match.Groups[1].Value) : -1;
    }

    private static string OneLine(string text)
    {
        text = Regex.Replace(text ?? "", @"\s+", " ").Trim();
        return text.Length > 100 ? text.Substring(0, 100) + "..." : text;
    }

    /// <summary>"Canvas/Panel/Text (TMP)#2": the number tells siblings with the same name apart.</summary>
    private static string HierarchyPath(Transform t)
    {
        if (t.parent == null) return t.name;
        int same = 0;
        for (int i = 0; i < t.GetSiblingIndex(); i++)
            if (t.parent.GetChild(i).name == t.name) same++;
        return $"{HierarchyPath(t.parent)}/{t.name}{(same > 0 ? "#" + (same + 1) : "")}";
    }
}
