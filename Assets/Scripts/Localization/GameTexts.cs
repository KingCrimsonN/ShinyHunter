using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Every text the code itself puts on screen: messages, and the names of rarities,
/// families, scents and powers. Edit the English in Assets/Resources/GameTexts.asset
/// (created by the localization tool; without it the defaults below are used), then
/// run Tools > ShinyHunt > Localization > Link Text To Tables.
///
/// A new text needs a field, a property, and a line in LocalizationTextCollector's
/// AssetRules. Never type player-facing text directly in code.
/// </summary>
public class GameTexts : ScriptableObject
{
    public const string ResourceName = "GameTexts";

    [Header("Messages")]
    [SerializeField] private string interact = "Press E to interact";
    [SerializeField] private string notEnoughMoney = "Not enough money!";
    [Tooltip("{0} = how many didn't fit and were paid back.")]
    [SerializeField] private string inventoryFullRefund = "Inventory full - refunded {0}.";
    [SerializeField] private string nothingToSell = "Nothing to sell here.";
    [Tooltip("Shown for the last tool the player has: it can't be sold.")]
    [SerializeField] private string keepOneTool = "You should keep at least one doll.";
    [SerializeField] private string bowlsFull = "All bowls are full - free one up before brewing.";
    [SerializeField] private string noIngredients = "Add at least one ingredient.";
    [SerializeField] private string noMeals = "No meals available";
    [Tooltip("{0} = the slot's number.")]
    [SerializeField] private string saveSlot = "Save Slot {0}";
    [SerializeField] private string yes = "Yes";
    [SerializeField] private string no = "No";

    [Header("Names")]
    [Tooltip("Index = CreatureData.Rarity.")]
    [SerializeField] private string[] rarities = { "Normal", "Uncommon", "Rare", "Legendary" };
    [Tooltip("Index = IngredientFamily. One word, used in front of a power.")]
    [SerializeField] private string[] families = { "Bug", "Plant", "Freaky", "Warm", "Cold" };
    [Tooltip("Index = ScentType.")]
    [SerializeField] private string[] scents = { "Sweet", "Fresh", "Putrid", "Metallic", "Marine" };
    [Tooltip("Index = MealModifierType (0 = None, unused).")]
    [SerializeField] private string[] powers = { "", "Shiny Power", "Ingredient Power", "Encounter Power", "Chrono Power", "Capture Power", "Soothing Power" };
    [Tooltip("{0} = family, {1} = power: \"Bug Encounter Power\". Translations can swap them.")]
    [SerializeField] private string powerWithFamily = "{0} {1}";
    [Tooltip("The quality levels in the settings, in the order of Project Settings > Quality.")]
    [SerializeField] private string[] qualityLevels = { "Mobile", "PC" };

    [SerializeField, HideInInspector] private TextLinks textLinks = new TextLinks();

    private static GameTexts current;

    private static GameTexts Current
    {
        get
        {
            if (current == null) current = Resources.Load<GameTexts>(ResourceName);
            if (current == null) current = CreateInstance<GameTexts>();
            return current;
        }
    }

    public static string Interact => Get(Current.interact);
    public static string NotEnoughMoney => Get(Current.notEnoughMoney);
    public static string InventoryFullRefund(int amount) => string.Format(Get(Current.inventoryFullRefund), amount);
    public static string NothingToSell => Get(Current.nothingToSell);
    public static string KeepOneTool => Get(Current.keepOneTool);
    public static string BowlsFull => Get(Current.bowlsFull);
    public static string NoIngredients => Get(Current.noIngredients);
    public static string NoMeals => Get(Current.noMeals);
    public static string YesOrNo(bool value) => Get(value ? Current.yes : Current.no);

    /// <param name="slot">0-based; shown from 1.</param>
    public static string SaveSlot(int slot) => string.Format(Get(Current.saveSlot), slot + 1);

    public static string Rarity(CreatureData.Rarity rarity) => Pick(Current.rarities, (int)rarity, rarity.ToString());
    public static string Family(IngredientFamily family) => Pick(Current.families, (int)family, family.ToString());
    public static string Scent(ScentType scent) => Pick(Current.scents, (int)scent, scent.ToString());
    public static string Power(MealModifierType power) => Pick(Current.powers, (int)power, power.ToString());
    public static string PowerWithFamily(string family, string power) => string.Format(Get(Current.powerWithFamily), family, power);

    public static string[] QualityLevels()
    {
        var names = (string[])QualitySettings.names.Clone();
        for (int i = 0; i < names.Length; i++) names[i] = Pick(Current.qualityLevels, i, names[i]);
        return names;
    }

    private static string Get(string english) => Current.textLinks.Get(english);

    private static string Pick(IReadOnlyList<string> texts, int index, string fallback) =>
        index >= 0 && index < texts.Count && !string.IsNullOrEmpty(texts[index]) ? Get(texts[index]) : fallback;
}
