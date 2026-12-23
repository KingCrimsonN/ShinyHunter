using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Gives an effect (particles, plus plain UI images) one colour - a doll's
/// activation colour. Each colour in it keeps its brightness and transparency
/// but takes the target's hue and saturation, so a blue glow becomes an equally
/// bright red glow, and white sparks become fully coloured. (Multiplying instead
/// would turn blue particles black for a red doll.)
///
/// The start colour takes the colour; colour over lifetime (which multiplies
/// it) only keeps its brightness, turned grey, so a fade still fades but the
/// colour isn't applied twice. Call it on a fresh instance:
/// it reads the current colours, so a second call recolours the result again.
/// </summary>
public static class EffectRecolor
{
    public static void Apply(GameObject root, Color color)
    {
        if (root == null) return;

        foreach (var ps in root.GetComponentsInChildren<ParticleSystem>(true))
        {
            var main = ps.main;
            main.startColor = Recolor(main.startColor, color);

            var overLifetime = ps.colorOverLifetime;
            if (overLifetime.enabled) overLifetime.color = Recolor(overLifetime.color, Color.white); // grey: brightness only
        }

        // Plain images only: a UIParticle is a Graphic too, but its colour isn't what draws the particles.
        foreach (var graphic in root.GetComponentsInChildren<Graphic>(true))
            if (graphic is Image || graphic is RawImage) graphic.color = Recolor(graphic.color, color);
    }

    public static Color Recolor(Color original, Color target)
    {
        Color.RGBToHSV(original, out _, out _, out float value);
        Color.RGBToHSV(target, out float hue, out float saturation, out float targetValue);
        var result = Color.HSVToRGB(hue, saturation, value * targetValue);
        result.a = original.a * target.a;
        return result;
    }

    private static ParticleSystem.MinMaxGradient Recolor(ParticleSystem.MinMaxGradient original, Color target)
    {
        switch (original.mode)
        {
            case ParticleSystemGradientMode.Color:
                return new ParticleSystem.MinMaxGradient(Recolor(original.color, target));
            case ParticleSystemGradientMode.TwoColors:
                return new ParticleSystem.MinMaxGradient(Recolor(original.colorMin, target), Recolor(original.colorMax, target));
            case ParticleSystemGradientMode.Gradient:
                return new ParticleSystem.MinMaxGradient(Recolor(original.gradient, target));
            case ParticleSystemGradientMode.TwoGradients:
                return new ParticleSystem.MinMaxGradient(Recolor(original.gradientMin, target), Recolor(original.gradientMax, target));
            case ParticleSystemGradientMode.RandomColor:
                return new ParticleSystem.MinMaxGradient(Recolor(original.gradient, target)) { mode = ParticleSystemGradientMode.RandomColor };
            default:
                return original;
        }
    }

    private static Gradient Recolor(Gradient original, Color target)
    {
        if (original == null) return null;

        var keys = original.colorKeys;
        for (int i = 0; i < keys.Length; i++) keys[i].color = Recolor(keys[i].color, target);

        var result = new Gradient { mode = original.mode };
        result.SetKeys(keys, original.alphaKeys);
        return result;
    }
}
