using UnityEngine;
using TMPro;

/// <summary>Shared formatting for meal stats, used by MealDetailsUI and its modifier rows.</summary>
public static class MealDisplayUtil
{
    public static void SetScentNumbers(TMP_Text[] scentTexts, float[] scents)
    {
        if (scentTexts == null || scents == null) return;

        for (int i = 0; i < scentTexts.Length && i < scents.Length; i++)
            if (scentTexts[i] != null) scentTexts[i].text = $"{scents[i]:0}";
    }

    /// <summary>Seconds as minutes:seconds, e.g. 150 -> "2:30".</summary>
    public static string FormatTime(float seconds)
    {
        int total = Mathf.Max(0, Mathf.RoundToInt(seconds));
        return $"{total / 60}:{total % 60:00}";
    }

    /// <summary>The meal's name in the current language.</summary>
    public static string FormatName(MealInstance meal)
    {
        if (string.IsNullOrEmpty(meal.displayName)) return "Meal";
        return meal.nameLinks != null ? meal.nameLinks.Get(meal.displayName) : meal.displayName;
    }

    /// <summary>
    /// The modifier line's label: the family first, then the power - "Bug Encounter Power".
    /// A preview shows "???" for the family: it is rolled when the meal is actually brewed.
    /// </summary>
    public static string FormatModifierLabel(MealModifierInfo modifier, bool isPreview)
    {
        string family = isPreview ? "???" : GameTexts.Family(modifier.family);
        return GameTexts.PowerWithFamily(family, GameTexts.Power(modifier.type));
    }
}
