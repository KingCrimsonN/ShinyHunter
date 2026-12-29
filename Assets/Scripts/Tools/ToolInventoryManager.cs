using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

/// <summary>
/// Fixed-slot inventory for tools/active items (capacity below). Only the
/// first equipCapacity slots are ever equippable - ToolEquipController binds
/// that many number keys to them (1-9, then 0), and ToolHotbarUI's carousel
/// displays exactly those slots.
///
/// The "equipped" pointer is a slot INDEX, not an item reference - dragging
/// items around in the popup reorders slots, and whichever item ends up in
/// the currently-selected slot number is what's equipped (same convention
/// most survival/hotbar games use).
/// </summary>
public class ToolInventoryManager : MonoBehaviour, ISaveable
{
    public static ToolInventoryManager Instance { get; private set; }

    [Serializable]
    public class ToolSlot
    {
        public ToolData data;
        public int count;
    }

    [SerializeField] private int capacity = 25;
    [SerializeField] private int equipCapacity = 3;

    [Header("Starting Loadout (optional)")]
    [Tooltip("Filled into slots 0, 1, 2... at game start, useful for testing.")]
    [SerializeField] private List<ToolData> startingTools;

    [Header("Default tools")]
    [SerializeField] private ToolData defaultTool;
    [SerializeField] private int defaultToolCount = 1;

    [Header("Debug (read-only at runtime)")]
    [SerializeField] private ToolSlot[] slots;

    private int equippedIndex = 0;

    public int Capacity => capacity;
    public int EquipCapacity => equipCapacity;
    public int EquippedIndex => equippedIndex;
    public IReadOnlyList<ToolSlot> Slots => slots;
    public ToolSlot EquippedSlot => IsValidIndex(equippedIndex) ? slots[equippedIndex] : null;

    /// <summary>Fires whenever slot contents change (add/remove/swap).</summary>
    public event Action OnInventoryChanged;
    /// <summary>Fires with the new index whenever the equipped slot changes.</summary>
    public event Action<int> OnEquippedChanged;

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

        slots = new ToolSlot[capacity];
        for (int i = 0; i < capacity; i++)
            slots[i] = new ToolSlot();

        if (startingTools != null)
        {
            foreach (var tool in startingTools)
                AddTool(tool, 1);
        }
    }

    /// <summary>
    /// Adds up to `amount` of a tool: fills existing stacks first, then
    /// empty slots. Returns the leftover amount that didn't fit (0 if it
    /// all fit) so calling code can decide what to do with overflow.
    /// </summary>
    public int AddTool(ToolData data, int amount = 1)
    {
        if (data == null || amount <= 0) return amount;

        for (int i = 0; i < slots.Length && amount > 0; i++)
        {
            if (slots[i].data == data && slots[i].count < data.maxStack)
            {
                int space = data.maxStack - slots[i].count;
                int toAdd = Mathf.Min(space, amount);
                slots[i].count += toAdd;
                amount -= toAdd;
            }
        }

        for (int i = 0; i < slots.Length && amount > 0; i++)
        {
            if (slots[i].data == null)
            {
                int toAdd = Mathf.Min(data.maxStack, amount);
                slots[i].data = data;
                slots[i].count = toAdd;
                amount -= toAdd;
            }
        }

        RaiseInventoryChanged();
        return amount;
    }

    public void AddDefaultTools()
    {
        if (defaultTool != null && GetTotalOfAllTools() <= 0)
        {
            AddTool(defaultTool, defaultToolCount);
        }
    }

    public void RemoveFromSlot(int index, int amount = 1)
    {
        if (!IsValidIndex(index) || slots[index].data == null) return;

        slots[index].count -= amount;
        if (slots[index].count <= 0)
        {
            slots[index].data = null;
            slots[index].count = 0;
        }

        RaiseInventoryChanged();
    }

    /// <summary>
    /// Removes up to `amount` of a tool from wherever it is, last slots first - so the equippable ones (the hotbar)
    /// empty last. Returns how many couldn't be removed (0 if all were).
    /// </summary>
    public int RemoveTool(ToolData data, int amount = 1)
    {
        if (data == null || amount <= 0) return amount;

        for (int i = slots.Length - 1; i >= 0 && amount > 0; i--)
        {
            var slot = slots[i];
            if (slot.data != data) continue;

            int taken = Mathf.Min(slot.count, amount);
            slot.count -= taken;
            amount -= taken;
            if (slot.count <= 0) slots[i] = new ToolSlot();
        }

        RaiseInventoryChanged();
        return amount;
    }

    /// <summary>Swaps the contents of two slots (used by popup drag-and-drop reordering).</summary>
    public void SwapSlots(int a, int b)
    {
        if (!IsValidIndex(a) || !IsValidIndex(b) || a == b) return;

        (slots[a], slots[b]) = (slots[b], slots[a]);
        RaiseInventoryChanged();
    }

    public void SetEquippedIndex(int index)
    {
        if (!IsValidIndex(index) || index == equippedIndex) return;
        equippedIndex = index;
        OnEquippedChanged?.Invoke(equippedIndex);
    }

    /// <summary>direction: +1 for next slot, -1 for previous, wraps around.</summary>
    public void CycleEquipped(int direction)
    {
        if (equipCapacity == 0) return;
        int next = ((equippedIndex + direction) % equipCapacity + equipCapacity) % equipCapacity;
        SetEquippedIndex(next);
    }

    public string GetToolDescription(int index)
    {
        if (!IsValidIndex(index) || slots[index].data == null) return string.Empty;
        return slots[index].data.DisplayDescription;
    }

    /// <summary>Total of a given tool across ALL slots - "how many do I already have" (shop, etc), not just whatever's in one slot.</summary>
    public int GetTotalCount(ToolData data)
    {
        if (data == null || slots == null) return 0;

        int total = 0;
        foreach (var slot in slots)
            if (slot.data == data) total += slot.count;
        return total;
    }

    /// <summary>How many tools there are in all slots together, whatever they are.</summary>
    public int GetTotalOfAllTools()
    {
        if (slots == null) return 0;

        int total = 0;
        foreach (var slot in slots)
            total += slot.count;
        return total;
    }

    public bool HasTools()
    {
        print("TOTAL TOOLS: " + GetTotalOfAllTools());
        return GetTotalOfAllTools() > 0;
    }

    /// <summary>
    /// The "Sort" button's action for a fixed-slot inventory: gather the
    /// filled slots, sort them (here: alphabetically by name), and rewrite
    /// the array so sorted items sit at the front and empties collapse to
    /// the end. Equip index is NOT touched, so whatever ends up in the
    /// currently-selected slot number becomes what's equipped (same rule as
    /// SwapSlots - see its comment).
    /// </summary>
    public void SortSlots()
    {
        // Copy the (data, count) VALUES out first. ToolSlot is a class, and the
        // rewrite loop below overwrites the very slot objects being read from -
        // holding references to them would duplicate/lose items as soon as a
        // sorted item moves to a lower index than the slot it came from.
        // OrderBy is stable, so same-named tools keep their relative order.
        var filled = new List<(ToolData data, int count)>();
        foreach (var slot in slots)
            if (slot.data != null) filled.Add((slot.data, slot.count));

        filled = filled
            .OrderBy(entry => entry.data.DisplayName, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

        for (int i = 0; i < slots.Length; i++)
        {
            if (i < filled.Count)
            {
                slots[i].data = filled[i].data;
                slots[i].count = filled[i].count;
            }
            else
            {
                slots[i].data = null;
                slots[i].count = 0;
            }
        }

        RaiseInventoryChanged();
    }

    /// <summary>
    /// Notifies each subscriber independently. The inventory has ALREADY
    /// changed by the time this runs, so one listener throwing (say a UI tile
    /// that isn't set up) must not stop the remaining listeners or unwind into
    /// the caller - e.g. a shop purchase would abort after the money was
    /// spent, skipping its own display update. The exception is still logged.
    /// </summary>
    private void OnDestroy()
    {
        if (Instance == this) SaveManager.Unregister(this);
    }

    // ---------------- Save ----------------

    /// <summary>One slot: tool ID + count. Empty slots are saved too (empty ID), so the layout and hotbar positions survive.</summary>
    [Serializable] public class SlotRecord { public string tool; public int count; }

    public string SaveKey => "Tools";

    public void Save(SaveSection section)
    {
        var records = new List<SlotRecord>(slots.Length);
        foreach (var slot in slots)
            records.Add(slot.data != null && slot.count > 0
                ? new SlotRecord { tool = SaveSection.Id(slot.data), count = slot.count }
                : new SlotRecord { tool = string.Empty, count = 0 });

        section.Write("slots", records);
        section.Write("equipped", equippedIndex);
    }

    public void Load(SaveSection section)
    {
        // The saved slots REPLACE the new-game loadout (startingTools).
        for (int i = 0; i < slots.Length; i++) slots[i] = new ToolSlot();

        var records = section.Read("slots", new List<SlotRecord>());
        for (int i = 0; i < records.Count && i < slots.Length; i++)
        {
            var tool = string.IsNullOrEmpty(records[i].tool) ? null : SaveSection.Asset<ToolData>(records[i].tool);
            if (tool == null || records[i].count <= 0) continue;
            slots[i].data = tool;
            slots[i].count = records[i].count;
        }

        equippedIndex = Mathf.Clamp(section.Read("equipped", 0), 0, Mathf.Max(0, equipCapacity - 1));

        RaiseInventoryChanged();
        OnEquippedChanged?.Invoke(equippedIndex);
    }

    private void RaiseInventoryChanged()
    {
        if (OnInventoryChanged == null) return;

        foreach (Delegate handler in OnInventoryChanged.GetInvocationList())
        {
            try
            {
                ((Action)handler)();
            }
            catch (Exception e)
            {
                Debug.LogException(e);
            }
        }
    }

    private bool IsValidIndex(int index) => slots != null && index >= 0 && index < slots.Length;
}
