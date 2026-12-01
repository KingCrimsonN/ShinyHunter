/// <summary>
/// Anything whose state belongs in a save slot. Each implementer owns one
/// section of the slot file (SaveKey) and writes plain data only - numbers,
/// strings, enums, and [Serializable] classes of those. Asset references
/// (CreatureData, ToolData...) are written as IDs from SaveAssetDatabase,
/// never as objects.
///
/// Register in Awake (after the singleton check) with SaveManager.Register,
/// unregister in OnDestroy. Registration is static, so wake order doesn't matter.
///
/// Load is only called with data from an existing slot, on a FRESH session
/// (the managers were just created from the Hub scene) - so it can assume
/// it starts from the new-game state and only has to apply what was saved.
/// It must raise the usual change events so open UI refreshes.
/// </summary>
public interface ISaveable
{
    /// <summary>Unique, stable name of this section in the slot file. Never rename it once players have saves.</summary>
    string SaveKey { get; }

    void Save(SaveSection section);

    void Load(SaveSection section);
}
