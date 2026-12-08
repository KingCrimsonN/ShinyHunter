using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.Localization.Settings;

/// <summary>
/// Connects the English texts typed in an asset or component to their entries in
/// a localization table. Give the class a hidden "textLinks" field, read its texts
/// through Get, and add them to the rules in LocalizationTextCollector. The links
/// are filled in by Tools > ShinyHunt > Localization > Link Text To Tables.
///
/// A link belongs to the TEXT, not to a field or array index: after editing a text
/// (or reordering dialogue lines) the game shows what was typed, never another
/// text's translation - until the tool has run again.
/// </summary>
[Serializable]
public class TextLinks
{
    [Serializable]
    public struct Link
    {
        public int hash; // of the English text
        public long id;  // table entry
    }

    [SerializeField] private string table;
    [SerializeField] private List<Link> links = new List<Link>();

    /// <summary>The text in the current language - or as it was passed in, if it isn't linked or translated.</summary>
    public string Get(string english)
    {
        if (string.IsNullOrEmpty(english) || links.Count == 0 || !Application.isPlaying || !LocalizationSettings.HasSettings) return english;

        int hash = Hash(english);
        foreach (var link in links)
        {
            if (link.hash != hash) continue;
            var entry = LocalizationSettings.StringDatabase.GetTableEntry(table, link.id).Entry;
            return entry != null && !string.IsNullOrEmpty(entry.Value) ? entry.Value : english;
        }
        return english;
    }

    /// <summary>For dates in the game's language rather than the computer's.</summary>
    public static CultureInfo Culture
    {
        get
        {
            var locale = LocalizationSettings.HasSettings ? LocalizationSettings.SelectedLocale : null;
            return (locale != null ? locale.Identifier.CultureInfo : null) ?? CultureInfo.CurrentCulture;
        }
    }

    /// <summary>How texts are compared and stored in the tables: without spaces and line breaks around them.</summary>
    public static string Clean(string text) => (text ?? "").Replace("\r\n", "\n").Trim();

    public static int Hash(string text) => Animator.StringToHash(Clean(text));
}
