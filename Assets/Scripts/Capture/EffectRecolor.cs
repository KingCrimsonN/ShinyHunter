using System.Runtime.CompilerServices;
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
/// colour isn't applied twice.
///
/// Always works from the instance's ORIGINAL colours (remembered on the first
/// call), so it can be applied again and again - pooled effects are reused, by
/// dolls of different colours. Recolouring the current colours instead would
/// darken the effect on every reuse (each pass multiplies in the doll colour's
/// brightness), until it disappeared.
/// </summary>
public static class EffectRecolor
{
    private class Originals
    {
        public ParticleSystem[] systems;
        public ParticleSystem.MinMaxGradient[] startColors;
        public ParticleSystem.MinMaxGradient[] overLifetimeColors;
        public Graphic[] graphics;
        public Color[] graphicColors;
    }

    // Keyed by the instance; an entry goes when the instance is collected.
    private static readonly ConditionalWeakTable<GameObject, Originals> originals = new ConditionalWeakTable<GameObject, Originals>();

    public static void Apply(GameObject root, Color color)
    {
        if (root == null) return;
        var o = originals.GetValue(root, Remember);

        for (int i = 0; i < o.systems.Length; i++)
        {
            var ps = o.systems[i];
            if (ps == null) continue;
            var main = ps.main;
            main.startColor = Recolor(o.startColors[i], color);

            var overLifetime = ps.colorOverLifetime;
            if (overLifetime.enabled) overLifetime.color = Recolor(o.overLifetimeColors[i], Color.white); // grey: brightness only
        }

        for (int i = 0; i < o.graphics.Length; i++)
            if (o.graphics[i] != null) o.graphics[i].color = Recolor(o.graphicColors[i], color);
    }

    private static Originals Remember(GameObject root)
    {
        var systems = root.GetComponentsInChildren<ParticleSystem>(true);
        var o = new Originals
        {
            systems = systems,
            startColors = new ParticleSystem.MinMaxGradient[systems.Length],
            overLifetimeColors = new ParticleSystem.MinMaxGradient[systems.Length],
        };
        for (int i = 0; i < systems.Length; i++)
        {
            o.startColors[i] = systems[i].main.startColor;
            o.overLifetimeColors[i] = systems[i].colorOverLifetime.color;
        }

        // Plain images only: a UIParticle is a Graphic too, but its colour isn't what draws the particles.
        var graphics = new System.Collections.Generic.List<Graphic>();
        foreach (var graphic in root.GetComponentsInChildren<Graphic>(true))
            if (graphic is Image || graphic is RawImage) graphics.Add(graphic);
        o.graphics = graphics.ToArray();
        o.graphicColors = new Color[o.graphics.Length];
        for (int i = 0; i < o.graphics.Length; i++) o.graphicColors[i] = o.graphics[i].color;
        return o;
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
