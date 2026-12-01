using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Persistent storage for brewed meals ("bowls"). baseCapacity is this hub's
/// own local bowl count (default 3); sharedCapacity is an unlockable pool
/// usable from anywhere. Usable capacity = base + shared, never above maxSlots
/// (6) - the number of slots the inventory UI shows; the rest are locked.
///
/// NOTE: this project currently has one Hub scene, so "per hub" capacity is
/// represented as a single pool here. If you add multiple hub scenes later,
/// baseCapacity would need to become keyed by scene name - flagging this as
/// the natural extension point, not built now since only one hub exists.
/// </summary>
public class MealInventoryManager : MonoBehaviour, ISaveable
{
    public static MealInventoryManager Instance { get; private set; }

    [SerializeField] private int baseCapacity = 3;
    [SerializeField] private int sharedCapacity = 0;
    [Tooltip("Slots the inventory shows in total - the ones above the usable capacity are shown locked.")]
    [SerializeField] private int maxSlots = 6;

    private readonly List<MealInstance> bowls = new List<MealInstance>();

    public event Action OnBowlsChanged;

    /// <summary>Slots currently usable.</summary>
    public int Capacity => Mathf.Min(baseCapacity + sharedCapacity, maxSlots);
    /// <summary>Slots the inventory has in total, usable or locked.</summary>
    public int MaxSlots => maxSlots;
    public int Count => bowls.Count;
    public bool IsFull => bowls.Count >= Capacity;
    public IReadOnlyList<MealInstance> Bowls => bowls;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);
        SaveManager.Register(this);
    }

    private void OnDestroy()
    {
        if (Instance == this) SaveManager.Unregister(this);
    }

    // ---------------- Save ----------------

    /// <summary>A brewed meal's stats - everything but its sprites, which are re-derived on load (MealVisualConfig.ApplyTo).</summary>
    [Serializable]
    public class MealRecord
    {
        public string id;
        public string displayName;
        public int tier;
        public List<string> ingredients = new List<string>();
        public float timeSeconds;
        public float[] scents;
        public MealModifierType modifierType;
        public float modifierPower;
        public int modifierTier;
        public IngredientFamily dominantFamily;
        public ScentType dominantScent;
        public bool hasDominantScent;
        public IngredientFamily affectedFamily;
    }

    public string SaveKey => "Meals";

    public void Save(SaveSection section)
    {
        var records = new List<MealRecord>();
        foreach (var m in bowls)
        {
            if (m == null || m.isDefault) continue; // the default meal is never stored in a bowl
            records.Add(new MealRecord
            {
                id = m.id, displayName = m.displayName, tier = m.tier,
                ingredients = SaveSection.Ids(m.ingredients), timeSeconds = m.timeSeconds,
                scents = m.scents != null ? (float[])m.scents.Clone() : new float[5],
                modifierType = m.modifierType, modifierPower = m.modifierPower, modifierTier = m.modifierTier,
                dominantFamily = m.dominantFamily, dominantScent = m.dominantScent, hasDominantScent = m.hasDominantScent,
                affectedFamily = m.affectedFamily,
            });
        }
        section.Write("bowls", records);
        section.Write("sharedCapacity", sharedCapacity);
    }

    public void Load(SaveSection section)
    {
        sharedCapacity = Mathf.Max(0, section.Read("sharedCapacity", sharedCapacity));

        var visuals = SaveAssetDatabase.Instance != null ? SaveAssetDatabase.Instance.mealVisualConfig : null;
        bowls.Clear();
        foreach (var r in section.Read("bowls", new List<MealRecord>()))
        {
            var meal = new MealInstance
            {
                id = string.IsNullOrEmpty(r.id) ? Guid.NewGuid().ToString() : r.id,
                displayName = r.displayName, tier = r.tier,
                ingredients = SaveSection.Assets<ResourceData>(r.ingredients), timeSeconds = r.timeSeconds,
                scents = r.scents != null && r.scents.Length == 5 ? r.scents : new float[5],
                modifierType = r.modifierType, modifierPower = r.modifierPower, modifierTier = r.modifierTier,
                dominantFamily = r.dominantFamily, dominantScent = r.dominantScent, hasDominantScent = r.hasDominantScent,
                affectedFamily = r.affectedFamily,
            };
            if (visuals != null) visuals.ApplyTo(meal);
            else Debug.LogWarning("Save: SaveAssetDatabase has no MealVisualConfig - loaded meals have no pictures.");

            if (bowls.Count < maxSlots) bowls.Add(meal); // never lose a saved meal to a smaller capacity - only to the hard slot limit
        }
        OnBowlsChanged?.Invoke();
    }

    public bool TryAddMeal(MealInstance meal)
    {
        if (IsFull || meal == null) return false;

        bowls.Add(meal);
        OnBowlsChanged?.Invoke();
        return true;
    }

    public void RemoveMeal(MealInstance meal)
    {
        if (bowls.Remove(meal))
            OnBowlsChanged?.Invoke();
    }

    /// <summary>Progression hook - unlocks one more shared bowl slot.</summary>
    public void UnlockSharedBowlSlot()
    {
        if (Capacity >= maxSlots) return;

        sharedCapacity++;
        OnBowlsChanged?.Invoke();
    }
}