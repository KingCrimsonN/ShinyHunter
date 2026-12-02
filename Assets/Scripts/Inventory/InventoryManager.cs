using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Central store of every critter the player currently holds - ONE
/// CapturedCritter record per critter caught, each with its own state
/// (double-yield flag). Grouping by species+rarity is purely a display choice
/// made by the UI (CritterStack / CritterInventoryView); the count-style
/// queries below (GetCount, GetSparkleCount, GetAll...) are computed from the
/// list for the systems that only care about totals. Also tracks per-run
/// captures and "ever caught" for the run summary and CritterDex. Fires
/// OnInventoryChanged so UI can react without polling.
/// </summary>
public class InventoryManager : MonoBehaviour, ISaveable
{
    public static InventoryManager Instance { get; private set; }

    /// <summary>
    /// Every critter currently held, in the order they were caught. Replaces the
    /// old count-per-(species, rarity) + separate double-yield sub-count: with
    /// those, critters were interchangeable numbers, so the transform table had
    /// to assume "double-yield ones are consumed first" - it could never honour
    /// the player picking one particular critter. See decision log.
    /// </summary>
    private readonly List<CapturedCritter> critters = new List<CapturedCritter>();
    private int nextCritterId = 1;

    /// <summary>Captures THIS run, counted per species+rarity (the run summary only needs totals) - cleared by ResetRunTracking(). Unlike the held critters, never reduced by transforming.</summary>
    private readonly Dictionary<(CreatureData species, CreatureData.Rarity rarity), int> runCounts =
        new Dictionary<(CreatureData, CreatureData.Rarity), int>();

    /// <summary>Every species ever captured, any rarity, persists for the whole play session (never cleared).</summary>
    private readonly HashSet<CreatureData> everCapturedSpecies = new HashSet<CreatureData>();

    /// <summary>
    /// Every (species, rarity) combo ever captured, persists for the whole
    /// play session (never cleared) - unlike the held critters, which disappear
    /// once they are transformed/consumed. The
    /// CritterDex reads THIS, not GetCount, for "has this rarity been seen" -
    /// a species/rarity that's been caught once must never disappear from
    /// the dex again just because none are currently held. See decision log.
    /// </summary>
    private readonly HashSet<(CreatureData species, CreatureData.Rarity rarity)> everCapturedRarities =
        new HashSet<(CreatureData, CreatureData.Rarity)>();

    /// <summary>Species that became "ever captured" for the first time during the CURRENT run - cleared by ResetRunTracking().</summary>
    private readonly HashSet<CreatureData> newSpeciesThisRun = new HashSet<CreatureData>();

    /// <summary>
    /// (species, rarity) caught for the first time and not yet looked at in the
    /// CritterDex - drives the "new" badges (dex grid entry, rarity button,
    /// tablet Notes tab). Cleared per entry by MarkSeenInDex when its page shows that rarity.
    /// </summary>
    private readonly HashSet<(CreatureData species, CreatureData.Rarity rarity)> newInDex =
        new HashSet<(CreatureData, CreatureData.Rarity)>();

    public event Action OnInventoryChanged;

    /// <summary>Something became new, or was seen, in the CritterDex. Static so Overlay UI can subscribe before this manager wakes.</summary>
    public static event Action OnDexNewChanged;

    /// <summary>What CapturePopupUI shows for one capture.</summary>
    public struct CaptureInfo
    {
        public CreatureData species;
        public CreatureData.Rarity rarity;
        public bool doubleYield;
        /// <summary>First time EVER this species was caught at THIS rarity (a Shining one is new even if Normal ones were caught before).</summary>
        public bool firstOfRarity;
    }

    /// <summary>
    /// Fired by AddCreature - i.e. on every capture (captures are the only way
    /// critters are added). Static so UI on the persistent Overlay can
    /// subscribe without caring whether this manager has woken up yet.
    /// </summary>
    public static event Action<CaptureInfo> OnCritterCaptured;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);
        SceneManager.sceneLoaded += OnSceneLoaded;
        SaveManager.Register(this);
    }

    private void OnDestroy()
    {
        if (Instance != this) return;

        SceneManager.sceneLoaded -= OnSceneLoaded;
        SaveManager.Unregister(this);
        Instance = null;
    }

    // ---------------- Save (critters held + CritterDex progress) ----------------

    [Serializable] public class CritterRecord { public int id; public string species; public CreatureData.Rarity rarity; public bool doubleYield; }
    [Serializable] public class RarityRecord { public string species; public CreatureData.Rarity rarity; }

    public string SaveKey => "Critters";

    public void Save(SaveSection section)
    {
        var held = new List<CritterRecord>();
        foreach (var c in critters)
            if (c.species != null)
                held.Add(new CritterRecord { id = c.id, species = SaveSection.Id(c.species), rarity = c.rarity, doubleYield = c.doubleYield });

        section.Write("held", held);
        section.Write("nextId", nextCritterId);
        section.Write("dexSpecies", SaveSection.Ids(everCapturedSpecies));
        section.Write("dexRarities", ToRecords(everCapturedRarities));
        section.Write("dexNew", ToRecords(newInDex));
    }

    public void Load(SaveSection section)
    {
        critters.Clear();
        foreach (var r in section.Read("held", new List<CritterRecord>()))
        {
            var species = SaveSection.Asset<CreatureData>(r.species);
            if (species != null)
                critters.Add(new CapturedCritter { id = r.id, species = species, rarity = r.rarity, doubleYield = r.doubleYield });
        }
        nextCritterId = Mathf.Max(section.Read("nextId", 1), critters.Count + 1);

        everCapturedSpecies.Clear();
        foreach (var species in SaveSection.Assets<CreatureData>(section.Read("dexSpecies", new List<string>())))
            everCapturedSpecies.Add(species);
        FromRecords(section.Read("dexRarities", new List<RarityRecord>()), everCapturedRarities);
        FromRecords(section.Read("dexNew", new List<RarityRecord>()), newInDex);

        OnInventoryChanged?.Invoke();
        OnDexNewChanged?.Invoke();
    }

    private static List<RarityRecord> ToRecords(IEnumerable<(CreatureData species, CreatureData.Rarity rarity)> set)
    {
        var list = new List<RarityRecord>();
        foreach (var (species, rarity) in set)
            if (species != null) list.Add(new RarityRecord { species = SaveSection.Id(species), rarity = rarity });
        return list;
    }

    private static void FromRecords(List<RarityRecord> records, HashSet<(CreatureData, CreatureData.Rarity)> into)
    {
        into.Clear();
        foreach (var r in records)
        {
            var species = SaveSection.Asset<CreatureData>(r.species);
            if (species != null) into.Add((species, r.rarity));
        }
    }

    /// <summary>
    /// Every expedition starts with fresh per-run tracking. This lives HERE
    /// (rather than in some player component's Start) so it can't be skipped:
    /// it used to be tied to PlayerCapture.Start in the hub, but that component
    /// is disabled in the hub scene, so the reset never ran and each run
    /// summary showed the previous runs' creatures too.
    /// </summary>
    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (SceneNames.IsHub(scene.name))
        {
            inRun = false;
            return;
        }

        // Only the first expedition scene after the hub starts a new run - moving
        // on to a neighbouring scene (SceneExit) is the same run and keeps its captures.
        if (!inRun)
        {
            inRun = true;
            ResetRunTracking();
        }
    }

    /// <summary>True from the first expedition scene of a run until back in the hub - see OnSceneLoaded.</summary>
    private bool inRun;

    /// <summary>Adds `amount` new critter records (normally 1 - one capture).</summary>
    /// <param name="doubleYield">True if this capture was flagged to yield double resources on transform (see CreatureAI.TryCapture). Applies to every critter added in this one call.</param>
    public void AddCreature(CreatureData species, CreatureData.Rarity rarity, int amount = 1, bool doubleYield = false)
    {
        if (species == null || amount <= 0) return;

        var key = (species, rarity);

        for (int i = 0; i < amount; i++)
        {
            critters.Add(new CapturedCritter
            {
                id = nextCritterId++,
                species = species,
                rarity = rarity,
                doubleYield = doubleYield,
            });
        }

        if (!runCounts.ContainsKey(key)) runCounts[key] = 0;
        runCounts[key] += amount;

        if (!everCapturedSpecies.Contains(species))
        {
            everCapturedSpecies.Add(species);
            newSpeciesThisRun.Add(species);
        }
        bool firstOfRarity = everCapturedRarities.Add(key); // Add = false if already there
        if (firstOfRarity) newInDex.Add(key);

        OnInventoryChanged?.Invoke();
        if (firstOfRarity) OnDexNewChanged?.Invoke();
        OnCritterCaptured?.Invoke(new CaptureInfo
        {
            species = species,
            rarity = rarity,
            doubleYield = doubleYield,
            firstOfRarity = firstOfRarity,
        });
    }

    // ---------------- CritterDex "new" badges ----------------

    /// <summary>This species was caught at this rarity for the first time and hasn't been looked at in the dex yet.</summary>
    public bool IsNewInDex(CreatureData species, CreatureData.Rarity rarity) => newInDex.Contains((species, rarity));

    /// <summary>Any rarity of this species is new in the dex.</summary>
    public bool IsNewInDex(CreatureData species)
    {
        foreach (var entry in newInDex)
            if (entry.species == species) return true;
        return false;
    }

    /// <summary>Anything at all is new in the dex (the tablet's Notes tab badge).</summary>
    public bool HasAnyNewInDex => newInDex.Count > 0;

    /// <summary>The dex showed this species at this rarity - its "new" badge goes away.</summary>
    public void MarkSeenInDex(CreatureData species, CreatureData.Rarity rarity)
    {
        if (newInDex.Remove((species, rarity))) OnDexNewChanged?.Invoke();
    }

    /// <summary>Call when a new expedition/run begins, so this-run stats (grid, "new species", etc.) start fresh.</summary>
    public void ResetRunTracking()
    {
        runCounts.Clear();
        newSpeciesThisRun.Clear();
    }

    /// <summary>How many of a species+rarity were captured THIS run.</summary>
    public int GetRunCount(CreatureData species, CreatureData.Rarity rarity)
    {
        return runCounts.TryGetValue((species, rarity), out int c) ? c : 0;
    }

    /// <summary>All species+rarity combos captured THIS run - what the run-end grid/stats read from.</summary>
    public IReadOnlyDictionary<(CreatureData species, CreatureData.Rarity rarity), int> GetRunCaptures() => runCounts;

    /// <summary>How many species were captured for the first time ever, during THIS run.</summary>
    public int GetNewSpeciesThisRunCount() => newSpeciesThisRun.Count;

    /// <summary>Every critter currently held, in capture order - what the critter grids build their tiles from.</summary>
    public IReadOnlyList<CapturedCritter> Critters => critters;

    /// <summary>
    /// Removes these specific critters (e.g. the ones staged on the transform
    /// table). Critters no longer in the inventory are ignored. Fires
    /// OnInventoryChanged once, however many were removed.
    /// </summary>
    public void RemoveCritters(IEnumerable<CapturedCritter> toRemove)
    {
        if (toRemove == null) return;

        var set = new HashSet<CapturedCritter>(toRemove);
        int removed = critters.RemoveAll(c => set.Contains(c));

        if (removed > 0) OnInventoryChanged?.Invoke();
    }

    /// <summary>How many critters of this species+rarity are currently held.</summary>
    public int GetCount(CreatureData species, CreatureData.Rarity rarity)
    {
        int n = 0;
        foreach (var c in critters)
            if (c.species == species && c.rarity == rarity) n++;
        return n;
    }

    /// <summary>How many of the held critters of this species+rarity yield double resources - always &lt;= GetCount. For grouped displays; individual tiles read CapturedCritter.doubleYield directly.</summary>
    public int GetSparkleCount(CreatureData species, CreatureData.Rarity rarity)
    {
        int n = 0;
        foreach (var c in critters)
            if (c.species == species && c.rarity == rarity && c.doubleYield) n++;
        return n;
    }

    /// <summary>Total captured of a species across all rarities, CURRENTLY HELD. Drops back to 0 once every unit is transformed/consumed - NOT what the CritterDex should use for "seen" (see HasEverCaptured), just for inventory/UI stock displays.</summary>
    public int GetTotalCount(CreatureData species)
    {
        int total = 0;
        foreach (var c in critters)
            if (c.species == species) total++;
        return total;
    }

    /// <summary> Is the inventory empty?
    /// </summary>
    public bool IsEmpty()
    {
        return critters.Count == 0;
    }

    /// <summary>True if this species has EVER been captured at any rarity - survives every unit later being transformed away. What the CritterDex should check for "is this species unlocked" instead of GetTotalCount.</summary>
    public bool HasEverCaptured(CreatureData species)
    {
        return everCapturedSpecies.Contains(species);
    }

    /// <summary>True if this exact species+rarity has EVER been captured - survives every unit later being transformed away. What the CritterDex should check for "has this rarity been seen" instead of GetCount.</summary>
    public bool HasEverCaptured(CreatureData species, CreatureData.Rarity rarity)
    {
        return everCapturedRarities.Contains((species, rarity));
    }

    /// <summary>Held critters counted per species+rarity, in first-caught order. Built fresh each call (the list is small) - for code that only needs totals.</summary>
    public IReadOnlyDictionary<(CreatureData species, CreatureData.Rarity rarity), int> GetAll()
    {
        var totals = new Dictionary<(CreatureData, CreatureData.Rarity), int>();
        foreach (var c in critters)
        {
            var key = (c.species, c.rarity);
            totals[key] = totals.TryGetValue(key, out int n) ? n + 1 : 1;
        }
        return totals;
    }
}