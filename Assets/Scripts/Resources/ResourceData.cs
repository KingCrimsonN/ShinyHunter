using UnityEngine;

/// <summary>
/// A single resource type - the output of turning a captured creature into
/// ingredients. Each rarity of a species yields a DIFFERENT ResourceData
/// (e.g. "Rabbit Fur (Rare)" is a separate asset from "Rabbit Fur (Legendary)"),
/// so rarity lives on the resource itself rather than needing a separate key.
/// </summary>
[CreateAssetMenu(fileName = "NewResource", menuName = "ShinyHunt/Resource Data")]
public class ResourceData : ScriptableObject
{
    [Header("Identity")]
    public string resourceName;
    public Sprite icon;
    [TextArea] public string description;

    [SerializeField, HideInInspector] private TextLinks textLinks = new TextLinks();

    /// <summary>The texts above in the current language - for anything shown to the player.</summary>
    public string DisplayName => textLinks.Get(resourceName);
    public string DisplayDescription => textLinks.Get(description);

    [Tooltip("Which creature rarity this resource is extracted from. Should match the CreatureData.resources slot it's assigned to.")]
    public CreatureData.Rarity rarity = CreatureData.Rarity.Normal;

    [Tooltip("Which creature family this resource came from - drives which meal modifier this ingredient contributes toward.")]
    public IngredientFamily family;

    [Header("Scents (meal ingredient values)")]
    [Tooltip("Resources have their own scent values, independent of the creature they came from.")]
    public float sweetScent;
    public float freshScent;
    public float marineScent;
    public float metallicScent;
    public float putridScent;

    [Header("Stacking")]
    [Min(1)] public int maxStack = 20;

    /// <summary>This ingredient's value on one scent axis - lets UI loop over ScentType instead of hand-picking the five fields.</summary>
    public float GetScent(ScentType type)
    {
        switch (type)
        {
            case ScentType.Sweet: return sweetScent;
            case ScentType.Fresh: return freshScent;
            case ScentType.Putrid: return putridScent;
            case ScentType.Metallic: return metallicScent;
            case ScentType.Marine: return marineScent;
            default: return 0f;
        }
    }
}