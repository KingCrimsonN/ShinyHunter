using UnityEngine;

/// <summary>What the shopkeeper pays (ShopSellUI). One shared asset - read only at runtime.</summary>
[CreateAssetMenu(fileName = "SellPriceConfig", menuName = "ShinyHunt/Sell Price Config")]
public class SellPriceConfig : ScriptableObject
{
    [Tooltip("For one critter. Index 0=Normal, 1=Uncommon, 2=Rare, 3=Legendary.")]
    [SerializeField] private int[] critterPricePerRarity = { 10, 25, 60, 150 };
    [Tooltip("For one ingredient, same order. Below the critter's price but above half of it, selling a double-yield critter's ingredients pays more than selling the critter.")]
    [SerializeField] private int[] ingredientPricePerRarity = { 6, 15, 36, 90 };
    [Tooltip("Tools are bought back for this share of the shop's price (0.5 = half). Never above 1, or buying and selling would make money.")]
    [SerializeField, Range(0f, 1f)] private float toolPriceShare = 0.5f;

    public int GetCritterPrice(CreatureData.Rarity rarity) => Pick(critterPricePerRarity, rarity);
    public int GetIngredientPrice(CreatureData.Rarity rarity) => Pick(ingredientPricePerRarity, rarity);
    public int GetToolPrice(int buyPrice) => Mathf.FloorToInt(buyPrice * toolPriceShare);

    private static int Pick(int[] pricesPerRarity, CreatureData.Rarity rarity) =>
        Mathf.Max(0, CritterFrames.Pick(pricesPerRarity, (int)rarity));
}
