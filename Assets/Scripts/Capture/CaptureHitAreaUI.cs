using DG.Tweening;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// One arc-shaped hit zone on the capture wheel. Uses Image's built-in
/// Radial360 fill to draw the arc - no custom mesh code needed. Assign a
/// ring/annulus-shaped sprite in the inspector so the fill traces a band
/// around the wheel rather than a pie slice.
///
/// Angle convention used everywhere in this system: degrees, clockwise,
/// 0 = top (12 o'clock). CaptureMinigameController's needle uses the same
/// convention so ContainsAngle() comparisons line up directly.
/// </summary>
[RequireComponent(typeof(Image))]
public class CaptureHitAreaUI : MonoBehaviour
{
    [SerializeField] private Color unhitColor = new Color(1f, 0.3f, 0.3f, 0.9f);
    [SerializeField] private Color hitColor = new Color(0.3f, 1f, 0.4f, 0.9f);

    [Header("Edge Decorations")]
    [Tooltip("Optional cap sprites marking each boundary of the arc - the radial fill alone can't draw these, so they're separate child Images positioned/rotated to sit at the arc's start and end angles.")]
    [SerializeField] private RectTransform startEdge;
    [SerializeField] private RectTransform endEdge;
    [Tooltip("Distance from the wheel center to place edge sprites - should match this arc's own ring radius so they sit flush against it.")]
    [SerializeField] private float edgeRadius = 100f;

    [SerializeField] private Sprite brokenEdgeSprite;

    [Header("Break focus (Capture Power head-start)")]
    [Tooltip("How much the barrier pops when Capture Power breaks it.")]
    [SerializeField] private float focusPunch = 0.15f;
    [SerializeField] private float focusDuration = 0.35f;
    [Tooltip("It flashes this color, then settles on Hit Color.")]
    [SerializeField] private Color focusFlashColor = Color.white;

    [Header("Sparkly (a family doll's activation)")]
    [Tooltip("Seconds for one pulse (there and back is twice this).")]
    [SerializeField, Min(0.05f)] private float sparklePulseDuration = 0.4f;
    [Tooltip("Optional child shown while the barrier is sparkly (e.g. looping UI particles or a glint), recoloured to the doll's colour. Set it up like the edge caps: pivot at the wheel centre, visuals straight up at the ring radius - it is turned to the arc's middle.")]
    [SerializeField] private RectTransform sparkleEffect;

    private Image startEdgeImage;
    private Image endEdgeImage;

    private Image image;
    private RectTransform rect;

    public float StartAngle { get; private set; }
    /// <summary>The angle this arc was originally placed at (SpawnHitAreas' non-overlapping roll) - moving barriers add the current orbit offset ON TOP of this each frame, rather than accumulating onto StartAngle directly, so there's no compounding drift and relative spacing between barriers never changes. See CaptureMinigameController.TickBarrierOrbit.</summary>
    public float BaseStartAngle { get; private set; }
    public float WidthDegrees { get; private set; }
    public bool IsHit { get; private set; }
    /// <summary>Turned sparkly by a family doll's activation: breaking it is worth more (ToolData.sparklyBarrierPoints).</summary>
    public bool IsSparkly { get; private set; }
    /// <summary>The arc's centre angle (same clockwise-from-top convention) - where break particles spawn.</summary>
    public float MidAngle => StartAngle + WidthDegrees * 0.5f;

    private void Awake()
    {
        image = GetComponent<Image>();
        rect = GetComponent<RectTransform>();

        image.type = Image.Type.Filled;
        image.fillMethod = Image.FillMethod.Radial360;
        image.fillOrigin = (int)Image.Origin360.Top;
        image.fillClockwise = true;

        if (startEdge != null) startEdgeImage = startEdge.GetComponent<Image>();
        if (endEdge != null) endEdgeImage = endEdge.GetComponent<Image>();
        if (sparkleEffect != null) sparkleEffect.gameObject.SetActive(false);
    }

    /// <summary>Places and sizes this arc on the wheel. Resets hit state.</summary>
    public void SetArc(float startAngle, float widthDegrees)
    {
        StartAngle = startAngle;
        BaseStartAngle = startAngle;
        WidthDegrees = widthDegrees;
        IsHit = false;
        StopSparkle();
        IsSparkly = false;

        // Negated because Unity's positive Z rotation is counter-clockwise,
        // while our angle convention is clockwise-from-top. Flip both signs
        // here and in the needle's rotation together if your art reads backwards.
        rect.localRotation = Quaternion.Euler(0f, 0f, -startAngle);
        image.fillAmount = Mathf.Clamp01(widthDegrees / 360f);
        image.color = unhitColor;

        PositionEdge(startEdge, 0);
        PositionEdge(endEdge, widthDegrees);

        if (startEdgeImage != null) startEdgeImage.color = unhitColor;
        if (endEdgeImage != null) endEdgeImage.color = unhitColor;
    }

    /// <summary>Places an edge sprite at a given boundary angle, same clockwise-from-top convention as the arc/needle.</summary>
    private void PositionEdge(RectTransform edge, float angle)
    {
        if (edge == null) return;

        Quaternion rotation = Quaternion.Euler(0f, 0f, -angle);
        // edge.anchoredPosition = (Vector2)(rotation * Vector3.up * edgeRadius);
        edge.localRotation = rotation;
    }

    /// <summary>Is the needle angle (same clockwise-from-top convention) currently inside this arc?</summary>
    public bool ContainsAngle(float angle)
    {
        float delta = ((angle - StartAngle) % 360f + 360f) % 360f;
        return delta <= WidthDegrees;
    }

    /// <summary>
    /// Moves this arc to a new absolute start angle - used by moving
    /// barriers (rarities where CaptureMinigameConfig.barriersMovePerRarity
    /// is true). Purely visual/positional - does NOT touch hit state or color,
    /// unlike SetArc.
    /// </summary>
    public void UpdateAngle(float newStartAngle)
    {
        StartAngle = newStartAngle;
        rect.localRotation = Quaternion.Euler(0f, 0f, -newStartAngle);
        PositionEdge(startEdge, 0);
        PositionEdge(endEdge, WidthDegrees);
    }

    /// <summary>
    /// The "look here" effect when Capture Power breaks this barrier: a pop
    /// (scales around the wheel's centre, so the arc bulges outward) and a
    /// flash. Call after MarkHit.
    /// </summary>
    public void PlayBreakFocus()
    {
        rect.DOKill(true);
        rect.localScale = Vector3.one;
        rect.DOPunchScale(Vector3.one * focusPunch, focusDuration, 6, 0.6f).SetLink(gameObject);

        image.DOKill();
        image.color = focusFlashColor;
        image.DOColor(hitColor, focusDuration).SetLink(gameObject);
    }

    /// <summary>
    /// A family doll's activation picked this barrier: it pops, then pulses toward the doll's colour
    /// (ToolData.activationColor), with Sparkle Effect on in that colour, until it is broken.
    /// </summary>
    public void MakeSparkly(Color sparklyColor)
    {
        if (IsHit || IsSparkly) return;
        IsSparkly = true;

        rect.DOKill(true);
        rect.localScale = Vector3.one;
        rect.DOPunchScale(Vector3.one * focusPunch, focusDuration, 6, 0.6f).SetLink(gameObject);

        foreach (var part in new[] { image, startEdgeImage, endEdgeImage })
        {
            if (part == null) continue;
            part.DOKill();
            part.color = focusFlashColor;
            part.DOColor(sparklyColor, focusDuration).SetLink(gameObject)
                .OnComplete(() => part.DOColor(unhitColor, sparklePulseDuration).SetLoops(-1, LoopType.Yoyo).SetEase(Ease.InOutSine).SetLink(gameObject));
        }

        if (sparkleEffect != null)
        {
            sparkleEffect.localRotation = Quaternion.Euler(0f, 0f, -WidthDegrees * 0.5f); // the arc's middle - it turns with the arc
            EffectRecolor.Apply(sparkleEffect.gameObject, sparklyColor); // once: each barrier is a fresh instance
            sparkleEffect.gameObject.SetActive(true);
            foreach (var ps in sparkleEffect.GetComponentsInChildren<ParticleSystem>(true))
            {
                ps.Clear(false);
                ps.Play(false);
            }
        }
    }

    private void StopSparkle()
    {
        if (!IsSparkly) return;
        image.DOKill();
        startEdgeImage?.DOKill();
        endEdgeImage?.DOKill();
        if (sparkleEffect != null) sparkleEffect.gameObject.SetActive(false);
    }

    public void MarkHit()
    {
        IsHit = true;
        StopSparkle(); // its pulse would paint over the hit colour
        image.color = hitColor;

        if (startEdgeImage != null) startEdgeImage.GetComponent<Image>().sprite = brokenEdgeSprite;
        if (endEdgeImage != null) endEdgeImage.GetComponent<Image>().sprite = brokenEdgeSprite;

        startEdgeImage?.DOColor(hitColor, 0.2f);
        endEdgeImage?.DOColor(hitColor, 0.2f);
    }
}