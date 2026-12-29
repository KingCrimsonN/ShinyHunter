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
    [Tooltip("Optional cap sprites marking each boundary of the arc - the radial fill alone can't draw these, so they're separate child Images rotated to the arc's start and end angles. Set them up with their pivot at the wheel centre and the cap straight up at the ring radius.")]
    [SerializeField] private RectTransform startEdge;
    [SerializeField] private RectTransform endEdge;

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

    [Header("Tinted (a doll's quirk: frozen, rushing...)")]
    [Tooltip("Light grey versions of the arc and edge sprites, shown while a quirk colours the barrier: a colour multiplies the sprite, so it only shows properly on a light one. Empty = the normal sprites are tinted.")]
    [SerializeField] private Sprite tintableSprite;
    [SerializeField] private Sprite tintableEdgeSprite;

    private Image startEdgeImage;
    private Image endEdgeImage;
    private Sprite arcSprite;
    private Sprite startEdgeSprite;
    private Sprite endEdgeSprite;

    private Image image;
    private RectTransform rect;
    /// <summary>Fades the whole barrier (arc, caps, sparkle) without touching their colours, which have tweens of their own.</summary>
    private CanvasGroup group;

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
        if (!TryGetComponent(out group)) group = gameObject.AddComponent<CanvasGroup>();

        image.type = Image.Type.Filled;
        image.fillMethod = Image.FillMethod.Radial360;
        image.fillOrigin = (int)Image.Origin360.Top;
        image.fillClockwise = true;

        if (startEdge != null) startEdgeImage = startEdge.GetComponent<Image>();
        if (endEdge != null) endEdgeImage = endEdge.GetComponent<Image>();
        // Kept so a reused arc (the controller pools them) can take off the broken caps MarkHit put on, and any arc a tint's.
        arcSprite = image.sprite;
        if (startEdgeImage != null) startEdgeSprite = startEdgeImage.sprite;
        if (endEdgeImage != null) endEdgeSprite = endEdgeImage.sprite;
        if (sparkleEffect != null) sparkleEffect.gameObject.SetActive(false);
    }

    /// <summary>Places and sizes this arc on the wheel. Resets everything - hit, sparkle, opacity, tweens - as arcs are reused.</summary>
    public void SetArc(float startAngle, float widthDegrees)
    {
        StartAngle = startAngle;
        BaseStartAngle = startAngle;
        WidthDegrees = widthDegrees;
        IsHit = false;
        IsSparkly = false;
        ClearLook();

        rect.DOKill();
        rect.localScale = Vector3.one;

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

    /// <summary>Turns an edge sprite to a boundary angle (relative to the arc's start), same clockwise-from-top convention as the arc/needle.</summary>
    private static void PositionEdge(RectTransform edge, float angle)
    {
        if (edge != null) edge.localRotation = Quaternion.Euler(0f, 0f, -angle);
    }

    /// <summary>Is the needle angle (same clockwise-from-top convention) currently inside this arc?</summary>
    public bool ContainsAngle(float angle)
    {
        return Wrap(angle - StartAngle) <= WidthDegrees;
    }

    /// <summary>
    /// Did the needle cross this arc while moving sweep degrees clockwise from fromAngle (negative = anticlockwise)?
    /// True if it started inside, or the arc's start lies within the step.
    /// </summary>
    public bool OverlapsSweep(float fromAngle, float sweep)
    {
        if (sweep < 0f) { fromAngle += sweep; sweep = -sweep; }
        if (sweep >= 360f) return true;
        return ContainsAngle(fromAngle) || Wrap(StartAngle - fromAngle) <= sweep;
    }

    /// <summary>The angle in this arc nearest to angle (the angle itself if it is inside) - where a needle mark goes.</summary>
    public float ClosestAngleTo(float angle)
    {
        if (ContainsAngle(angle)) return angle;
        float end = StartAngle + WidthDegrees;
        return Mathf.Abs(Mathf.DeltaAngle(angle, StartAngle)) <= Mathf.Abs(Mathf.DeltaAngle(angle, end)) ? StartAngle : end;
    }

    private static float Wrap(float angle) => (angle % 360f + 360f) % 360f;

    /// <summary>
    /// Moves this arc to a new absolute start angle - used by moving
    /// barriers (CaptureMinigameController.TickBarrierOrbit). Purely visual/positional - does NOT touch hit state or color,
    /// unlike SetArc. (The edge caps are children, so they turn with it.)
    /// </summary>
    public void UpdateAngle(float newStartAngle)
    {
        StartAngle = newStartAngle;
        rect.localRotation = Quaternion.Euler(0f, 0f, -newStartAngle);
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
            EffectRecolor.Apply(sparkleEffect.gameObject, sparklyColor); // from its original colours - barriers are reused
            sparkleEffect.gameObject.SetActive(true);
            foreach (var ps in sparkleEffect.GetComponentsInChildren<ParticleSystem>(true))
            {
                ps.Clear(false);
                ps.Play(false);
            }
        }
    }

    /// <summary>Jumps to another place on the wheel. The orbit goes on from there.</summary>
    /// <param name="orbitOffset">How far the barriers have orbited so far.</param>
    public void MoveTo(float startAngle, float orbitOffset)
    {
        BaseStartAngle = startAngle - orbitOffset;
        UpdateAngle(startAngle);
    }

    /// <summary>Colours a whole barrier (a doll's quirk); null = its normal colour again. A sparkly one keeps its pulse.</summary>
    public void SetTint(Color? tint, float duration)
    {
        if (IsHit || IsSparkly) return;
        Color target = tint ?? unhitColor;
        bool tinted = tint.HasValue;
        TintPart(image, tinted && tintableSprite != null ? tintableSprite : arcSprite, target, duration);
        TintPart(startEdgeImage, tinted && tintableEdgeSprite != null ? tintableEdgeSprite : startEdgeSprite, target, duration);
        TintPart(endEdgeImage, tinted && tintableEdgeSprite != null ? tintableEdgeSprite : endEdgeSprite, target, duration);
    }

    private void TintPart(Image part, Sprite sprite, Color target, float duration)
    {
        if (part == null) return;
        part.sprite = sprite;
        part.DOKill();
        part.DOColor(target, duration).SetLink(gameObject);
    }

    /// <summary>Fades a whole barrier (a doll's quirk), sparkly or not. 1 = fully visible.</summary>
    public void SetOpacity(float opacity, float duration)
    {
        if (IsHit) return;
        group.DOKill();
        group.DOFade(opacity, duration).SetLink(gameObject);
    }

    /// <summary>Ends whatever plays on the barrier's look (the sparkle, a tint, a fade) and puts its own sprites back.</summary>
    private void ClearLook()
    {
        image.DOKill();
        startEdgeImage?.DOKill();
        endEdgeImage?.DOKill();
        image.sprite = arcSprite;
        if (startEdgeImage != null) startEdgeImage.sprite = startEdgeSprite;
        if (endEdgeImage != null) endEdgeImage.sprite = endEdgeSprite;
        group.DOKill();
        group.alpha = 1f;
        if (sparkleEffect != null) sparkleEffect.gameObject.SetActive(false);
    }

    public void MarkHit()
    {
        IsHit = true;
        ClearLook(); // a sparkle or a quirk's tint would paint over the hit colour
        image.color = hitColor;

        foreach (var edge in new[] { startEdgeImage, endEdgeImage })
        {
            if (edge == null) continue;
            edge.sprite = brokenEdgeSprite;
            edge.DOColor(hitColor, 0.2f).SetLink(gameObject);
        }
    }
}