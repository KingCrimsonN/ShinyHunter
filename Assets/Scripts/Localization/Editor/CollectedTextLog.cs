using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// What LocalizationTextCollector has already put into the tables, and where each
/// text came from. It's how running the tool again can tell a new text from a
/// changed one, and leave alone what was edited or deleted in the tables.
/// LocalizationTextLinker uses it to find the entry of each text.
/// Editor only. Created by the tool - only Skipped Scenes is meant to be edited.
/// </summary>
public class CollectedTextLog : ScriptableObject
{
    [Serializable]
    public class Entry
    {
        public string table;
        public string key;
        [Tooltip("The table entry's ID - stays the same when the key is renamed.")]
        public long id;
        [TextArea] public string text;
        [Tooltip("Every place that uses this text: asset GUID + where in that asset.")]
        public List<string> sources = new List<string>();
    }

    /// <summary>The entry the tool linked a label to. A label linked to anything else was linked by hand.</summary>
    [Serializable]
    public class LabelLink
    {
        public string label;
        public long id;
    }

    [Tooltip("Scenes in the build list whose labels aren't collected (old or test scenes).")]
    public List<string> skippedScenes = new List<string> { "Assets/Scenes/Hub_new.unity" };

    public List<Entry> entries = new List<Entry>();
    public List<LabelLink> labelLinks = new List<LabelLink>();
}
