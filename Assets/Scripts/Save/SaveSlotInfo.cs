using System;

/// <summary>
/// The summary of a slot shown in the slot menu - stored in the slot file under
/// its own key ("Meta.info") so the menu can list slots without loading the rest.
/// </summary>
[Serializable]
public class SaveSlotInfo
{
    /// <summary>0-based slot index.</summary>
    public int slot;
    /// <summary>Player-chosen name; empty = "Save Slot N".</summary>
    public string name;
    /// <summary>Local time of the last save, as DateTime.Ticks (a plain long serialises everywhere).</summary>
    public long lastPlayedTicks;
    public double playTimeSeconds;
    /// <summary>SaveSystem.CurrentVersion when written.</summary>
    public int version;

    public DateTime LastPlayed => new DateTime(lastPlayedTicks, DateTimeKind.Local);

    public string DisplayName => string.IsNullOrWhiteSpace(name) ? SaveSystem.DefaultSlotName(slot) : name;

    /// <summary>"3h 12m", "12m", "45s".</summary>
    public string PlayTimeText
    {
        get
        {
            var t = TimeSpan.FromSeconds(playTimeSeconds);
            if (t.TotalHours >= 1) return $"{(int)t.TotalHours}h {t.Minutes:00}m";
            if (t.TotalMinutes >= 1) return $"{t.Minutes}m";
            return $"{t.Seconds}s";
        }
    }
}
